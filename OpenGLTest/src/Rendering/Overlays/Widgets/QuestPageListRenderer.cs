using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using VoxelEngine.Content.Quests;
using VoxelEngine.UI;
using VoxelEngine.UI.Quests;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Widgets;

/// <summary>
/// Draws the quest book's page list (<see cref="QuestPageList"/>) for the game's book and the DevStudio quest editor: an
/// opaque panel with one row per page, its icon, its name over its tally, its number key, the open page ringed in amber
/// and a lit lamp on a marked one. Render thread only.
/// </summary>
internal static class QuestPageListRenderer
{
    private const float FramePad = 8f;
    private const float IconSize = 34f;
    private const float TextLeft = 58f;
    private const float LampSize = 14f;

    /// <summary>Draws the list with page <paramref name="open"/> picked; <paramref name="row"/> says what each page's row
    /// reads.</summary>
    internal static void Draw(UIRenderer ui, QuestPageList list, IReadOnlyList<QuestPage> pages, int open,
        Func<int, QuestPageRow> row, float time)
    {
        // The graph's icons wrote depth where the list now covers them; the list's own icons must draw over
        ui.ClearDepthForOverlay();
        ui.DrawPanelFrame(list.Bounds.Inset(-FramePad), opaque: true);
        using var _ = ui.UseFont(UiFont.Body);
        for (var i = 0; i < pages.Count; i++)
            DrawRow(ui, list.Row(i), pages[i], i == open, row(i), time);
    }

    private static void DrawRow(UIRenderer ui, UiRect rect, QuestPage page, bool open, QuestPageRow row, float time)
    {
        ui.Bevel.Tile(rect, open ? AccentAmber : null, ui.IsHovered(rect.Center, rect.Size));
        DrawIcon(ui, page, new Vector2(rect.Left + 30f, rect.Center.Y), IconSize, time);

        var left = rect.Left + TextLeft;
        var key = (page.Index + 1).ToString(CultureInfo.InvariantCulture);
        var keyWidth = ui.TextWidth(key, ui.CountScale);
        var right = rect.Right - 12f;
        var name = ui.FitLine(page.Name, ui.CountScale, right - left - LampSize - Space.Sm);
        ui.DrawTextCenteredY(name.Text, left, rect.Center.Y - 12f, name.Scale, open ? AccentAmber : Paint);
        var tally = ui.FitLine(row.Tally, ui.CountScale, right - left - keyWidth - Space.Sm);
        ui.DrawTextCenteredY(tally.Text, left, rect.Center.Y + 12f, tally.Scale, row.Done ? ReadyGreen : TextDim);
        ui.DrawTextCenteredY(key, right - keyWidth, rect.Center.Y + 12f, ui.CountScale, TextDim);
        if (row.Marked) DrawLamp(ui, new Vector2(right - LampSize * 0.5f, rect.Center.Y - 12f), LampSize);
    }

    /// <summary>A small lit lamp: something new.</summary>
    internal static void DrawLamp(UIRenderer ui, Vector2 center, float size) =>
        ui.Bevel.Draw(new UiRect(center, new Vector2(size)), Bevels.ChipOn);

    /// <summary>A page's icon: its entity's model when the icon names one, otherwise its block or item.</summary>
    internal static void DrawIcon(UIRenderer ui, QuestPage page, Vector2 center, float size, float time)
    {
        if (page.IconEntity != null) ui.EntityIcons.Draw(center, size, page.IconEntity);
        else ui.DrawIdIcon(center, size, page.IconId, 0f, time);
    }
}
