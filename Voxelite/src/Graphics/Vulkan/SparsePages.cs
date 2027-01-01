using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using Semaphore = Silk.NET.Vulkan.Semaphore;
using VkBuffer = Silk.NET.Vulkan.Buffer;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>
/// The memory behind the sparse buffers, in blocks of up to <see cref="BlockBytes"/> that come and go one by one
/// (<c>glNamedBufferPageCommitmentARB</c>). Taking a block back waits for the GPU; committing its range again before then
/// keeps it. Main thread only.
/// </summary>
internal sealed unsafe class SparsePages : IDisposable
{
    /// <summary>The most one allocation backs; blocks end on multiples of it.</summary>
    private const ulong BlockBytes = 32ul << 20;

    private sealed class Block(PageMemory memory)
    {
        internal readonly PageMemory Memory = memory;

        /// <summary>Goes up when the block is taken back or kept after all, so an older take-back does nothing.</summary>
        internal int Turn;

        internal bool Leaving;
    }

    private readonly VulkanDevice _device;
    private readonly VulkanMemory _memory;
    private readonly CommandStream _stream;
    private readonly Dictionary<ulong, Dictionary<ulong, Block>> _buffers = [];
    private readonly List<SparseMemoryBind> _binds = [];
    private readonly Semaphore _bound;
    private ulong _boundValue, _waited;

    internal SparsePages(VulkanDevice device, VulkanMemory memory, CommandStream stream)
    {
        _device = device;
        _memory = memory;
        _stream = stream;
        var type = new SemaphoreTypeCreateInfo { SType = StructureType.SemaphoreTypeCreateInfo, SemaphoreType = SemaphoreType.Timeline };
        var info = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo, PNext = &type };
        VulkanException.Check(device.Vk.CreateSemaphore(device.Device, &info, null, out _bound), "vkCreateSemaphore");
    }

    /// <summary>What the next submission must wait for before it touches newly committed pages.</summary>
    internal (Semaphore, ulong) TakeWait()
    {
        if (_waited == _boundValue) return default;
        _waited = _boundValue;
        return (_bound, _boundValue);
    }

    /// <summary>Backs a page-aligned range with memory where it has none; false, with nothing changed, when there is none
    /// left.</summary>
    internal bool Commit(VkBuffer buffer, ulong offset, ulong size, ulong pageBytes)
    {
        _device.Vk.GetBufferMemoryRequirements(_device.Device, buffer, out var needs);
        var end = Math.Min(offset + (size + pageBytes - 1) / pageBytes * pageBytes, needs.Size);
        if (!_buffers.TryGetValue(buffer.Handle, out var blocks)) _buffers[buffer.Handle] = blocks = [];
        _binds.Clear();
        for (var at = offset; at < end;)
        {
            if (blocks.TryGetValue(at, out var kept))
            {
                at += kept.Memory.Size;
                continue;
            }
            var length = Math.Min(end, (at / BlockBytes + 1) * BlockBytes) - at;
            if (!_memory.TryAllocatePages(length, needs.MemoryTypeBits, out var pages))
            {
                foreach (var bind in _binds)
                    if (blocks.Remove(bind.ResourceOffset, out var unused)) _memory.FreePages(unused.Memory);
                return false;
            }
            blocks[at] = new Block(pages);
            _binds.Add(new SparseMemoryBind { ResourceOffset = at, Size = length, Memory = pages.Memory });
            at += length;
        }
        foreach (var (at, block) in blocks)
        {
            if (at < offset || at >= end || !block.Leaving) continue;
            block.Leaving = false;
            block.Turn++;
        }
        if (_binds.Count > 0) Bind(buffer);
        return true;
    }

    /// <summary>Takes back the memory of every block that lies wholly in a range nothing recorded from now on touches.</summary>
    internal void Decommit(VkBuffer buffer, ulong offset, ulong size)
    {
        if (!_buffers.TryGetValue(buffer.Handle, out var blocks)) return;
        foreach (var (at, block) in blocks)
        {
            if (at < offset || at + block.Memory.Size > offset + size || block.Leaving) continue;
            block.Leaving = true;
            var turn = ++block.Turn;
            var from = at;
            _stream.Retire(() =>
            {
                if (block.Turn == turn) Unbind(buffer, blocks, from, block);
            });
        }
    }

    // The submission recorded now waits for the unbinding, so once it is done nothing holds the memory
    private void Unbind(VkBuffer buffer, Dictionary<ulong, Block> blocks, ulong at, Block block)
    {
        // The buffer went away in between, and its memory with it
        if (!blocks.Remove(at)) return;
        _binds.Clear();
        _binds.Add(new SparseMemoryBind { ResourceOffset = at, Size = block.Memory.Size });
        Bind(buffer);
        _stream.Retire(() => _memory.FreePages(block.Memory));
    }

    /// <summary>Frees every block of a buffer that was just destroyed.</summary>
    internal void Drop(VkBuffer buffer)
    {
        if (!_buffers.Remove(buffer.Handle, out var blocks)) return;
        foreach (var block in blocks.Values) _memory.FreePages(block.Memory);
        blocks.Clear();
    }

    private void Bind(VkBuffer buffer)
    {
        var value = ++_boundValue;
        var semaphore = _bound;
        var timeline = new TimelineSemaphoreSubmitInfo
        {
            SType = StructureType.TimelineSemaphoreSubmitInfo, SignalSemaphoreValueCount = 1, PSignalSemaphoreValues = &value,
        };
        // Binds of one queue run in no order unless told, so each waits for the one before
        var before = value - 1;
        if (before > 0)
        {
            timeline.WaitSemaphoreValueCount = 1;
            timeline.PWaitSemaphoreValues = &before;
        }
        fixed (SparseMemoryBind* binds = CollectionsMarshal.AsSpan(_binds))
        {
            var buffers = new SparseBufferMemoryBindInfo { Buffer = buffer, BindCount = (uint)_binds.Count, PBinds = binds };
            var info = new BindSparseInfo
            {
                SType = StructureType.BindSparseInfo, PNext = &timeline, BufferBindCount = 1, PBufferBinds = &buffers,
                WaitSemaphoreCount = before > 0 ? 1u : 0u, PWaitSemaphores = &semaphore,
                SignalSemaphoreCount = 1, PSignalSemaphores = &semaphore,
            };
            VulkanException.Check(_device.Vk.QueueBindSparse(_device.Queue, 1, &info, default), "vkQueueBindSparse");
        }
    }

    public void Dispose()
    {
        foreach (var blocks in _buffers.Values)
        foreach (var block in blocks.Values)
            _memory.FreePages(block.Memory);
        _buffers.Clear();
        _device.Vk.DestroySemaphore(_device.Device, _bound, null);
    }
}
