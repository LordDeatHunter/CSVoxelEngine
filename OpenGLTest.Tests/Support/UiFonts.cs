using System;
using VoxelEngine.UI;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// The game's two UI fonts baked headlessly (<see cref="FontMetrics"/>, no GL), matched and scaled exactly as
/// <c>UIRenderer</c> does, so a layout test can measure real text: does every label fit the box it is drawn in.
/// </summary>
public static class UiFonts
{
    private static readonly Lazy<(FontMetrics Display, FontMetrics Body)> Fonts = new(() =>
    {
        var display = new FontMetrics("assets/fonts/kongtext.ttf");
        var body = new FontMetrics("assets/fonts/PixelOperator.ttf");
        body.MatchCapHeight(display);
        return (display, body);
    });

    public static FontMetrics Display => Fonts.Value.Display;

    public static FontMetrics Body => Fonts.Value.Body;

    /// <summary>The body text scale (<c>UIRenderer.CountScale</c>).</summary>
    public static float CountScale => Display.ScaleForCapHeight(UiTheme.TextSize.Body);

    /// <summary>The heading scale (<c>UIRenderer.HeadScale</c>).</summary>
    public static float HeadScale => Display.ScaleForCapHeight(UiTheme.TextSize.Head);

    public static float DisplayWidth(string text, float scale) => Display.MeasureSize(text, scale).X;

    public static float BodyWidth(string text, float scale) => Body.MeasureSize(text, scale).X;

    /// <summary>The widest a button label may be on a button <paramref name="buttonWidth"/> wide at full size.</summary>
    public static float ButtonLabelRoom(float buttonWidth) => buttonWidth - 2f * UiTheme.ButtonLabelPad;
}
