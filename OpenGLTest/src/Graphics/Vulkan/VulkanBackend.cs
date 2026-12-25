using System;
using System.IO;
using Silk.NET.Core.Native;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Vulkan;
using Silk.NET.Windowing;
using VoxelEngine.Graphics.Vulkan.EntryPoints;
using VoxelEngine.Graphics.Vulkan.Objects;
using VoxelEngine.Graphics.Vulkan.Shaders;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>
/// The Vulkan renderer. The game's renderers keep calling <see cref="Silk.NET.OpenGL.GL"/>; <see cref="Gl"/> is that same type with its
/// function table pointed at this backend's own implementation of the calls the engine uses (<see cref="EntryPoints"/>), so
/// both renderers share every pass and shader. A call the backend does not have fails by name the first time it is made.
/// Owns the device and every component; main thread only, one per process.
/// </summary>
internal sealed class VulkanBackend : IDisposable
{
    private readonly IWindow _window;
    private bool _disposed;

    internal VulkanBackend(IWindow window)
    {
        _window = window;
        var surface = window.VkSurface ?? throw new VulkanException("the window was not made for Vulkan");
        Device = VulkanDevice.Create(RequiredExtensions(surface), instance => CreateSurface(surface, instance));
        Directory.CreateDirectory(CacheFolder);
        Memory = new VulkanMemory(Device);
        Stream = new CommandStream(Device, Memory);
        Buffers = new VulkanBuffers(Device, Memory, Stream);
        Stream.PageWait = Buffers.TakePageWait;
        Textures = new VulkanTextures(Device, Memory, Stream);
        Programs = new VulkanPrograms(Device, Stream, CacheFolder);
        Pipelines = new GraphicsPipelines(Device, CacheFolder);
        Window = new WindowTarget(Device, Stream, Textures) { VSync = UI.GameSettings.VSync };
        Window.Resize(window.FramebufferSize);
        Recorder = new DrawRecorder(Device, Stream, Buffers, Textures, Pipelines, Window.Framebuffer);
        Queries = new VulkanQueries(Device, Stream, Recorder);
        Bindings = new GlBindings(Window.Framebuffer);
        window.FramebufferResize += OnResize;

        EntryPointTable.Backend = this;
        Gl = GL.GetApi(EntryPointTable.Find);
    }

    /// <summary>Where compiled shaders and pipelines are kept between launches; safe to delete.</summary>
    private static string CacheFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CSVoxelEngine", "vulkan-cache");

    /// <summary>The API object the renderers draw with.</summary>
    internal GL Gl { get; }

    internal VulkanDevice Device { get; }
    internal VulkanMemory Memory { get; }
    internal CommandStream Stream { get; }
    internal VulkanBuffers Buffers { get; }
    internal VulkanTextures Textures { get; }
    internal VulkanPrograms Programs { get; }
    internal GraphicsPipelines Pipelines { get; }
    internal WindowTarget Window { get; }
    internal DrawRecorder Recorder { get; }
    internal VulkanQueries Queries { get; }
    internal GlBindings Bindings { get; }

    private static unsafe string[] RequiredExtensions(Silk.NET.Core.Contexts.IVkSurface surface)
    {
        var names = surface.GetRequiredExtensions(out var count);
        return SilkMarshal.PtrToStringArray((nint)names, (int)count);
    }

    private static unsafe SurfaceKHR CreateSurface(Silk.NET.Core.Contexts.IVkSurface surface, Instance instance) =>
        surface.Create<AllocationCallbacks>(instance.ToHandle(), null).ToSurface();

    private void OnResize(Vector2D<int> size)
    {
        if (!Window.NeedsResize(size)) return;
        Recorder.Interrupt();
        Window.Resize(size);
        Recorder.TargetChanged();
    }

    /// <summary>Shows the frame: this renderer's buffer swap.</summary>
    internal void Present()
    {
        if (!_disposed) Window.Present();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _window.FramebufferResize -= OnResize;
        Stream.Finish();
        Device.WaitIdle();
        Queries.Dispose();
        Recorder.Dispose();
        Window.Dispose();
        Textures.Dispose();
        Programs.Dispose();
        Pipelines.Dispose();
        Stream.Dispose();
        Buffers.Dispose();
        Memory.Dispose();
        Device.Dispose();
    }
}
