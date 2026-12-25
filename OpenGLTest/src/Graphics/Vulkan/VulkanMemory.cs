using System;
using System.Collections.Generic;
using Silk.NET.Vulkan;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>A range of GPU memory handed out by <see cref="VulkanMemory"/>. <see cref="Mapped"/> is its CPU address, null
/// for memory the CPU cannot see.</summary>
internal readonly unsafe record struct GpuAllocation(MemoryBlock? Block, ulong Offset, ulong Size)
{
    internal DeviceMemory Memory => Block!.Memory;
    internal byte* Mapped => Block == null || Block.Mapped == null ? null : Block.Mapped + Offset;
}

/// <summary>One <c>vkAllocateMemory</c>, cut into ranges; <see cref="Free"/> holds the unused ones in offset order.</summary>
internal sealed unsafe class MemoryBlock(DeviceMemory memory, ulong size, byte* mapped, bool dedicated)
{
    internal readonly DeviceMemory Memory = memory;
    internal readonly ulong Size = size;
    internal readonly byte* Mapped = mapped;
    internal readonly bool Dedicated = dedicated;
    internal readonly List<(ulong Offset, ulong Size)> Free = [(0, size)];

    internal bool TryTake(ulong size, ulong alignment, out ulong offset)
    {
        for (var i = 0; i < Free.Count; i++)
        {
            var (start, length) = Free[i];
            offset = (start + alignment - 1) / alignment * alignment;
            if (offset + size > start + length) continue;
            Free.RemoveAt(i);
            if (offset + size < start + length) Free.Insert(i, (offset + size, start + length - offset - size));
            if (offset > start) Free.Insert(i, (start, offset - start));
            return true;
        }
        offset = 0;
        return false;
    }

    internal void Return(ulong offset, ulong size)
    {
        var at = 0;
        while (at < Free.Count && Free[at].Offset < offset) at++;
        if (at < Free.Count && offset + size == Free[at].Offset)
        {
            size += Free[at].Size;
            Free.RemoveAt(at);
        }
        if (at > 0 && Free[at - 1].Offset + Free[at - 1].Size == offset)
        {
            Free[at - 1] = (Free[at - 1].Offset, Free[at - 1].Size + size);
            return;
        }
        Free.Insert(at, (offset, size));
    }
}

/// <summary>Where a resource's memory should live.</summary>
internal enum MemoryUse
{
    /// <summary>The card's own memory, written through copies.</summary>
    Device,
    /// <summary>Written by the CPU and read by the GPU: the card's memory where the CPU can map it, else system memory.</summary>
    Upload,
    /// <summary>System memory the CPU writes and a copy reads.</summary>
    Staging,
    /// <summary>Cached system memory the CPU reads back.</summary>
    Readback,
}

/// <summary>
/// GPU memory in large blocks, since a driver allows only a few thousand allocations: first-fit within a block, big
/// resources in a block of their own. Buffers and images keep to separate blocks, which is what
/// <c>bufferImageGranularity</c> asks. Main thread only.
/// </summary>
internal sealed unsafe class VulkanMemory(VulkanDevice device) : IDisposable
{
    private const ulong BlockBytes = 64ul << 20;

    private readonly Dictionary<(uint Type, bool Image), List<MemoryBlock>> _blocks = [];

    internal GpuAllocation Allocate(in MemoryRequirements needs, MemoryUse use, bool image)
    {
        var most = MemoryPropertyFlags.None;
        foreach (var flags in Preferences(use))
        {
            most = flags;
            if (TypeFor(needs.MemoryTypeBits, flags) is { } type && TryAllocate(needs, type, image, out var allocation))
                return allocation;
        }
        throw new VulkanException($"out of GPU memory ({needs.Size >> 20} MB, {most})");
    }

    // Best first; the last entry is what the use cannot do without
    private static MemoryPropertyFlags[] Preferences(MemoryUse use)
    {
        const MemoryPropertyFlags written = MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit;
        return use switch
        {
            MemoryUse.Device => [MemoryPropertyFlags.DeviceLocalBit, MemoryPropertyFlags.None],
            MemoryUse.Upload => [written | MemoryPropertyFlags.DeviceLocalBit, written],
            MemoryUse.Readback => [written | MemoryPropertyFlags.HostCachedBit, written],
            _ => [written],
        };
    }

    private uint? TypeFor(uint allowed, MemoryPropertyFlags flags)
    {
        var memory = device.MemoryProperties;
        for (var i = 0; i < memory.MemoryTypeCount; i++)
            if ((allowed & 1u << i) != 0 && (memory.MemoryTypes[i].PropertyFlags & flags) == flags)
                return (uint)i;
        return null;
    }

    private bool TryAllocate(in MemoryRequirements needs, uint type, bool image, out GpuAllocation allocation)
    {
        if (!_blocks.TryGetValue((type, image), out var blocks)) _blocks[(type, image)] = blocks = [];
        var dedicated = needs.Size > BlockBytes / 2;
        if (!dedicated)
            foreach (var block in blocks)
                if (!block.Dedicated && block.TryTake(needs.Size, needs.Alignment, out var offset))
                {
                    allocation = new GpuAllocation(block, offset, needs.Size);
                    return true;
                }

        allocation = default;
        var size = dedicated ? needs.Size : BlockBytes;
        if (!TryAllocateRaw(size, type, out var memory)) return false;
        byte* mapped = null;
        if (device.MemoryProperties.MemoryTypes[(int)type].PropertyFlags.HasFlag(MemoryPropertyFlags.HostVisibleBit))
        {
            void* address;
            VulkanException.Check(device.Vk.MapMemory(device.Device, memory, 0, size, 0, &address), "vkMapMemory");
            mapped = (byte*)address;
        }
        var fresh = new MemoryBlock(memory, size, mapped, dedicated);
        blocks.Add(fresh);
        fresh.TryTake(needs.Size, needs.Alignment, out var at);
        allocation = new GpuAllocation(fresh, at, needs.Size);
        return true;
    }

    /// <summary>Card memory of its own for a sparse buffer's pages.</summary>
    internal DeviceMemory AllocatePages(ulong size, uint allowedTypes)
    {
        if (TypeFor(allowedTypes, MemoryPropertyFlags.DeviceLocalBit) is { } type && TryAllocateRaw(size, type, out var memory))
            return memory;
        throw new VulkanException($"out of GPU memory for {size >> 20} MB of sparse pages");
    }

    private bool TryAllocateRaw(ulong size, uint type, out DeviceMemory memory)
    {
        var info = new MemoryAllocateInfo { SType = StructureType.MemoryAllocateInfo, AllocationSize = size, MemoryTypeIndex = type };
        return device.Vk.AllocateMemory(device.Device, &info, null, out memory) == Result.Success;
    }

    /// <summary>Gives a range back; the GPU must be done with it.</summary>
    internal void Free(in GpuAllocation allocation)
    {
        if (allocation.Block is not { } block) return;
        block.Return(allocation.Offset, allocation.Size);
        if (!block.Dedicated) return;
        foreach (var blocks in _blocks.Values)
            if (blocks.Remove(block)) break;
        device.Vk.FreeMemory(device.Device, block.Memory, null);
    }

    public void Dispose()
    {
        foreach (var blocks in _blocks.Values)
        foreach (var block in blocks)
            device.Vk.FreeMemory(device.Device, block.Memory, null);
        _blocks.Clear();
    }
}
