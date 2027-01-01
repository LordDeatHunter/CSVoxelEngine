using System;
using Silk.NET.Windowing;
using Silk.NET.Maths;
using VoxelEngine.Graphics.Vulkan;
using VoxelEngine.Settings;
using VoxelEngine.UI;

namespace VoxelEngine.Platform;

public class WindowManager : IDisposable
{
    private readonly DisplayMode _display;

    public IWindow Window { get; private set; }

    public WindowManager()
    {
        // A scripted run is a plain window at the place and size its shots are taken at, whatever mode is saved
        var scripted = LaunchMode.BypassesMenu(Environment.GetEnvironmentVariable);
        var maxFps = GameSettings.MaxFpsOptions[
            Math.Clamp(GameSettings.MaxFpsIndex, 0, GameSettings.MaxFpsOptions.Length - 1)];
        var renderer = RendererChoice.Start(GameSettings.Renderer, Environment.GetEnvironmentVariable(RendererChoice.Variable),
            VulkanDevice.Unsupported);
        var windowOptions = WindowOptions.Default with
        {
            Title = "OpenGL Test",
            PreferredDepthBufferBits = 24,
            PreferredStencilBufferBits = 8,
            Size = Resolution,
            // Shown once it is in its mode, so no other one flashes up first
            IsVisible = scripted,
            // Debug contexts add driver-side validation overhead; switch back to ContextFlags.Debug when debugging GL issues
            API = renderer == RendererKind.Vulkan
                ? GraphicsAPI.DefaultVulkan
                : new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.Default, new APIVersion(4, 6)),
            VSync = GameSettings.VSync,
            UpdatesPerSecond = maxFps,
            FramesPerSecond = maxFps,
        };

        Window = Silk.NET.Windowing.Window.Create(windowOptions);
        _display = new DisplayMode(Window);
        // The icon and the mode need the native window, which exists once the window has loaded.
        Window.Load += () =>
        {
            WindowIcon.Apply(Window);
            if (scripted) return;
            ApplyDisplay();
            Window.IsVisible = true;
            // Going fullscreen shows a window without giving it the keyboard
            Window.Focus();
        };
    }

    private static Vector2D<int> Resolution
    {
        get
        {
            var (w, h) = GameSettings.Resolutions[Math.Clamp(GameSettings.ResolutionIndex, 0, GameSettings.Resolutions.Length - 1)];
            return new Vector2D<int>(w, h);
        }
    }

    /// <summary>Puts the window into the picked mode, at the picked resolution when that is Windowed. A mode the desktop
    /// refuses becomes Windowed in the settings too.</summary>
    internal void ApplyDisplay()
    {
        _display.Apply(GameSettings.WindowMode, Resolution);
        if (_display.Current == GameSettings.WindowMode) return;
        GameSettings.WindowMode = _display.Current;
        GameSettings.Save();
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