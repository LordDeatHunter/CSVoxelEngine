using System.Numerics;
using VoxelEngine.UI;
using VoxelEngine.UI.Building;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Stations;

/// <summary>
/// The sign beside the building site looked at (<see cref="SiteSign"/>, laid out by <see cref="SiteSignLayout"/>), in the
/// frame, colors and fonts every panel shares. Render thread only; owns no GL resources.
/// </summary>
internal sealed class SiteSignRenderer(UIRenderer ui)
{
    internal void Draw(SiteSign sign, float time)
    {
        if (ui.Font == null) return;
        var canvas = ui.ScreenSize;
        var panel = SiteSignLayout.Panel(sign.Rows.Count, canvas);
        ui.DrawPanelFrame(panel);
        var (title, subtitle) = SiteSignLayout.Heading(panel);
        var head = ui.FitLine(sign.Title.ToUpperInvariant(), ui.HeadScale, SiteSignLayout.LineWidth);
        ui.DrawTextCenteredY(head.Text, title.X, title.Y, head.Scale, AccentAmber);

        using var _ = ui.UseFont(UiFont.Body);
        var line = ui.FitLine(sign.Subtitle, ui.CountScale, SiteSignLayout.LineWidth);
        ui.DrawTextCenteredY(line.Text, subtitle.X, subtitle.Y, line.Scale, DescriptionTint);

        ui.EnsureDepthCleared();
        for (var i = 0; i < sign.Rows.Count; i++) DrawRow(sign.Rows[i], SiteSignLayout.Row(panel, i), time);

        var hint = ui.FitLine(sign.Hint, ui.CountScale, SiteSignLayout.HintMaxWidth(canvas));
        var plate = SiteSignLayout.Hint(panel, ui.TextWidth(hint.Text, hint.Scale), canvas);
        ui.Bevel.Draw(plate, Bevels.Panel);
        ui.DrawTextMiddle(hint.Text, plate.Center, hint.Scale, Paint);
    }

    private void DrawRow(in SiteSignRow part, in UiRect row, float time)
    {
        ui.Bevel.Draw(row, part.InHand ? Bevels.Card with { Outline = AccentAmber } : Bevels.Card);
        var icon = SiteSignLayout.Icon(row);
        if (part.Icon != 0)
            ui.DrawIdIcon(icon.Center, icon.Size.X, part.Icon, 0f, time);
        else
        {
            ui.Bevel.Inset(icon);
            ui.DrawTextMiddle("?", icon.Center, ui.HeadScale, Paint);
        }

        var stock = part.IsFull ? "all in" : part.InHand ? "in hand" : part.Carried > 0 ? $"carry {part.Carried}" : "";
        var stockWidth = ui.TextWidth(stock, ui.CountScale);
        var stockAt = SiteSignLayout.Stock(row);
        ui.DrawTextCenteredY(stock, stockAt.X - stockWidth, stockAt.Y, ui.CountScale, part is { InHand: true, IsFull: false } ? AccentAmber : ReadyGreen);

        var nameAt = SiteSignLayout.Name(row);
        var name = ui.FitLine(part.Name, ui.CountScale, stockAt.X - stockWidth - Space.Md - nameAt.X);
        ui.DrawTextCenteredY(name.Text, nameAt.X, nameAt.Y, name.Scale, Paint);
        var countAt = SiteSignLayout.Count(row);
        ui.DrawTextCenteredY($"{part.Have}/{part.Need}", countAt.X, countAt.Y, ui.CountScale, part.IsFull ? ReadyGreen : DangerRed);

        var bar = SiteSignLayout.Bar(row);
        ui.Bevel.Inset(bar);
        var fill = bar.Inset(3f);
        var width = fill.Size.X * MathUtils.Clamp01(part.Have / (float)part.Need);
        if (width > 0f)
            ui.DrawRect(new Vector2(fill.Left + width * 0.5f, fill.Center.Y), new Vector2(width, fill.Size.Y), part.IsFull ? ReadyGreen : AccentAmber);
    }
}
