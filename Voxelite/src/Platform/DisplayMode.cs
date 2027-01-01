using System;
using Silk.NET.GLFW;
using Silk.NET.Maths;
using Silk.NET.Windowing;
using VoxelEngine.Settings;
using Monitor = Silk.NET.GLFW.Monitor;

namespace VoxelEngine.Platform;

/// <summary>
/// Puts the live window into a <see cref="WindowMode"/>, on the monitor it is on. It talks to GLFW directly:
/// Silk.NET's own fullscreen always takes the primary monitor, and one <c>glfwSetWindowMonitor</c> call moves, sizes and
/// changes the mode at once, so the renderers see one resize and keep their context or surface. What the window became is
/// read back afterwards rather than trusted. Main thread only.
/// </summary>
internal sealed unsafe class DisplayMode(IWindow window)
{
    private readonly Glfw _glfw = GlfwProvider.GLFW.Value;
    // Where the window stood when it last left Windowed
    private Vector2D<int>? _place;

    /// <summary>The mode the window is in.</summary>
    internal WindowMode Current { get; private set; }

    /// <summary>Changes to <paramref name="mode"/>; <paramref name="resolution"/> is the size of a Windowed window, which goes
    /// back to where it last stood, or to the middle of the monitor when it was Windowed already. A mode that does not take
    /// leaves the window Windowed, which <see cref="Current"/> then says.</summary>
    internal void Apply(WindowMode mode, Vector2D<int> resolution)
    {
        if (window.Native?.Glfw is not { } native) return;
        var handle = (WindowHandle*)native;

        // Silk.NET's callback throws, through GLFW's own frames; here an error only matters if the mode did not take
        string? error = null;
        GlfwCallbacks.ErrorCallback note = (code, text) => error ??= $"{code}: {text}";
        _glfw.SetErrorCallback(note);
        try
        {
            var monitor = MonitorOf(handle);
            LeaveCurrent(handle, mode);
            if (mode != WindowMode.Windowed && !(monitor != null && Cover(handle, monitor, mode)))
            {
                Log.Warn($"The window could not go {mode} ({error ?? "the desktop refused it"}); it stays windowed");
                mode = WindowMode.Windowed;
            }
            if (mode == WindowMode.Windowed) ShowWindowed(handle, monitor, resolution);
            Current = mode;
        }
        finally
        {
            _glfw.SetErrorCallback(Glfw.ErrorCallback);
            GC.KeepAlive(note);
        }
    }

    // Remembers a window's place, once it is back from being maximized or minimized: it would keep that state, and its size with it
    private void LeaveCurrent(WindowHandle* handle, WindowMode next)
    {
        if (_glfw.GetWindowMonitor(handle) == null
            && (_glfw.GetWindowAttrib(handle, WindowAttributeGetter.Maximized) || _glfw.GetWindowAttrib(handle, WindowAttributeGetter.Iconified)))
            _glfw.RestoreWindow(handle);
        if (Current != WindowMode.Windowed) return;
        _place = null;
        if (next == WindowMode.Windowed || !window.IsVisible) return;
        _glfw.GetWindowPos(handle, out var x, out var y);
        _place = new Vector2D<int>(x, y);
    }

    // Borderless or Fullscreen over the whole monitor at the desktop's resolution; false when the window did not become that
    private bool Cover(WindowHandle* handle, Monitor* monitor, WindowMode mode)
    {
        var desktop = _glfw.GetVideoMode(monitor);
        if (desktop == null) return false;
        var (width, height, rate) = (desktop->Width, desktop->Height, desktop->RefreshRate);
        if (mode == WindowMode.Fullscreen)
        {
            _glfw.SetWindowMonitor(handle, monitor, 0, 0, width, height, rate);
            return _glfw.GetWindowMonitor(handle) == monitor;
        }

        _glfw.GetMonitorPos(monitor, out var left, out var top);
        // The border goes first, or the desktop caps the size at what fits with it
        _glfw.SetWindowAttrib(handle, WindowAttributeSetter.Decorated, false);
        _glfw.SetWindowMonitor(handle, null, left, top, width, height, 0);
        // Again for a window that was Fullscreen, which only takes a border's change once it is not
        _glfw.SetWindowAttrib(handle, WindowAttributeSetter.Decorated, false);
        _glfw.GetWindowSize(handle, out var gotWidth, out var gotHeight);
        return _glfw.GetWindowMonitor(handle) == null && gotWidth == width && gotHeight == height;
    }

    private void ShowWindowed(WindowHandle* handle, Monitor* monitor, Vector2D<int> size)
    {
        _glfw.GetWindowPos(handle, out var x, out var y);
        // Size before border, or the border would first go round a window as large as the monitor
        _glfw.SetWindowMonitor(handle, null, x, y, size.X, size.Y, 0);
        _glfw.SetWindowAttrib(handle, WindowAttributeSetter.Decorated, true);
        // The border's size is only known now that the window has one
        _glfw.GetWindowFrameSize(handle, out var left, out var top, out var right, out var bottom);
        if (_place is { } place && TitleBarReachable(place, size.X, top))
            _glfw.SetWindowPos(handle, place.X, place.Y);
        else if (monitor != null)
        {
            _glfw.GetMonitorWorkarea(monitor, out var areaX, out var areaY, out var areaWidth, out var areaHeight);
            _glfw.SetWindowPos(handle, areaX + Centered(areaWidth, size.X, left, right), areaY + Centered(areaHeight, size.Y, top, bottom));
        }
        // A place on a monitor of another scale resizes the window on the way there
        _glfw.GetWindowSize(handle, out var width, out var height);
        if (width != size.X || height != size.Y) _glfw.SetWindowSize(handle, size.X, size.Y);
    }

    // Where the inside of a window starts in an area so that it is centered with its border, its near border never outside:
    // a window larger than the monitor keeps its title bar in reach
    private static int Centered(int area, int size, int near, int far) => Math.Max(0, (area - near - size - far) / 2) + near;

    // Whether the title bar over a window at a place lies on a monitor that is still there
    private bool TitleBarReachable(Vector2D<int> place, int width, int titleBar)
    {
        var (x, y) = (place.X + width / 2, place.Y - titleBar / 2);
        var monitors = _glfw.GetMonitors(out var count);
        for (var i = 0; i < count; i++)
        {
            _glfw.GetMonitorWorkarea(monitors[i], out var left, out var top, out var areaWidth, out var areaHeight);
            if (x >= left && x < left + areaWidth && y >= top && y < top + areaHeight) return true;
        }
        return false;
    }

    // The monitor the window covers most of, the primary one when it is off them all
    private Monitor* MonitorOf(WindowHandle* handle)
    {
        var own = _glfw.GetWindowMonitor(handle);
        if (own != null) return own;
        _glfw.GetWindowPos(handle, out var x, out var y);
        _glfw.GetWindowSize(handle, out var width, out var height);
        var best = _glfw.GetPrimaryMonitor();
        var most = 0L;
        var monitors = _glfw.GetMonitors(out var count);
        for (var i = 0; i < count; i++)
        {
            var mode = _glfw.GetVideoMode(monitors[i]);
            if (mode == null) continue;
            _glfw.GetMonitorPos(monitors[i], out var left, out var top);
            long across = Math.Min(x + width, left + mode->Width) - Math.Max(x, left);
            long down = Math.Min(y + height, top + mode->Height) - Math.Max(y, top);
            if (across <= 0 || down <= 0 || across * down <= most) continue;
            best = monitors[i];
            most = across * down;
        }
        return best;
    }
}
