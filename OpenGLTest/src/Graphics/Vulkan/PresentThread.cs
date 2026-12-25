using System;
using System.Threading;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;
using Semaphore = Silk.NET.Vulkan.Semaphore;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>
/// Shows finished frames from a thread of its own. The call takes about 0.2 ms of driver work, which an OpenGL driver also
/// keeps off the game's thread. Vulkan lets only one thread at a time use the queue and the swapchain, so whoever touches
/// either calls <see cref="Wait"/> first (<see cref="VulkanDevice.Queue"/> does it by itself); by then the present is
/// normally long done. Started and waited for by the main thread only.
/// </summary>
internal sealed unsafe class PresentThread : IDisposable
{
    private readonly KhrSwapchain _swapchains;
    private readonly Queue _queue;
    private readonly Thread _thread;
    private readonly AutoResetEvent _start = new(false);
    private readonly ManualResetEventSlim _done = new(true);

    // Written before _start is set and read after it, the result the same way around _done
    private SwapchainKHR _swapchain;
    private uint _image;
    private Semaphore _drawn;
    private Result _result;
    private bool _closing;

    internal PresentThread(KhrSwapchain swapchains, Queue queue)
    {
        (_swapchains, _queue) = (swapchains, queue);
        _thread = new Thread(Run) { Name = "VulkanPresent", IsBackground = true };
        _thread.Start();
    }

    /// <summary>Shows a swapchain image once <paramref name="drawn"/> is signaled.</summary>
    internal void Start(SwapchainKHR swapchain, uint image, Semaphore drawn)
    {
        Wait();
        (_swapchain, _image, _drawn) = (swapchain, image, drawn);
        _done.Reset();
        _start.Set();
    }

    /// <summary>Returns once no present is running, with the result of the last one.</summary>
    internal Result Wait()
    {
        _done.Wait();
        return _result;
    }

    private void Run()
    {
        while (true)
        {
            _start.WaitOne();
            if (_closing) return;
            var (swapchain, image, drawn) = (_swapchain, _image, _drawn);
            var info = new PresentInfoKHR
            {
                SType = StructureType.PresentInfoKhr, WaitSemaphoreCount = 1, PWaitSemaphores = &drawn, SwapchainCount = 1,
                PSwapchains = &swapchain, PImageIndices = &image,
            };
            _result = _swapchains.QueuePresent(_queue, &info);
            _done.Set();
        }
    }

    public void Dispose()
    {
        Wait();
        _closing = true;
        _start.Set();
        _thread.Join();
        _start.Dispose();
        _done.Dispose();
    }
}
