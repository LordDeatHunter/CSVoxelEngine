using Silk.NET.Windowing;
using VoxelEngine.Rendering;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.App;

/// <summary>
/// The loading screen over a world that already plays: it still covers the first frames, then its tiles vanish over them
/// (<see cref="LoadingMosaic"/>). Advances the view's reveal on the update side, and draws it, or frees what the last
/// reveal held, on the render side. Built by Program; main thread only.
/// </summary>
internal sealed class LoadingCover(LoadingScreenView view, RenderManager renderManager)
{
    /// <summary>One update of a playing world's frame: nothing once the screen is gone.</summary>
    internal void Advance(double deltaTime)
    {
        if (view.IsFinished) return;
        view.Update(1f, true, (float)deltaTime);
    }

    /// <summary>Draws the screen over the world frame just rendered (framebuffer 0 bound), or releases the reveal.</summary>
    internal void Draw(IWindow window)
    {
        if (view.IsFinished)
            Release();
        else
            renderManager.UiPasses.RenderLoadingOverlay(window, view, window.Time);
    }

    /// <summary>Frees what the last reveal held once the screen is gone; nothing to do most frames.</summary>
    internal void Release()
    {
        if (view.IsFinished)
            renderManager.Ui.LoadingScreen.ReleaseReveal();
    }
}
