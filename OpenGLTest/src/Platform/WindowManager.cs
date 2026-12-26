using System;
using Silk.NET.Windowing;
using Silk.NET.Maths;
using VoxelEngine.Graphics.Vulkan;
using VoxelEngine.Settings;
using VoxelEngine.UI;

namespace VoxelEngine.Platform;

public class WindowManager : IDisposable
{
    public IWindow Window { get; private set; }

    public WindowManager()
    {
        var (w, h) = GameSettings.Resolutions[
            Math.Clamp(GameSettings.ResolutionIndex, 0, GameSettings.Resolutions.Length - 1)];
        var maxFps = GameSettings.MaxFpsOptions[
            Math.Clamp(GameSettings.MaxFpsIndex, 0, GameSettings.MaxFpsOptions.Length - 1)];
        // Whatever was saved: only VOXEL_RENDERER asks a Mac for the OpenGL it does not have
        if (OperatingSystem.IsMacOS()) GameSettings.Renderer = RendererKind.Vulkan;
        var renderer = RendererChoice.Start(GameSettings.Renderer, Environment.GetEnvironmentVariable(RendererChoice.Variable),
            VulkanProblem);
        var windowOptions = WindowOptions.Default with
        {
            Title = "OpenGL Test",
            PreferredDepthBufferBits = 24,
            PreferredStencilBufferBits = 8,
            Size = new Vector2D<int>(w, h),
            // Debug contexts add driver-side validation overhead; switch back to ContextFlags.Debug when debugging GL issues
            API = renderer == RendererKind.Vulkan
                ? GraphicsAPI.DefaultVulkan
                : new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.Default, new APIVersion(4, 6)),
            VSync = GameSettings.VSync,
            UpdatesPerSecond = maxFps,
            FramesPerSecond = maxFps,
        };

        Window = Silk.NET.Windowing.Window.Create(windowOptions);
        // The icon needs the native window, which exists once the window has loaded.
        Window.Load += () => WindowIcon.Apply(Window);
    }

    // On a Mac there is no OpenGL to fall back to: the window would fail to open and take the process down without a word
    private static string? VulkanProblem()
    {
        if (!OperatingSystem.IsMacOS()) return VulkanDevice.Unsupported();
        var reason = MacVulkanLoader.Use() ? VulkanDevice.Unsupported() : "no Vulkan loader found";
        if (reason == null) return null;
        Console.Error.WriteLine($"The game needs Vulkan on macOS ({reason}). Install it with: brew install vulkan-loader molten-vk");
        Environment.Exit(1);
        return reason;
    }

    public void Run()
    {
        Window.Run();
    }

    public void Dispose()
    {
        Window.Dispose();
    }
}