using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.Rendering.Overlays.UIRenderer;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Menus;

/// <summary>
/// The loading screen of <see cref="UIRenderer"/>: the opaque loading and saving frames, and over the first playing
/// frames the same picture, whole and then vanishing tile by tile (<see cref="LoadingMosaicRenderer"/>). Draws through the
/// owner's primitives. Render thread only.
/// </summary>
internal sealed class LoadingScreenRenderer : IDisposable
{
    private readonly UIRenderer _ui;
    private readonly LoadingMosaicRenderer _mosaic;

    // The percentage strings, each formatted once, so an idle loading screen allocates nothing per frame.
    private readonly string?[] _percentTexts = new string?[101];

    internal LoadingScreenRenderer(GL gl, UIRenderer ui)
    {
        _ui = ui;
        _mosaic = new LoadingMosaicRenderer(gl, ui);
    }

    public void Dispose() => _mosaic.Dispose();

    /// <summary>Frees what the last reveal held, once the screen is gone; nothing to do most frames.</summary>
    internal void ReleaseReveal() => _mosaic.Release();

    /// <summary>A loading or saving frame with nothing behind it: the picture and the card.</summary>
    internal void DrawLoadingScreen(LoadingScreenView view, double time)
    {
        _ui.Menu.Backdrop.DrawLoading(view.BackdropPath, (float)time);
        DrawCard(view, time, 1f);
    }

    /// <summary>
    /// The loading screen over the playing world's first frames. Until the reveal (and until a picture of it was
    /// taken) it covers the frame exactly as before; then the picture's tiles vanish over the game
    /// (<see cref="LoadingScreenView.RevealProgress"/>) while the card fades with <see cref="LoadingScreenView.CardAlpha"/>.
    /// </summary>
    internal void DrawOverWorld(LoadingScreenView view, double time)
    {
        if (view.IsRevealing && _mosaic.HasPicture)
        {
            _mosaic.Draw(view.RevealProgress);
            DrawCard(view, time, view.CardAlpha);
            return;
        }
        _ui.Menu.Backdrop.DrawLoading(view.BackdropPath, (float)time);
        _mosaic.TakePicture();
        DrawCard(view, time, 1f);
    }

    /// <summary>
    /// The card: the world name, an animated spinner (a pure function of the window
    /// clock, so a hitch never stalls it), the caption and, for <see cref="LoadingScreenKind.Loading"/>,
    /// a sunken progress bar with its amber fill and percentage, all multiplied by <paramref name="alpha"/>.
    /// Geometry comes from <see cref="LoadingScreenLayout"/>.
    /// </summary>
    private void DrawCard(LoadingScreenView view, double time, float alpha)
    {
        var fade = MathUtils.Clamp01(alpha);
        var screen = _ui.ScreenSize;
        if (fade <= 0f) return;

        // The fade multiplies every draw below (the card, the bar, the text) through the overlay alpha
        _ui.SetOverlay(Vector2.Zero, fade);
        try
        {
            var barSize = LoadingScreenLayout.BarSize;
            _ui.Bevel.Panel(LoadingScreenLayout.Card(screen));
            if (!string.IsNullOrEmpty(view.WorldName))
                _ui.TextBlocks.Draw(view.WorldName, LoadingScreenLayout.TitleRect(screen), _ui.HeadScale, Rgba.White,
                    TextAlign.Center, middle: true);
            using (_ui.UseFont(UiFont.Body))
                _ui.DrawTextCentered(view.Caption, screen.X * 0.5f, LoadingScreenLayout.CaptionTop(screen),
                    _ui.CountScale, TextDim);

            DrawSpinner(screen, LoadingScreenLayout.SpinnerPhase(time));

            if (view.Kind == LoadingScreenKind.Loading)
            {
                var bar = new UiRect(LoadingScreenLayout.BarCenter(screen), barSize);
                _ui.Bevel.Inset(bar);
                var progress = MathUtils.Clamp01(view.ShownProgress);
                if (progress > 0f)
                {
                    var fill = UiRect.FromTopLeft(new Vector2(bar.Left + 4f, bar.Top + 4f),
                        new Vector2((bar.Size.X - 8f) * progress, bar.Size.Y - 8f));
                    _ui.Bevel.Draw(fill, BevelStyle.Gradient(new Rgba(246, 208, 118), new Rgba(176, 128, 44)));
                }
                _ui.DrawTextCentered(PercentText(progress), screen.X * 0.5f,
                    LoadingScreenLayout.PercentTop(screen), _ui.CountScale, Rgba.White);
            }
        }
        finally
        {
            _ui.ClearOverlay();
        }
    }

    /// <summary>
    /// The spinner: a faint full ring, then a bright arc laid out backward from the head at
    /// <paramref name="phase"/>. The arc's segments follow the head rather than sitting on fixed ring
    /// positions, so it turns continuously instead of stepping from slot to slot.
    /// </summary>
    private void DrawSpinner(Vector2 screen, float phase)
    {
        const int segments = HudConfig.LoadingSpinnerSegments;
        const float thickness = LoadingScreenLayout.SpinnerThickness;
        var track = Faded(AccentAmber, LoadingScreenLayout.SpinnerTrackBrightness);
        for (var s = 0; s < segments; s++)
            _ui.Quests.DrawLine(LoadingScreenLayout.SpinnerPoint(screen, (float)s / segments),
                LoadingScreenLayout.SpinnerPoint(screen, (float)(s + 1) / segments), thickness, track);

        const float step = HudConfig.LoadingSpinnerTailTurns / segments;
        for (var s = 0; s < segments; s++)
        {
            var brightness = LoadingScreenLayout.ArcBrightness((s + 0.5f) * step);
            _ui.Quests.DrawLine(LoadingScreenLayout.SpinnerPoint(screen, phase - s * step),
                LoadingScreenLayout.SpinnerPoint(screen, phase - (s + 1) * step), thickness,
                Faded(AccentAmber, brightness));
        }
    }

    private string PercentText(float progress)
    {
        var p = Math.Clamp((int)MathF.Round(progress * 100f), 0, 100);
        return _percentTexts[p] ??= $"{p}%";
    }
}
