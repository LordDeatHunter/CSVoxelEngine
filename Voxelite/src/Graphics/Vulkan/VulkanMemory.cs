using System;
using System.Collections.Generic;
using System.Text;
using Silk.NET.Vulkan;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>
/// GPU memory in large blocks, since a driver allows only a few thousand allocations: first-fit within a block, big
/// resources in a block of their own. Buffers and images keep to separate blocks, which is what
/// <c>bufferImageGranularity</c> asks. When the card is full an allocation goes to the memory the card shares with the
/// system, except sparse pages where the driver keeps those on the card. Main thread only.
/// </summary>
internal sealed unsafe class VulkanMemory(VulkanDevice device) : IDisposable
{
    private const ulong BlockBytes = 64ul << 20;

    // What a sparse page leaves free of the card's budget, so render targets still fit there after the geometry
    private const ulong PageHeadroomBytes = 192ul << 20;

    // The far land grows only while this much of the budget is left
    private const ulong SpareBytes = PageHeadroomBytes + (64ul << 20);

    // Below this much room in the card's budget the geometry pools hand back what they do not use
    private const ulong ShortBytes = 512ul << 20;

    private readonly Dictionary<(uint Type, bool Image), List<MemoryBlock>> _blocks = [];

    // Bytes and allocations this process holds, per heap
    private readonly ulong[] _held = new ulong[Vk.MaxMemoryHeaps];
    private int _allocations;
    private ulong _pageBytes, _sharedPageBytes;
    private bool _toldFull;
    // The memory types whose first refusal was logged
    private readonly HashSet<uint> _refused = [];

    internal GpuAllocation Allocate(in MemoryRequirements needs, MemoryUse use, bool image)
    {
        var most = MemoryPropertyFlags.None;
        foreach (var flags in Preferences(use))
        {
            most = flags;
            for (var type = 0u; type < device.MemoryProperties.MemoryTypeCount; type++)
                if (Fits(type, needs.MemoryTypeBits, flags) && TryAllocate(needs, type, image, out var allocation))
                    return allocation;
        }
        throw new VulkanException($"out of GPU memory ({needs.Size >> 20} MB, {most}): {Describe()}");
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

    private MemoryPropertyFlags FlagsOf(uint type) => device.MemoryProperties.MemoryTypes[(int)type].PropertyFlags;

    private uint HeapOf(uint type) => device.MemoryProperties.MemoryTypes[(int)type].HeapIndex;

    private bool Fits(uint type, uint allowed, MemoryPropertyFlags flags) =>
        (allowed & 1u << (int)type) != 0 && (FlagsOf(type) & flags) == flags;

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
        if (FlagsOf(type).HasFlag(MemoryPropertyFlags.HostVisibleBit))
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

    /// <summary>Memory of its own for a sparse buffer's pages: the card's while its budget has room, then what it shares
    /// with the system where the driver allows that (NVIDIA's does not), then the card's past the budget, where the system
    /// moves other programs' memory out. False when the card refuses too.</summary>
    internal bool TryAllocatePages(ulong size, uint allowedTypes, out PageMemory pages)
    {
        if (TryTakePages(size, allowedTypes, true, false, out pages)) return true;
        if (!_toldFull) Log.WriteLine($"The card's memory budget is used up: {Describe()}");
        _toldFull = true;
        return TryTakePages(size, allowedTypes, false, false, out pages) || TryTakePages(size, allowedTypes, true, true, out pages);
    }

    private bool TryTakePages(ulong size, uint allowedTypes, bool card, bool pastBudget, out PageMemory pages)
    {
        for (var type = 0u; type < device.MemoryProperties.MemoryTypeCount; type++)
            // The small window of card memory the CPU can write is left to the buffers filled every frame
            if (Fits(type, allowedTypes, MemoryPropertyFlags.None) && IsCardOnly(type) == card
                && RoomIn(HeapOf(type), pastBudget) >= size + PageHeadroomBytes && TryTakePages(size, type, out pages))
                return true;
        pages = default;
        return false;
    }

    /// <summary>Whether the card has room within its budget for more than the near chunks.</summary>
    internal bool HasSpare => RoomIn(CardHeap) >= SpareBytes;

    private bool IsCardOnly(uint type) =>
        (FlagsOf(type) & (MemoryPropertyFlags.DeviceLocalBit | MemoryPropertyFlags.HostVisibleBit)) == MemoryPropertyFlags.DeviceLocalBit;

    private bool TryTakePages(ulong size, uint type, out PageMemory pages)
    {
        pages = default;
        if (!TryAllocateRaw(size, type, out var memory)) return false;
        pages = new PageMemory(memory, size, type);
        _pageBytes += size;
        if (!FlagsOf(type).HasFlag(MemoryPropertyFlags.DeviceLocalBit)) _sharedPageBytes += size;
        return true;
    }

    /// <summary>Gives sparse pages back; the GPU must be done with them and with their unbinding.</summary>
    internal void FreePages(in PageMemory pages)
    {
        _pageBytes -= pages.Size;
        if (!FlagsOf(pages.Type).HasFlag(MemoryPropertyFlags.DeviceLocalBit)) _sharedPageBytes -= pages.Size;
        FreeRaw(pages.Memory, pages.Size, pages.Type);
    }

    /// <summary>Whether the card is nearly full, or geometry already had to leave it.</summary>
    internal bool IsShort => _sharedPageBytes > 0 || RoomIn(CardHeap) < ShortBytes;

    // The largest device-local heap
    private uint CardHeap
    {
        get
        {
            var (best, most) = (0u, 0ul);
            for (var heap = 0u; heap < device.MemoryProperties.MemoryHeapCount; heap++)
                if (device.MemoryProperties.MemoryHeaps[(int)heap] is var it && it.Flags.HasFlag(MemoryHeapFlags.DeviceLocalBit) && it.Size > most)
                    (best, most) = (heap, it.Size);
            return best;
        }
    }

    // What the system still lets this process take of a heap, or what the heap has at all
    private ulong RoomIn(uint heap, bool pastBudget = false)
    {
        var (budget, used) = device.Budget(heap);
        used = Math.Max(used, _held[heap]);
        if (pastBudget) budget = device.MemoryProperties.MemoryHeaps[(int)heap].Size;
        if ((heap == CardHeap ? DebugCaps.Card : DebugCaps.Shared) is { } cap) budget = Math.Min(budget, cap);
        return budget > used ? budget - used : 0;
    }

    // VOXEL_GPU_MEMORY=<card MB>[,<shared MB>]: pretends there is no more than that, to try the paths of a full card
    private static readonly (ulong? Card, ulong? Shared) DebugCaps = ReadDebugCaps();

    private static (ulong?, ulong?) ReadDebugCaps()
    {
        var parts = (Environment.GetEnvironmentVariable("VOXEL_GPU_MEMORY") ?? "").Split(',');
        ulong? At(int i) => i < parts.Length && ulong.TryParse(parts[i], out var megabytes) ? megabytes << 20 : null;
        return (At(0), At(1));
    }

    /// <summary>What is held where, for the log.</summary>
    internal string Describe()
    {
        var text = new StringBuilder($"{_allocations} allocations, pages {_pageBytes >> 20} MB ({_sharedPageBytes >> 20} shared)");
        for (var heap = 0u; heap < device.MemoryProperties.MemoryHeapCount; heap++)
        {
            var (budget, used) = device.Budget(heap);
            text.Append($", heap {heap}: {_held[heap] >> 20} held, {used >> 20} used of {budget >> 20} MB");
        }
        return text.ToString();
    }

    private bool TryAllocateRaw(ulong size, uint type, out DeviceMemory memory)
    {
        var info = new MemoryAllocateInfo { SType = StructureType.MemoryAllocateInfo, AllocationSize = size, MemoryTypeIndex = type };
        var result = device.Vk.AllocateMemory(device.Device, &info, null, out memory);
        if (result != Result.Success)
        {
            if (_refused.Add(type)) Log.WriteLine($"vkAllocateMemory of {size >> 20} MB, type {type}, failed: {result}; {Describe()}");
            return false;
        }
        _held[HeapOf(type)] += size;
        _allocations++;
        return true;
    }

    private void FreeRaw(DeviceMemory memory, ulong size, uint type)
    {
        device.Vk.FreeMemory(device.Device, memory, null);
        _held[HeapOf(type)] -= size;
        _allocations--;
    }

    /// <summary>Gives a range back; the GPU must be done with it.</summary>
    internal void Free(in GpuAllocation allocation)
    {
        if (allocation.Block is not { } block) return;
        block.Return(allocation.Offset, allocation.Size);
        if (!block.Dedicated) return;
        foreach (var ((type, _), blocks) in _blocks)
        {
            if (!blocks.Remove(block)) continue;
            FreeRaw(block.Memory, block.Size, type);
            return;
        }
    }

    public void Dispose()
    {
        foreach (var blocks in _blocks.Values)
        foreach (var block in blocks)
            device.Vk.FreeMemory(device.Device, block.Memory, null);
        _blocks.Clear();
    }
}
