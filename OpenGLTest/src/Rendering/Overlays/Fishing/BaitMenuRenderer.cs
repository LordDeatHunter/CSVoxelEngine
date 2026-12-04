using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Fishing;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Fishing;

/// <summary>
/// The fishing rod's bait menu in the work-station list's dress: the panel frame, the title, a line naming the bait on
/// the hook, a grid of bait cards (icon, name and count, the one on the hook framed) with a hover look, and the TAKE OFF
/// and CLOSE buttons. Every rectangle comes from <see cref="BaitMenuLayout"/>, which the clicks read too. Draws through
/// the <see cref="UIRenderer"/> primitives. Render thread only.
/// </summary>
internal sealed class BaitMenuRenderer(UIRenderer ui)
{
    private const float CardIcon = 36f;
    private const float Margin = 10f;

    /// <summary>Draws the menu <paramref name="view"/> holds; <paramref name="time"/> and <paramref name="headingDegrees"/>
    /// pick an animated icon's frame.</summary>
    internal void Draw(BaitMenuView view, float time, float headingDegrees)
    {
        var canvas = ui.ScreenSize;
        ui.DrawPanelFrame(BaitMenuLayout.Panel(canvas));
        var title = BaitMenuLayout.Title(canvas);
        ui.DrawTextCenteredY("Bait", title.Left, title.Center.Y, ui.HeadScale, AccentAmber);

        var line = BaitMenuLayout.CurrentLine(canvas);
        var current = view.Current.IsBaited
            ? $"On the hook: {Inventory.DisplayName(view.Current.BaitId)} x{view.Current.Count}"
            : "The hook is bare";
        ui.DrawTextCenteredY(ui.FittedText(current, ui.CountScale, line.Size.X), line.Left, line.Center.Y, ui.CountScale,
            TextDim);

        if (view.Baits.Count == 0)
        {
            var grid = BaitMenuLayout.Grid(canvas);
            ui.DrawTextCentered("No bait in your pack: worms, meat, claws and slime will do", grid.Center.X, grid.Top + Margin,
                ui.CountScale, TextDim);
        }
        else
        {
            // The icons draw with depth; the pass's one depth clear has to come first
            ui.EnsureDepthCleared();
            var shown = Math.Min(view.Baits.Count, BaitMenuLayout.Capacity(canvas));
            for (var i = 0; i < shown; i++)
                DrawCard(BaitMenuLayout.Card(i, canvas), view.Baits[i], view.Baits[i].Id == view.Current.BaitId,
                    view.Hover, time, headingDegrees);
        }

        ui.Bevel.Button(BaitMenuLayout.TakeOffButton(canvas), "TAKE OFF", view.Current.IsBaited, SlotBorderColor);
        ui.Bevel.Button(BaitMenuLayout.CloseButton(canvas), "CLOSE", true, SlotBorderColor);
    }

    private void DrawCard(UiRect card, (ushort Id, int Count) bait, bool onHook, Vector2? hover, float time,
        float headingDegrees)
    {
        var hovered = hover is { } p && card.Contains(p);
        ui.Bevel.Tile(card, onHook ? AccentAmber : null, hovered);
        var iconCenter = new Vector2(card.Left + Margin + CardIcon * 0.5f, card.Center.Y);
        ui.DrawIdIcon(iconCenter, CardIcon, bait.Id, headingDegrees, time);
        var textLeft = iconCenter.X + CardIcon * 0.5f + Margin;
        var textWidth = card.Right - Margin - textLeft;
        ui.DrawTextCenteredY(ui.FittedText(Inventory.DisplayName(bait.Id), ui.CountScale, textWidth), textLeft,
            card.Center.Y - 11f, ui.CountScale, Rgba.White);
        ui.DrawTextCenteredY(ui.FittedText($"x{bait.Count}", ui.CountScale, textWidth), textLeft,
            card.Center.Y + 11f, ui.CountScale, TextDim);
    }
}
