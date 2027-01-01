using System;
using System.Collections.Generic;
using Silk.NET.Vulkan;
using Semaphore = Silk.NET.Vulkan.Semaphore;
using VkBuffer = Silk.NET.Vulkan.Buffer;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>
/// The recording and submitting of GPU work. Every submission carries two command buffers: <see cref="Uploads"/>, the
/// copies into resources this submission has not used yet, and then <see cref="Main"/>, everything in call order. An
/// upload so never splits a render pass. A submission signals its <see cref="Serial"/> on one timeline semaphore, which is
/// what tells when a buffer, image or arena it used may be reused (<see cref="Retire"/>). Main thread only.
/// </summary>
internal sealed unsafe class CommandStream : IDisposable
{
    /// <summary>One submission's command buffers and the arenas its uploads and uniforms were written into.</summary>
    private sealed class Frame
    {
        internal CommandPool Pool;
        internal CommandBuffer Uploads, Main;
        internal ulong Serial;
        internal readonly List<Arena> Arenas = [];
    }

    private sealed class Arena
    {
        internal VkBuffer Buffer;
        internal GpuAllocation Memory;
        internal ulong Size, Used;
        internal MemoryUse Use;
    }

    private const ulong ArenaBytes = 4ul << 20;

    private readonly VulkanDevice _device;
    private readonly VulkanMemory _memory;
    private readonly Semaphore _timeline;
    private readonly Queue<Frame> _inFlight = new();
    private readonly Stack<Frame> _freeFrames = new();
    private readonly List<Arena> _freeArenas = [];
    private readonly Queue<(ulong Serial, Action Release)> _retired = new();
    private Frame _frame;
    private ulong _completed;

    internal CommandStream(VulkanDevice device, VulkanMemory memory)
    {
        _device = device;
        _memory = memory;
        var type = new SemaphoreTypeCreateInfo { SType = StructureType.SemaphoreTypeCreateInfo, SemaphoreType = SemaphoreType.Timeline };
        var info = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo, PNext = &type };
        VulkanException.Check(device.Vk.CreateSemaphore(device.Device, &info, null, out _timeline), "vkCreateSemaphore");
        _frame = BeginFrame();
    }

    /// <summary>The number the work being recorded now signals once the GPU has done it.</summary>
    internal ulong Serial { get; private set; } = 1;

    /// <summary>Goes up with every submission: a new command buffer remembers no bound state.</summary>
    internal ulong Submitted => Serial - 1;

    /// <summary>Whether anything was recorded in call order since the last submission (uploads alone do not count).</summary>
    internal bool MainRecorded { get; private set; }

    private bool UploadsRecorded { get; set; }

    /// <summary>Raised before a submission, for whoever holds an open render pass.</summary>
    internal event Action? Submitting;

    /// <summary>What a submission must wait for besides the window: sparse pages still being bound.</summary>
    internal Func<(Semaphore Semaphore, ulong Value)>? PageWait { get; set; }

    /// <summary>The command buffer in call order.</summary>
    internal CommandBuffer Main
    {
        get
        {
            MainRecorded = true;
            return _frame.Main;
        }
    }

    /// <summary>The command buffer that runs before <see cref="Main"/>.</summary>
    internal CommandBuffer Uploads
    {
        get
        {
            UploadsRecorded = true;
            return _frame.Uploads;
        }
    }

    /// <summary>The last serial the GPU has finished.</summary>
    internal ulong Completed
    {
        get
        {
            _device.Vk.GetSemaphoreCounterValue(_device.Device, _timeline, out _completed);
            return _completed;
        }
    }

    /// <summary>Whether the GPU is done with <paramref name="serial"/>; asks the driver only when the last answer does not
    /// settle it.</summary>
    internal bool IsDone(ulong serial) => serial <= _completed || serial <= Submitted && serial <= Completed;

    /// <summary>Room for <paramref name="size"/> bytes that lives until this submission is done, and its CPU address.</summary>
    internal byte* Allocate(ulong size, ulong alignment, MemoryUse use, out VkBuffer buffer, out ulong offset)
    {
        Arena? arena = null;
        for (var i = _frame.Arenas.Count - 1; i >= 0 && arena == null; i--)
            if (_frame.Arenas[i].Use == use && Fits(_frame.Arenas[i], size, alignment))
                arena = _frame.Arenas[i];
        if (arena == null)
        {
            arena = TakeArena(size, use);
            _frame.Arenas.Add(arena);
        }
        offset = (arena.Used + alignment - 1) / alignment * alignment;
        arena.Used = offset + size;
        buffer = arena.Buffer;
        return arena.Memory.Mapped + offset;
    }

    private static bool Fits(Arena arena, ulong size, ulong alignment) =>
        (arena.Used + alignment - 1) / alignment * alignment + size <= arena.Size;

    private Arena TakeArena(ulong size, MemoryUse use)
    {
        for (var i = 0; i < _freeArenas.Count; i++)
        {
            var free = _freeArenas[i];
            if (free.Use != use || free.Size < size) continue;
            _freeArenas.RemoveAt(i);
            return free;
        }
        var bytes = Math.Max(size, ArenaBytes);
        var usage = use == MemoryUse.Upload ? BufferUsageFlags.UniformBufferBit : BufferUsageFlags.TransferSrcBit | BufferUsageFlags.TransferDstBit;
        var buffer = CreateBuffer(bytes, usage, use, out var memory);
        return new Arena { Buffer = buffer, Memory = memory, Size = bytes, Use = use };
    }

    /// <summary>A buffer with memory bound.</summary>
    internal VkBuffer CreateBuffer(ulong size, BufferUsageFlags usage, MemoryUse use, out GpuAllocation memory)
    {
        var info = new BufferCreateInfo { SType = StructureType.BufferCreateInfo, Size = size, Usage = usage };
        VulkanException.Check(_device.Vk.CreateBuffer(_device.Device, &info, null, out var buffer), "vkCreateBuffer");
        _device.Vk.GetBufferMemoryRequirements(_device.Device, buffer, out var needs);
        memory = _memory.Allocate(needs, use, false);
        VulkanException.Check(_device.Vk.BindBufferMemory(_device.Device, buffer, memory.Memory, memory.Offset), "vkBindBufferMemory");
        return buffer;
    }

    /// <summary>Runs <paramref name="release"/> once the GPU is done with everything recorded so far.</summary>
    internal void Retire(Action release) => _retired.Enqueue((Serial, release));

    /// <summary>Submits what was recorded and starts a new recording. <paramref name="wait"/> holds back only copies
    /// (the present's blit); <paramref name="signal"/> is signaled when the submission is done.</summary>
    internal void Submit(Semaphore wait = default, Semaphore signal = default)
    {
        Submitting?.Invoke();
        var pages = PageWait?.Invoke() ?? default;
        var vk = _device.Vk;
        VulkanException.Check(vk.EndCommandBuffer(_frame.Uploads), "vkEndCommandBuffer");
        VulkanException.Check(vk.EndCommandBuffer(_frame.Main), "vkEndCommandBuffer");

        var buffers = stackalloc CommandBufferSubmitInfo[2];
        var count = 0u;
        if (UploadsRecorded)
            buffers[count++] = new CommandBufferSubmitInfo { SType = StructureType.CommandBufferSubmitInfo, CommandBuffer = _frame.Uploads };
        buffers[count++] = new CommandBufferSubmitInfo { SType = StructureType.CommandBufferSubmitInfo, CommandBuffer = _frame.Main };

        var waits = stackalloc SemaphoreSubmitInfo[2];
        var waitCount = 0u;
        if (wait.Handle != 0)
            waits[waitCount++] = new SemaphoreSubmitInfo
            {
                SType = StructureType.SemaphoreSubmitInfo, Semaphore = wait, StageMask = PipelineStageFlags2.AllTransferBit,
            };
        if (pages.Semaphore.Handle != 0)
            waits[waitCount++] = new SemaphoreSubmitInfo
            {
                SType = StructureType.SemaphoreSubmitInfo, Semaphore = pages.Semaphore, Value = pages.Value,
                StageMask = PipelineStageFlags2.AllCommandsBit,
            };

        var signals = stackalloc SemaphoreSubmitInfo[2];
        signals[0] = new SemaphoreSubmitInfo
        {
            SType = StructureType.SemaphoreSubmitInfo, Semaphore = _timeline, Value = Serial, StageMask = PipelineStageFlags2.AllCommandsBit,
        };
        signals[1] = new SemaphoreSubmitInfo
        {
            SType = StructureType.SemaphoreSubmitInfo, Semaphore = signal, StageMask = PipelineStageFlags2.AllCommandsBit,
        };
        var info = new SubmitInfo2
        {
            SType = StructureType.SubmitInfo2, CommandBufferInfoCount = count, PCommandBufferInfos = buffers,
            WaitSemaphoreInfoCount = waitCount, PWaitSemaphoreInfos = waits,
            SignalSemaphoreInfoCount = signal.Handle != 0 ? 2u : 1u, PSignalSemaphoreInfos = signals,
        };
        VulkanException.Check(vk.QueueSubmit2(_device.Queue, 1, &info, default), "vkQueueSubmit2");

        _frame.Serial = Serial++;
        _inFlight.Enqueue(_frame);
        MainRecorded = UploadsRecorded = false;
        Collect();
        _frame = BeginFrame();
    }

    /// <summary>Waits for <paramref name="serial"/>, submitting it first when it is still being recorded. False on a
    /// timeout.</summary>
    internal bool Wait(ulong serial, ulong timeoutNs = ulong.MaxValue)
    {
        if (IsDone(serial)) return true;
        if (serial > Submitted) Submit();
        var semaphore = _timeline;
        var info = new SemaphoreWaitInfo { SType = StructureType.SemaphoreWaitInfo, SemaphoreCount = 1, PSemaphores = &semaphore, PValues = &serial };
        var result = _device.Vk.WaitSemaphores(_device.Device, &info, timeoutNs);
        VulkanException.Check(result, "vkWaitSemaphores");
        return result != Result.Timeout;
    }

    /// <summary>Submits and waits for everything (<c>glFinish</c>).</summary>
    internal void Finish()
    {
        if (MainRecorded || UploadsRecorded) Submit();
        Wait(Submitted);
        Collect();
    }

    // Takes back the frames, arenas and retired resources the GPU is done with
    private void Collect()
    {
        var done = Completed;
        while (_inFlight.TryPeek(out var frame) && frame.Serial <= done)
        {
            _inFlight.Dequeue();
            foreach (var arena in frame.Arenas)
            {
                arena.Used = 0;
                _freeArenas.Add(arena);
            }
            frame.Arenas.Clear();
            _device.Vk.ResetCommandPool(_device.Device, frame.Pool, 0);
            _freeFrames.Push(frame);
        }
        while (_retired.TryPeek(out var retired) && retired.Serial <= done)
        {
            _retired.Dequeue();
            retired.Release();
        }
    }

    private Frame BeginFrame()
    {
        var vk = _device.Vk;
        if (!_freeFrames.TryPop(out var frame))
        {
            frame = new Frame();
            var poolInfo = new CommandPoolCreateInfo
            {
                SType = StructureType.CommandPoolCreateInfo, QueueFamilyIndex = _device.QueueFamily, Flags = CommandPoolCreateFlags.TransientBit,
            };
            VulkanException.Check(vk.CreateCommandPool(_device.Device, &poolInfo, null, out frame.Pool), "vkCreateCommandPool");
            var info = new CommandBufferAllocateInfo
            {
                SType = StructureType.CommandBufferAllocateInfo, CommandPool = frame.Pool, CommandBufferCount = 2,
            };
            var buffers = stackalloc CommandBuffer[2];
            VulkanException.Check(vk.AllocateCommandBuffers(_device.Device, &info, buffers), "vkAllocateCommandBuffers");
            (frame.Uploads, frame.Main) = (buffers[0], buffers[1]);
        }
        var begin = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo, Flags = CommandBufferUsageFlags.OneTimeSubmitBit };
        VulkanException.Check(vk.BeginCommandBuffer(frame.Uploads, &begin), "vkBeginCommandBuffer");
        VulkanException.Check(vk.BeginCommandBuffer(frame.Main, &begin), "vkBeginCommandBuffer");
        return frame;
    }

    public void Dispose()
    {
        _device.WaitIdle();
        while (_retired.TryDequeue(out var retired)) retired.Release();
        foreach (var frame in _inFlight) DestroyFrame(frame);
        foreach (var frame in _freeFrames) DestroyFrame(frame);
        DestroyFrame(_frame);
        foreach (var arena in _freeArenas) _device.Vk.DestroyBuffer(_device.Device, arena.Buffer, null);
        _device.Vk.DestroySemaphore(_device.Device, _timeline, null);
    }

    private void DestroyFrame(Frame frame)
    {
        foreach (var arena in frame.Arenas) _device.Vk.DestroyBuffer(_device.Device, arena.Buffer, null);
        _device.Vk.DestroyCommandPool(_device.Device, frame.Pool, null);
    }
}
