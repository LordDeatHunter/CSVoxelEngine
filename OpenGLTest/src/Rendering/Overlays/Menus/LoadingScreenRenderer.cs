using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.Rendering.Overlays.UIRenderer;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Menus;

/// <summary>
/// The loading screen of <see cref="UIRenderer"/>: the opaque loading and saving frames and the
/// fade over the first playing frames. Draws through the owner's primitives. Render thread only.
/// </summary>
internal sealed class LoadingScreenRenderer
{
    private readonly UIRenderer _ui;

    // The percentage strings, each formatted once, so an idle loading screen allocates nothing per frame.
    private readonly string?[] _percentTexts = new string?[101];

    internal LoadingScreenRenderer(UIRenderer ui)
    {
        _ui = ui;
    }

    /// <summary>
    /// The loading screen: a card with the world name, an animated spinner (a pure function of the window
    /// clock, so a hitch never stalls it), the caption and, for <see cref="LoadingScreenKind.Loading"/>,
    /// a sunken progress bar with its amber fill and percentage. <paramref name="opaque"/> draws the menu's backdrop
    /// (a loading or saving frame, with nothing behind it); otherwise a flat backdrop takes
    /// <see cref="LoadingScreenView.FadeAlpha"/>, which is the fade over the first playing frames.
    /// Every other element is multiplied by the fade alpha either way. Geometry comes from
    /// <see cref="LoadingScreenLayout"/>.
    /// </summary>
    internal void DrawLoadingScreen(LoadingScreenView view, double time, bool opaque)
    {
        var fade = MathUtils.Clamp01(view.FadeAlpha);
        var screen = _ui.ScreenSize;
        if (opaque)
            _ui.Menu.Backdrop.Draw((float)time);
        else
            _ui.DrawRect(screen * 0.5f, screen, Faded(MenuBackdropFill, fade));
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

            const int dots = HudConfig.LoadingSpinnerDots;
            var phase = LoadingScreenLayout.SpinnerPhase(time);
            for (var d = 0; d < dots; d++)
            {
                var brightness = LoadingScreenLayout.DotBrightness(d, dots, phase);
                _ui.DrawSquare(LoadingScreenLayout.DotCenter(screen, d, dots), LoadingScreenLayout.DotSize,
                    Faded(AccentAmber, brightness));
            }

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

    private string PercentText(float progress)
    {
        var p = Math.Clamp((int)MathF.Round(progress * 100f), 0, 100);
        return _percentTexts[p] ??= $"{p}%";
    }
}
