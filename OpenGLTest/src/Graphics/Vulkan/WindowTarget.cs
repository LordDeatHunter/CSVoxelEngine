using System;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Vulkan;
using VoxelEngine.Graphics.Vulkan.Objects;
using Semaphore = Silk.NET.Vulkan.Semaphore;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>
/// The window: the images GL calls framebuffer 0, and the swapchain they are shown through. The game draws framebuffer 0
/// with OpenGL's bottom row first, and the present copies it upside down onto the window, which is the only place the two
/// conventions meet. Main thread only.
/// </summary>
internal sealed unsafe class WindowTarget : IDisposable
{
    private const uint WantedImages = 4;

    private readonly VulkanDevice _device;
    private readonly CommandStream _stream;
    private readonly VulkanTextures _textures;
    private readonly GlTexture _color = new(), _depth = new();

    private SwapchainKHR _swapchain;
    private Image[] _images = [];
    // One per image: a present may still hold the semaphore of an image that was not acquired again
    private Semaphore[] _drawn = [];
    private Semaphore[] _acquired = [];
    private readonly ulong[] _presented = new ulong[MaxFramesAhead];
    private int _frame;
    private Extent2D _extent;
    private bool _vsync, _stale = true;

    /// <summary>Presents the CPU may be ahead of the GPU; the game's own draw ring holds it to fewer while a world plays.</summary>
    private const int MaxFramesAhead = 4;

    internal WindowTarget(VulkanDevice device, CommandStream stream, VulkanTextures textures)
    {
        (_device, _stream, _textures) = (device, stream, textures);
        Framebuffer.Colors[0] = _color;
        Framebuffer.Depth = _depth;
        _color.Sampling.MinFilter = GLEnum.Nearest;
        _acquired = new Semaphore[MaxFramesAhead];
        for (var i = 0; i < MaxFramesAhead; i++) _acquired[i] = CreateSemaphore();
    }

    internal GlFramebuffer Framebuffer { get; } = new();

    internal bool VSync
    {
        get => _vsync;
        set
        {
            _stale |= _vsync != value;
            _vsync = value;
        }
    }

    /// <summary>Whether framebuffer 0 is not the window's size yet; true while there is something to resize to.</summary>
    internal bool NeedsResize(Vector2D<int> window) =>
        window is { X: > 0, Y: > 0 } && (_color.Image is not { } image || image.Width != window.X || image.Height != window.Y);

    internal void Resize(Vector2D<int> window)
    {
        _textures.Allocate(_color, Format.R8G8B8A8Unorm, (uint)window.X, (uint)window.Y, 1, 1);
        _textures.Allocate(_depth, _device.DepthFormat, (uint)window.X, (uint)window.Y, 1, 1);
        _stale = true;
    }

    /// <summary>Submits the frame and shows it. A minimized window has nothing to show it on: the frame is only submitted.</summary>
    internal void Present()
    {
        _frame = (_frame + 1) % MaxFramesAhead;
        _stream.Wait(_presented[_frame]);
        if (_color.Image is not { } color || !Acquire(out var index))
        {
            _stream.Submit();
            _presented[_frame] = _stream.Submitted;
            return;
        }

        _textures.PrepareCopy(color);
        var commands = _stream.Main;
        Transition(commands, _images[index], ImageLayout.Undefined, ImageLayout.TransferDstOptimal);
        var layers = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1);
        var blit = new ImageBlit { SrcSubresource = layers, DstSubresource = layers };
        // GL's bottom row to the window's last
        blit.SrcOffsets[0] = new Offset3D(0, (int)color.Height, 0);
        blit.SrcOffsets[1] = new Offset3D((int)color.Width, 0, 1);
        blit.DstOffsets[1] = new Offset3D((int)_extent.Width, (int)_extent.Height, 1);
        _device.Vk.CmdBlitImage(commands, color.Handle, ImageLayout.TransferSrcOptimal, _images[index], ImageLayout.TransferDstOptimal,
            1, &blit, Filter.Nearest);
        Transition(commands, _images[index], ImageLayout.TransferDstOptimal, ImageLayout.PresentSrcKhr);

        var drawn = _drawn[index];
        _stream.Submit(_acquired[_frame], drawn);
        _presented[_frame] = _stream.Submitted;
        var swapchain = _swapchain;
        var info = new PresentInfoKHR
        {
            SType = StructureType.PresentInfoKhr, WaitSemaphoreCount = 1, PWaitSemaphores = &drawn, SwapchainCount = 1,
            PSwapchains = &swapchain, PImageIndices = &index,
        };
        var result = _device.Swapchains.QueuePresent(_device.Queue, &info);
        if (result is Result.ErrorOutOfDateKhr or Result.SuboptimalKhr) _stale = true;
        else VulkanException.Check(result, "vkQueuePresentKHR");
    }

    private bool Acquire(out uint index)
    {
        index = 0;
        // A swapchain can go out of date between its making and its use, while the window is dragged
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (_stale && !Recreate()) return false;
            uint image = 0;
            var result = _device.Swapchains.AcquireNextImage(_device.Device, _swapchain, ulong.MaxValue, _acquired[_frame], default, &image);
            index = image;
            if (result is Result.Success or Result.SuboptimalKhr) return true;
            if (result != Result.ErrorOutOfDateKhr) VulkanException.Check(result, "vkAcquireNextImageKHR");
            _stale = true;
        }
        return false;
    }

    private bool Recreate()
    {
        _device.Surfaces.GetPhysicalDeviceSurfaceCapabilities(_device.Physical, _device.Surface, out var surface);
        var extent = surface.CurrentExtent;
        if (extent.Width == uint.MaxValue && _color.Image is { } color)
            extent = new Extent2D(Math.Clamp(color.Width, surface.MinImageExtent.Width, surface.MaxImageExtent.Width),
                Math.Clamp(color.Height, surface.MinImageExtent.Height, surface.MaxImageExtent.Height));
        if (extent.Width == 0 || extent.Height == 0) return false;

        _stream.Finish();
        _device.WaitIdle();
        var old = _swapchain;
        var format = PickFormat();
        var images = Math.Max(WantedImages, surface.MinImageCount);
        if (surface.MaxImageCount > 0) images = Math.Min(images, surface.MaxImageCount);
        var info = new SwapchainCreateInfoKHR
        {
            SType = StructureType.SwapchainCreateInfoKhr, Surface = _device.Surface, MinImageCount = images, ImageFormat = format.Format,
            ImageColorSpace = format.ColorSpace, ImageExtent = extent, ImageArrayLayers = 1, ImageUsage = ImageUsageFlags.TransferDstBit,
            PreTransform = surface.CurrentTransform, CompositeAlpha = CompositeAlphaFlagsKHR.OpaqueBitKhr, PresentMode = PickMode(),
            Clipped = true, OldSwapchain = old,
        };
        VulkanException.Check(_device.Swapchains.CreateSwapchain(_device.Device, &info, null, out _swapchain), "vkCreateSwapchainKHR");
        if (old.Handle != 0) _device.Swapchains.DestroySwapchain(_device.Device, old, null);

        uint count = 0;
        _device.Swapchains.GetSwapchainImages(_device.Device, _swapchain, &count, null);
        _images = new Image[count];
        fixed (Image* first = _images) _device.Swapchains.GetSwapchainImages(_device.Device, _swapchain, &count, first);
        foreach (var semaphore in _drawn) _device.Vk.DestroySemaphore(_device.Device, semaphore, null);
        _drawn = new Semaphore[count];
        for (var i = 0; i < count; i++) _drawn[i] = CreateSemaphore();
        _extent = extent;
        _stale = false;
        return true;
    }

    // An 8-bit format that stores what it is given: the post pass has already encoded the colors for the screen
    private SurfaceFormatKHR PickFormat()
    {
        uint count = 0;
        _device.Surfaces.GetPhysicalDeviceSurfaceFormats(_device.Physical, _device.Surface, &count, null);
        var formats = new SurfaceFormatKHR[count];
        fixed (SurfaceFormatKHR* first = formats) _device.Surfaces.GetPhysicalDeviceSurfaceFormats(_device.Physical, _device.Surface, &count, first);
        foreach (var format in formats)
            if (format.Format is Format.B8G8R8A8Unorm or Format.R8G8B8A8Unorm && format.ColorSpace == ColorSpaceKHR.SpaceSrgbNonlinearKhr) return format;
        return formats[0];
    }

    // VSync is the one mode every driver has; without it, tearing like OpenGL's swap interval 0, else the newest frame
    private PresentModeKHR PickMode()
    {
        if (_vsync) return PresentModeKHR.FifoKhr;
        uint count = 0;
        _device.Surfaces.GetPhysicalDeviceSurfacePresentModes(_device.Physical, _device.Surface, &count, null);
        var modes = new PresentModeKHR[count];
        fixed (PresentModeKHR* first = modes) _device.Surfaces.GetPhysicalDeviceSurfacePresentModes(_device.Physical, _device.Surface, &count, first);
        return System.Array.IndexOf(modes, PresentModeKHR.ImmediateKhr) >= 0 ? PresentModeKHR.ImmediateKhr
            : System.Array.IndexOf(modes, PresentModeKHR.MailboxKhr) >= 0 ? PresentModeKHR.MailboxKhr : PresentModeKHR.FifoKhr;
    }

    private void Transition(CommandBuffer commands, Image image, ImageLayout from, ImageLayout to)
    {
        var barrier = new ImageMemoryBarrier2
        {
            SType = StructureType.ImageMemoryBarrier2, SrcStageMask = PipelineStageFlags2.AllTransferBit, DstStageMask = PipelineStageFlags2.AllTransferBit,
            SrcAccessMask = from == ImageLayout.Undefined ? AccessFlags2.None : AccessFlags2.TransferWriteBit,
            DstAccessMask = from == ImageLayout.Undefined ? AccessFlags2.TransferWriteBit : AccessFlags2.None,
            OldLayout = from, NewLayout = to, SrcQueueFamilyIndex = Vk.QueueFamilyIgnored, DstQueueFamilyIndex = Vk.QueueFamilyIgnored,
            Image = image, SubresourceRange = new ImageSubresourceRange(ImageAspectFlags.ColorBit, 0, 1, 0, 1),
        };
        var info = new DependencyInfo { SType = StructureType.DependencyInfo, ImageMemoryBarrierCount = 1, PImageMemoryBarriers = &barrier };
        _device.Vk.CmdPipelineBarrier2(commands, &info);
    }

    private Semaphore CreateSemaphore()
    {
        var info = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo };
        VulkanException.Check(_device.Vk.CreateSemaphore(_device.Device, &info, null, out var semaphore), "vkCreateSemaphore");
        return semaphore;
    }

    public void Dispose()
    {
        _textures.ReleaseStorage(_color);
        _textures.ReleaseStorage(_depth);
        foreach (var semaphore in _drawn) _device.Vk.DestroySemaphore(_device.Device, semaphore, null);
        foreach (var semaphore in _acquired) _device.Vk.DestroySemaphore(_device.Device, semaphore, null);
        if (_swapchain.Handle != 0) _device.Swapchains.DestroySwapchain(_device.Device, _swapchain, null);
    }
}
