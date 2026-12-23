using Silk.NET.Windowing;
using VoxelEngine.Audio;
using VoxelEngine.Rendering;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.App;

/// <summary>
/// The loading screen over a world that already plays: it still covers the first frames, then breaks apart over them
/// (<see cref="LoadingMosaic"/>). Advances the view's break and sounds its crack on the update side, and draws it, or
/// frees what the last break held, on the render side. Built by Program; main thread only.
/// </summary>
internal sealed class LoadingCover(LoadingScreenView view, RenderManager renderManager, SfxManager? sfx)
{
    /// <summary>One update of a playing world's frame: nothing once the screen is gone.</summary>
    internal void Advance(double deltaTime)
    {
        if (view.IsFinished) return;
        var wasBreaking = view.IsBreaking;
        view.Update(1f, true, (float)deltaTime);
        if (view.IsBreaking && !wasBreaking)
            sfx?.Play(SfxLibrary.LoadingBreakGroup, SfxLibrary.LoadingBreakVolume);
    }

    /// <summary>Draws the screen over the world frame just rendered (framebuffer 0 bound), or releases the break.</summary>
    internal void Draw(IWindow window)
    {
        if (view.IsFinished)
            Release();
        else
            renderManager.UiPasses.RenderLoadingOverlay(window, view, window.Time);
    }

    /// <summary>Frees what the last break held once the screen is gone; nothing to do most frames.</summary>
    internal void Release()
    {
        if (view.IsFinished)
            renderManager.Ui.LoadingScreen.ReleaseBreak();
    }
}
