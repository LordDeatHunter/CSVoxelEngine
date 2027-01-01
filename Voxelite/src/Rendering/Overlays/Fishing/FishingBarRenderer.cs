using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.UI.Fishing;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Fishing;

/// <summary>
/// The reel minigame's HUD bar (<see cref="FishingBarState"/>): a frame, a label saying what to do or how it ended, the
/// catch's progress strip, the bar with its highlighted zone (green while the marker is in it), an arrow on the side the
/// fish pulls toward and the marker, and the outside timer filling red. Every rectangle comes from
/// <see cref="FishingBarLayout"/>. Draws through the <see cref="UIRenderer"/> primitives. Render thread only.
/// </summary>
internal sealed class FishingBarRenderer(UIRenderer ui)
{
    private static readonly Rgba Track = Rgba.Gray(0.06f, 0.85f);
    private static readonly Rgba ZoneIdle = new(70, 140, 90, 200);
    private static readonly Rgba Marker = Rgba.White;
    private static readonly Rgba MarkerEdge = Rgba.Gray(0.05f);

    /// <summary>Draws <paramref name="bar"/>.</summary>
    internal void Draw(FishingBarState bar)
    {
        var canvas = ui.ScreenSize;
        ui.Bevel.Tile(FishingBarLayout.Frame(canvas));

        var label = FishingBarLayout.Label(canvas);
        var (text, color) = LabelOf(bar.Outcome);
        ui.DrawTextCentered(text, label.Center.X, label.Top, ui.CountScale, color);

        var progress = FishingBarLayout.ProgressStrip(canvas);
        DrawFill(progress, bar.Progress, AccentAmber);

        var track = FishingBarLayout.Bar(canvas);
        ui.DrawRect(track.Center, track.Size, Track);
        var zone = FishingBarLayout.Zone(canvas, FishingConfig.ZoneHalfWidth);
        var inZone = bar.Marker >= -FishingConfig.ZoneHalfWidth && bar.Marker <= FishingConfig.ZoneHalfWidth;
        ui.DrawRect(zone.Center, zone.Size, inZone ? ReadyGreen : ZoneIdle);

        // The fish's pull: a small block hugging the end it drags toward
        var pullX = bar.PullSide < 0 ? track.Left + 6f : track.Right - 6f;
        ui.DrawRect(new Vector2(pullX, track.Center.Y), new Vector2(6f, track.Size.Y * 0.5f), DangerRed);

        var markerX = FishingBarLayout.MarkerX(canvas, bar.Marker);
        var markerSize = new Vector2(FishingBarLayout.MarkerWidth, track.Size.Y + 8f);
        ui.DrawRect(new Vector2(markerX, track.Center.Y), markerSize + new Vector2(4f), MarkerEdge);
        ui.DrawRect(new Vector2(markerX, track.Center.Y), markerSize, Marker);

        DrawFill(FishingBarLayout.OutsideStrip(canvas), bar.OutsideShare, DangerRed);
    }

    // A strip's dark track and its share filled from the left
    private void DrawFill(UI.Widgets.UiRect strip, float share, Rgba color)
    {
        ui.DrawRect(strip.Center, strip.Size, Track);
        var width = strip.Size.X * MathUtils.Clamp01(share);
        if (width <= 0f) return;
        ui.DrawRect(new Vector2(strip.Left + width * 0.5f, strip.Center.Y), new Vector2(width, strip.Size.Y), color);
    }

    private static (string Text, Rgba Color) LabelOf(FishingOutcome outcome) => outcome switch
    {
        FishingOutcome.Caught => ("Caught!", ReadyGreen),
        FishingOutcome.Snapped => ("It tore free!", DangerRed),
        FishingOutcome.Escaped => ("It got away", DangerRed),
        _ => ("Hold left / right to keep it in the zone", Rgba.White),
    };
}
