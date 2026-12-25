using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.Vulkan;
using VoxelEngine.Graphics.Vulkan.Objects;
using Semaphore = Silk.NET.Vulkan.Semaphore;
using VkBuffer = Silk.NET.Vulkan.Buffer;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>
/// The GL buffer objects: allocation, updates in call order and sparse page commitment. An update of a buffer this
/// submission has not used in call order goes into the uploads that run before it; any other is copied in place, outside
/// the render pass. Main thread only.
/// </summary>
internal sealed unsafe class VulkanBuffers : IDisposable
{
    // Every GL buffer may be bound to any target, so each gets them all
    private const BufferUsageFlags AnyUse = BufferUsageFlags.VertexBufferBit | BufferUsageFlags.IndexBufferBit
        | BufferUsageFlags.StorageBufferBit | BufferUsageFlags.IndirectBufferBit | BufferUsageFlags.TransferSrcBit | BufferUsageFlags.TransferDstBit;

    private readonly record struct Copy(GlBuffer Target, ulong From, ulong To);

    private readonly VulkanDevice _device;
    private readonly VulkanMemory _memory;
    private readonly CommandStream _stream;
    private readonly Dictionary<uint, GlBuffer> _buffers = [];
    private readonly Dictionary<ulong, Queue<(ulong LastUse, VkBuffer Handle, GpuAllocation Memory)>> _streamPool = [];
    private readonly List<Copy> _uploaded = [];
    private readonly List<DeviceMemory> _pages = [];
    private readonly Semaphore _pagesBound;
    private ulong _uploadSerial, _pagesValue, _pagesWaited;
    private uint _nextName = 1;

    internal VulkanBuffers(VulkanDevice device, VulkanMemory memory, CommandStream stream)
    {
        _device = device;
        _memory = memory;
        _stream = stream;
        var type = new SemaphoreTypeCreateInfo { SType = StructureType.SemaphoreTypeCreateInfo, SemaphoreType = SemaphoreType.Timeline };
        var info = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo, PNext = &type };
        VulkanException.Check(device.Vk.CreateSemaphore(device.Device, &info, null, out _pagesBound), "vkCreateSemaphore");
        if (!device.HasSparseBuffers) return;
        // The page size is the alignment the driver asks of any sparse buffer
        var probe = CreateSparse(1 << 20);
        device.Vk.GetBufferMemoryRequirements(device.Device, probe, out var needs);
        device.Vk.DestroyBuffer(device.Device, probe, null);
        PageBytes = needs.Alignment;
    }

    /// <summary>Raised when a buffer's Vulkan handle changed, so whatever is bound must be bound again.</summary>
    internal event Action? Renamed;

    /// <summary>Raised before a copy in call order, which may not sit inside a render pass.</summary>
    internal event Action? Interrupting;

    /// <summary>The sparse page size, 0 without sparse buffers.</summary>
    internal ulong PageBytes { get; }

    /// <summary>What the next submission must wait for before it touches newly committed pages.</summary>
    internal (Semaphore, ulong) TakePageWait()
    {
        if (_pagesWaited == _pagesValue) return default;
        _pagesWaited = _pagesValue;
        return (_pagesBound, _pagesValue);
    }

    internal uint Create()
    {
        _buffers[_nextName] = new GlBuffer();
        return _nextName++;
    }

    internal GlBuffer? Find(uint name) => name != 0 && _buffers.TryGetValue(name, out var buffer) ? buffer : null;

    internal void Delete(uint name)
    {
        if (!_buffers.Remove(name, out var buffer)) return;
        Release(buffer);
    }

    /// <summary><c>glBufferData</c>: fresh storage of <paramref name="size"/> bytes.</summary>
    internal void Allocate(GlBuffer buffer, ulong size, void* data, bool stream)
    {
        if (stream && buffer.Store == BufferStore.Streaming && buffer.Size == size)
        {
            if (data != null) Update(buffer, 0, size, data);
            return;
        }
        Release(buffer);
        buffer.Size = size;
        if (size == 0) return;
        buffer.Store = stream ? BufferStore.Streaming : BufferStore.Device;
        if (stream)
            (buffer.Handle, buffer.Memory) = TakeStream(size);
        else
            buffer.Handle = _stream.CreateBuffer(size, AnyUse, MemoryUse.Device, out buffer.Memory);
        Renamed?.Invoke();
        if (data != null) Update(buffer, 0, size, data);
    }

    /// <summary><c>glBufferStorage</c>: mapped for good, reserved for sparse pages, or plain card memory.</summary>
    internal bool AllocateStorage(GlBuffer buffer, ulong size, void* data, bool mapped, bool sparse)
    {
        Release(buffer);
        buffer.Size = size;
        if (sparse)
        {
            if (PageBytes == 0 || size > _device.Properties.Limits.SparseAddressSpaceSize) return false;
            buffer.Handle = CreateSparse(size);
            if (buffer.Handle.Handle == 0) return false;
            buffer.Store = BufferStore.Sparse;
        }
        else
        {
            buffer.Store = mapped ? BufferStore.Mapped : BufferStore.Device;
            buffer.Handle = _stream.CreateBuffer(size, AnyUse, mapped ? MemoryUse.Upload : MemoryUse.Device, out buffer.Memory);
        }
        Renamed?.Invoke();
        if (data != null && !sparse)
        {
            if (mapped) System.Buffer.MemoryCopy(data, buffer.Memory.Mapped, size, size);
            else Update(buffer, 0, size, data);
        }
        return true;
    }

    /// <summary><c>glBufferSubData</c>.</summary>
    internal void Update(GlBuffer buffer, ulong offset, ulong size, void* data)
    {
        if (size == 0 || buffer.Store == BufferStore.None) return;
        if (buffer.Store == BufferStore.Mapped)
        {
            System.Buffer.MemoryCopy(data, buffer.Memory.Mapped + offset, buffer.Size - offset, size);
            return;
        }
        if (buffer.Store == BufferStore.Streaming)
        {
            UpdateStream(buffer, offset, size, data);
            return;
        }

        var staged = _stream.Allocate(size, 16, MemoryUse.Staging, out var source, out var from);
        System.Buffer.MemoryCopy(data, staged, size, size);
        var region = new BufferCopy(from, offset, size);
        var inOrder = buffer.LastMainUse == _stream.Serial;
        if (inOrder)
        {
            Interrupting?.Invoke();
            ImageBarriers.Memory(_device, _stream.Main, PipelineStageFlags2.AllCommandsBit, AccessFlags2.MemoryWriteBit,
                PipelineStageFlags2.AllTransferBit, AccessFlags2.TransferWriteBit);
            _device.Vk.CmdCopyBuffer(_stream.Main, source, buffer.Handle, 1, &region);
            ImageBarriers.Memory(_device, _stream.Main, PipelineStageFlags2.AllTransferBit, AccessFlags2.TransferWriteBit,
                PipelineStageFlags2.AllCommandsBit, AccessFlags2.MemoryReadBit | AccessFlags2.MemoryWriteBit);
            buffer.LastMainUse = _stream.Serial;
        }
        else
        {
            BeginUpload(new Copy(buffer, offset, offset + size));
            _device.Vk.CmdCopyBuffer(_stream.Uploads, source, buffer.Handle, 1, &region);
        }
        buffer.LastUse = _stream.Serial;
    }

    // Copies of one submission's uploads run unordered, except that the first waits for the submissions before it and one
    // that writes over an earlier one waits for that
    private void BeginUpload(Copy copy)
    {
        var first = _uploadSerial != _stream.Serial;
        _uploadSerial = _stream.Serial;
        if (first) _uploaded.Clear();
        var overlaps = false;
        foreach (var earlier in _uploaded)
            overlaps |= earlier.Target == copy.Target && earlier.From < copy.To && copy.From < earlier.To;
        if (first || overlaps)
        {
            ImageBarriers.Memory(_device, _stream.Uploads, PipelineStageFlags2.AllCommandsBit, AccessFlags2.MemoryWriteBit,
                PipelineStageFlags2.AllTransferBit, AccessFlags2.TransferWriteBit);
            _uploaded.Clear();
        }
        // Pieces of one mesh follow each other, so they count as one range
        if (_uploaded.Count > 0 && _uploaded[^1] is var last && last.Target == copy.Target && last.To == copy.From)
            _uploaded[^1] = last with { To = copy.To };
        else
            _uploaded.Add(copy);
    }

    /// <summary>Makes this submission's uploads visible to its call-order commands; called right before a submit.</summary>
    internal void EndUploads()
    {
        if (_uploadSerial != _stream.Serial) return;
        ImageBarriers.Memory(_device, _stream.Uploads, PipelineStageFlags2.AllTransferBit, AccessFlags2.TransferWriteBit,
            PipelineStageFlags2.AllCommandsBit, AccessFlags2.MemoryReadBit | AccessFlags2.MemoryWriteBit);
    }

    // A buffer the GPU may still read is swapped for a fresh one, which holds nothing past this write
    private void UpdateStream(GlBuffer buffer, ulong offset, ulong size, void* data)
    {
        if (offset != 0) throw new VulkanException("a streaming buffer (GL_DYNAMIC_DRAW or GL_STREAM_DRAW) is refilled from its start");
        if (!_stream.IsDone(buffer.LastUse))
        {
            RetireStream(buffer);
            (buffer.Handle, buffer.Memory) = TakeStream(buffer.Size);
            buffer.LastUse = 0;
            Renamed?.Invoke();
        }
        System.Buffer.MemoryCopy(data, buffer.Memory.Mapped, buffer.Size, size);
    }

    private static ulong StreamClass(ulong size) => BitOperations.RoundUpToPowerOf2(Math.Max(size, 256));

    // Oldest first, so when the first one waiting is still in use they all are
    private (VkBuffer, GpuAllocation) TakeStream(ulong size)
    {
        var bytes = StreamClass(size);
        if (_streamPool.TryGetValue(bytes, out var pool) && pool.TryPeek(out var free) && _stream.IsDone(free.LastUse))
        {
            pool.Dequeue();
            return (free.Handle, free.Memory);
        }
        var handle = _stream.CreateBuffer(bytes, AnyUse, MemoryUse.Upload, out var memory);
        return (handle, memory);
    }

    private void RetireStream(GlBuffer buffer)
    {
        var bytes = StreamClass(buffer.Size);
        if (!_streamPool.TryGetValue(bytes, out var pool)) _streamPool[bytes] = pool = new();
        pool.Enqueue((buffer.LastUse, buffer.Handle, buffer.Memory));
    }

    /// <summary><c>glCopyBufferSubData</c>.</summary>
    internal void CopyRange(GlBuffer from, GlBuffer to, ulong fromOffset, ulong toOffset, ulong size)
    {
        Interrupting?.Invoke();
        ImageBarriers.Memory(_device, _stream.Main, PipelineStageFlags2.AllCommandsBit, AccessFlags2.MemoryWriteBit,
            PipelineStageFlags2.AllTransferBit, AccessFlags2.TransferReadBit | AccessFlags2.TransferWriteBit);
        var region = new BufferCopy(fromOffset, toOffset, size);
        _device.Vk.CmdCopyBuffer(_stream.Main, from.Handle, to.Handle, 1, &region);
        ImageBarriers.Memory(_device, _stream.Main, PipelineStageFlags2.AllTransferBit, AccessFlags2.TransferWriteBit,
            PipelineStageFlags2.AllCommandsBit, AccessFlags2.MemoryReadBit | AccessFlags2.MemoryWriteBit);
        from.LastUse = from.LastMainUse = to.LastUse = to.LastMainUse = _stream.Serial;
    }

    private VkBuffer CreateSparse(ulong size)
    {
        var info = new BufferCreateInfo
        {
            SType = StructureType.BufferCreateInfo, Size = size, Usage = AnyUse, Flags = BufferCreateFlags.SparseBindingBit,
        };
        return _device.Vk.CreateBuffer(_device.Device, &info, null, out var buffer) == Result.Success ? buffer : default;
    }

    /// <summary><c>glNamedBufferPageCommitmentARB</c>: backs a page-aligned range with memory. The next submission waits
    /// for the binding.</summary>
    internal void CommitPages(GlBuffer buffer, ulong offset, ulong size)
    {
        _device.Vk.GetBufferMemoryRequirements(_device.Device, buffer.Handle, out var needs);
        size = Math.Min((size + PageBytes - 1) / PageBytes * PageBytes, needs.Size - offset);
        var memory = _memory.AllocatePages(size, needs.MemoryTypeBits);
        _pages.Add(memory);

        var bind = new SparseMemoryBind { ResourceOffset = offset, Size = size, Memory = memory };
        var buffers = new SparseBufferMemoryBindInfo { Buffer = buffer.Handle, BindCount = 1, PBinds = &bind };
        var value = ++_pagesValue;
        var semaphore = _pagesBound;
        var timeline = new TimelineSemaphoreSubmitInfo
        {
            SType = StructureType.TimelineSemaphoreSubmitInfo, SignalSemaphoreValueCount = 1, PSignalSemaphoreValues = &value,
        };
        var info = new BindSparseInfo
        {
            SType = StructureType.BindSparseInfo, PNext = &timeline, BufferBindCount = 1, PBufferBinds = &buffers,
            SignalSemaphoreCount = 1, PSignalSemaphores = &semaphore,
        };
        VulkanException.Check(_device.Vk.QueueBindSparse(_device.Queue, 1, &info, default), "vkQueueBindSparse");
    }

    // Drops a buffer's storage once the GPU is done with it, leaving the name free for new storage
    private void Release(GlBuffer buffer)
    {
        if (buffer.Store == BufferStore.Streaming)
        {
            RetireStream(buffer);
        }
        else if (buffer.Store != BufferStore.None)
        {
            // A sparse buffer's pages stay until the end: only a pool that outgrew its reservation ever drops one
            var (handle, memory) = (buffer.Handle, buffer.Memory);
            _stream.Retire(() =>
            {
                _device.Vk.DestroyBuffer(_device.Device, handle, null);
                _memory.Free(memory);
            });
        }
        buffer.Handle = default;
        buffer.Memory = default;
        buffer.Store = BufferStore.None;
        buffer.LastUse = buffer.LastMainUse = 0;
    }

    public void Dispose()
    {
        foreach (var buffer in _buffers.Values)
            if (buffer.Handle.Handle != 0) _device.Vk.DestroyBuffer(_device.Device, buffer.Handle, null);
        foreach (var pool in _streamPool.Values)
        foreach (var (_, handle, _) in pool)
            _device.Vk.DestroyBuffer(_device.Device, handle, null);
        foreach (var pages in _pages) _device.Vk.FreeMemory(_device.Device, pages, null);
        _device.Vk.DestroySemaphore(_device.Device, _pagesBound, null);
    }
}
