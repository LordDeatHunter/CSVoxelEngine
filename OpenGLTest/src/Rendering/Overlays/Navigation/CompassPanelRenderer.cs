using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.CompassPanel;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Navigation;

/// <summary>The compass's panel (<see cref="CompassPanelView"/>, laid out by <see cref="CompassPanelLayout"/>): a row per
/// kind of icon, its name and its switch. Render thread only.</summary>
internal sealed class CompassPanelRenderer(UIRenderer ui)
{
    private const float Margin = 12f;
    private const float IconSize = 28f;

    private static readonly Rgba RowFill = Look.InsetHover.FillTop.WithAlpha(0.35f);

    internal void Draw(CompassPanelView view)
    {
        var canvas = ui.ScreenSize;
        var kinds = view.Kinds;
        ui.DrawPanelFrame(CompassPanelLayout.Panel(canvas, kinds.Count));
        var title = CompassPanelLayout.Title(canvas, kinds.Count);
        ui.DrawTextCenteredY("COMPASS ICONS", title.Left, title.Center.Y, ui.HeadScale, AccentAmber);

        for (var i = 0; i < kinds.Count; i++)
        {
            var row = CompassPanelLayout.Row(canvas, kinds.Count, i);
            var shown = !GameSettings.HiddenCompassKinds.Contains(kinds[i].Key);
            ui.DrawRect(row.Center, row.Size, ui.IsHovered(row.Center, row.Size) ? HoverBackground : RowFill);
            var iconAt = new Vector2(row.Left + Margin + IconSize * 0.5f, row.Center.Y);
            ui.MapIcons.DrawMarker(kinds[i].Pin, iconAt, IconSize, 0f, shown ? 1f : 0.35f);
            ui.DrawTextCenteredY(kinds[i].Label, iconAt.X + IconSize * 0.5f + Margin, row.Center.Y, ui.CountScale,
                shown ? Rgba.White : TextDim);
            ui.Bevel.Toggle(CompassPanelLayout.Switch(row), shown ? "ON" : "OFF", shown, ReadyGreen);
        }

        using (ui.UseFont(UiFont.Body))
            ui.TextBlocks.Draw("The compass shows the nearest of each kind, and every other player. The map shows them all.",
                CompassPanelLayout.Hint(canvas, kinds.Count), ui.CountScale, TextDim, TextAlign.Center, middle: true);
    }
}
