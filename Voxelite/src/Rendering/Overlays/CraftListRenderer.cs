using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Data;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.UI;
using VoxelEngine.UI.Crafting;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The crafting page's list (<see cref="CraftList"/>): a row per item with what it takes at its right, the open row's ways
/// under it, and on the row that just made something how many it made. Positions come from the layouts the clicks read
/// (<see cref="CraftListLayout"/>, <see cref="CraftRowLayout"/>, <see cref="CraftWaysLayout"/>), colors and boxes from the
/// theme. Render thread only.
/// </summary>
internal sealed class CraftListRenderer(GL gl, UIRenderer ui)
{
    private const float CountCapHeight = 11f;

    // How strongly the made answer lights its row at first, fading as it goes
    private const float MadeGlow = 0.35f;

    /// <summary>The list for <paramref name="view"/>, as it was last refreshed.</summary>
    internal void Draw(Inventory inventory, InventoryView view, float time, float headingDegrees)
    {
        var list = SidePanelLayout.CraftList(ui.ScreenSize);
        var layout = view.Crafts.Layout;
        var offset = layout.Clamp(view.CraftScroll.Shown, list);
        ui.Bevel.Inset(list);

        // The one full-screen depth clear must not run under the scissor
        ui.EnsureDepthCleared();
        var (sx, sy, sw, sh) = UiCanvas.ScissorRect(new Vector2(list.Left, list.Top) + ui.OverlayOffset, list.Size,
            ui.Scale, ui.WindowSize, ui.FramebufferSize);
        gl.Enable(EnableCap.ScissorTest);
        gl.Scissor(sx, sy, (uint)sw, (uint)sh);
        try
        {
            foreach (var slot in layout.Slots)
            {
                var rect = CraftListLayout.RectOf(slot, offset, list);
                if (rect.Bottom <= list.Top) continue;
                if (rect.Top >= list.Bottom) break;
                switch (slot.Kind)
                {
                    case CraftSlotKind.Row:
                        DrawRow(inventory, view, layout.Rows[slot.Row], slot.Row, rect, list, time, headingDegrees);
                        break;
                    case CraftSlotKind.Ways when layout.Ways is { } ways:
                        DrawWays(inventory, view.Crafts, layout.Rows[slot.Row], ways, rect, time, headingDegrees);
                        break;
                    default:
                        var ready = slot.Kind == CraftSlotKind.ReadyHeader;
                        ui.DrawTextCenteredY(ready ? "CAN MAKE NOW" : "MISSING PARTS", rect.Left + Space.Md, rect.Center.Y + 2f,
                            ui.CountScale, ready ? ReadyGreen : TextDim);
                        break;
                }
            }
            if (layout.Rows.Count == 0)
                using (ui.UseFont(UiFont.Body))
                    ui.DrawTextMiddle(view.RecipeSearch.IsEmpty ? "Nothing to craft yet" : "No recipe matches", list.Center,
                        ui.CountScale, TextDim);
        }
        finally
        {
            gl.Disable(EnableCap.ScissorTest);
        }
        ui.Bevel.Scroll(list, SidePanelLayout.CraftTrack(ui.ScreenSize), layout.Height, list.Size.Y, offset,
            InventoryPanelRenderer.ListWell);
    }

    private void DrawRow(Inventory inventory, InventoryView view, CraftRow row, int index, UiRect slot, UiRect list,
        float time, float headingDegrees)
    {
        var crafts = view.Crafts;
        var pick = CraftPick.Of(inventory, row);
        var open = crafts.OpenId == row.ResultId;
        var made = crafts.Made is { } answer && answer.Id == row.ResultId ? answer : (CraftMade?)null;
        var dim = made == null && (pick.State == CraftPickState.Missing || pick.State == CraftPickState.Site && !row.Ready);
        var box = new UiRect(slot.Center, slot.Size - new Vector2(0f, 4f));
        var layout = CraftRowLayout.Of(box, pick, open);

        var hovered = ui.Pointer is { } pointer && box.Contains(pointer) && list.Contains(pointer);
        var highlighted = open || !view.RecipeSearch.IsEmpty && index == view.RecipeSearch.Highlight;
        ui.Panel.DrawRowFill(box, hovered, highlighted ? 1f : 0f);
        var style = RarityStyle.Of(Rarities.Of(row.ResultId, null));
        ui.Chrome.DrawRow(box.Center, box.Size, style, time, index, dim ? RarityStyleConfig.DimOpacity : 1f);
        if (made is { } fresh)
        {
            var left = MathUtils.Clamp01(1f - (time - fresh.Time) / UiConfig.CraftMadeSeconds);
            ui.DrawRect(box.Center, box.Size, UIRenderer.Faded(ReadyGreen, MadeGlow * left * left));
            ui.DrawBorder(box.Center, box.Size, Border.Standard, ReadyGreen);
        }

        ui.DrawIdIcon(layout.Icon.Center, CraftRowLayout.IconSize, row.ResultId, headingDegrees, time);
        using (ui.UseFont(UiFont.Body))
        {
            var name = ui.FitLine(row.Name, ui.CountScale, layout.TextWidth);
            ui.DrawTextCenteredY(name.Text, layout.TextLeft, layout.NameY, name.Scale, dim ? TextDim : style.Color);
            var (text, color) = made is { } m ? (MadeText(inventory, m), ReadyGreen) : Line(inventory, crafts, pick, open, dim);
            var line = ui.FitLine(text, ui.CountScale, layout.TextWidth);
            ui.DrawTextCenteredY(line.Text, layout.TextLeft, layout.LineY, line.Scale, color);
        }

        if (!layout.Wide)
            for (var i = 0; i < layout.Parts; i++)
                DrawPart(inventory, pick.Shown.Recipe.Ingredients[i], pick.Shown.Members[i], layout.Part(i), layout.PartWidth,
                    time, headingDegrees);
        DrawHelp(layout.Help, view.Steps.ItemId == row.ResultId);
        if (layout.Toggle is not { } toggle) return;
        ui.Bevel.InlineButton(toggle, layout.Wide ? AccentAmber : SlotBorderColor);
        if (layout.Wide)
        {
            var label = ui.FitLine($"{pick.Ways} WAYS", ui.CountScale, toggle.Size.X - 42f);
            ui.DrawTextMiddle(label.Text, toggle.Center - new Vector2(12f, 0f), label.Scale, AccentAmber);
        }
        DrawArrow(layout.Wide ? toggle.Center with { X = toggle.Right - 18f } : toggle.Center, open);
    }

    // The [?] that shows the steps to the row's item, a lit plate while they are on show
    private void DrawHelp(UiRect rect, bool on)
    {
        if (on) ui.Bevel.Draw(rect, Bevels.ChipOn);
        else ui.Bevel.InlineButton(rect, SlotBorderColor);
        ui.DrawTextMiddle("?", rect.Center, ui.CountScale, on ? PlateInk : AccentAmber);
    }

    private static string MadeText(Inventory inventory, CraftMade made)
    {
        var held = inventory.CountFor(made.Id);
        return held <= made.Count && made.Count == 1 ? "made 1, it is yours" : $"made {made.Count}, you hold {held}";
    }

    // The row's second line: what to do next in amber, else how many it makes and where
    private static (string Text, Rgba Color) Line(Inventory inventory, CraftList crafts, in CraftPick pick, bool open,
        bool dim)
    {
        if (pick.State == CraftPickState.Site) return ("build in the world", dim ? TextDim : AccentAmber);
        if (open)
            return (crafts.IsPicking ? "now pick the other part"
                : pick.State == CraftPickState.Ready ? "pick another way" : "pick how to make it", Rgba.White);
        if (pick.State == CraftPickState.Ask) return ("pick how to make it", AccentAmber);
        var recipe = pick.Shown.Recipe;
        var makes = $"makes {recipe.ResultCount}";
        if (recipe.NeedsStation) makes += $" {CraftingStations.Where(recipe)}";
        // With every part on hand it is the station, or the room for it, that is missing
        if (pick.State != CraftPickState.Missing || !CraftOptions.HasMaterials(inventory, recipe)) return (makes, TextDim);
        return (InventoryCrafting.HasStation(inventory, recipe) ? "no room for it" : makes, AccentAmber);
    }

    // A part's icon with how many it takes, or in red how many of them there are
    private void DrawPart(Inventory inventory, CraftingRecipe.Ingredient ingredient, ushort member, UiRect rect, float width,
        float time, float headingDegrees)
    {
        var held = member == 0 ? 0 : InventoryCrafting.StockOf(inventory, ingredient, member);
        ui.DrawIdIcon(rect.Center, rect.Size.X, member != 0 ? member : Turning(ingredient.AcceptedIds, time), headingDegrees, time);
        var enough = held >= ingredient.Units;
        var text = enough ? ingredient.Units.ToString() : $"{held}/{ingredient.Units}";
        using var _ = ui.UseFont(enough ? UiFont.Display : UiFont.Body);
        var count = ui.FitLine(text, ui.CapHeightScale(CountCapHeight), width);
        ui.DrawTextCenteredY(count.Text, rect.Center.X + width * 0.5f - ui.TextWidth(count.Text, count.Scale),
            rect.Bottom - CountCapHeight * 0.5f + 3f, count.Scale, enough ? Rgba.White : DangerRed);
    }

    // Which of several kinds an icon that stands for all of them shows at this moment
    private static ushort Turning(ushort[] ids, float time) => ids[(int)(time / UiConfig.CraftKindSeconds) % ids.Length];

    private void DrawWays(Inventory inventory, CraftList crafts, CraftRow row, CraftWaysLayout ways, UiRect slot, float time,
        float headingDegrees)
    {
        ui.Bevel.Card(slot);
        var origin = new Vector2(slot.Left, slot.Top);
        var kept = inventory.CraftChoices.Of(row.ResultId);
        foreach (var way in ways.Ways)
        {
            if (way.Top > 0f)
                ui.DrawRect(new Vector2(slot.Center.X, slot.Top + way.Top), new Vector2(slot.Size.X - Space.Lg, Border.Thin),
                    RowRule);
            using (ui.UseFont(UiFont.Body))
            {
                ui.DrawTextCenteredY($"makes {way.Recipe.ResultCount}", origin.X + Space.Sm, origin.Y + way.FirstLineY,
                    ui.CountScale, Rgba.White);
                foreach (var note in way.Notes)
                    ui.DrawTextCenteredY(note.Text, origin.X + note.Left.X, origin.Y + note.Left.Y, ui.CountScale, TextDim);
            }
            foreach (var part in way.Parts)
            {
                var rect = part.Rect with { Center = part.Rect.Center + origin };
                DrawPart(inventory, way.Recipe.Ingredients[part.Ingredient], part.Id, rect, rect.Size.X + 6f, time, headingDegrees);
            }
            if (way.Parts.Count > 0)
                ui.DrawTextMiddle("+", origin + way.Parts[^1].Rect.Center + new Vector2(CraftWaysLayout.PartIcon * 0.5f + 14f, 0f),
                    ui.CountScale, TextDim);
            foreach (var button in way.Buttons)
                DrawWayButton(inventory, crafts, button, button.Rect with { Center = button.Rect.Center + origin },
                    kept?.Recipe == way.Recipe && kept.Members[button.Ingredient] == button.Id, time, headingDegrees);
        }
    }

    private void DrawWayButton(Inventory inventory, CraftList crafts, CraftWayButton button, UiRect rect, bool lastUsed,
        float time, float headingDegrees)
    {
        var ingredient = button.Recipe.Ingredients[button.Ingredient];
        var held = button.Others != null ? 0 : InventoryCrafting.StockOf(inventory, ingredient, button.Id);
        var usable = button.Others == null && CraftOptions.CanUse(inventory, button.Recipe, button.Ingredient, button.Id);
        var picked = usable && crafts.IsPicked(button.Recipe, button.Ingredient, button.Id);
        if (picked) ui.Bevel.Draw(rect, Bevels.ChipOn);
        else if (usable) ui.Bevel.InlineButton(rect, SlotBorderColor);
        else ui.Bevel.Inset(rect);

        const float icon = CraftWaysLayout.PartIcon;
        var iconCenter = new Vector2(rect.Left + Space.Xs + icon * 0.5f, rect.Center.Y);
        ui.DrawIdIcon(iconCenter, icon, button.Others is { } others ? Turning(others, time) : button.Id, headingDegrees, time);
        var left = iconCenter.X + icon * 0.5f + Space.Sm;
        var width = rect.Right - Space.Xs - left;
        using var _ = ui.UseFont(UiFont.Body);
        var name = ui.FitLine(button.Others is { } kinds ? $"{kinds.Length} other kinds" : Inventory.DisplayName(button.Id),
            ui.CountScale, width);
        ui.DrawTextCenteredY(name.Text, left, rect.Center.Y - 10f, name.Scale, picked ? PlateInk
            : !usable ? TextDim : ui.IsHovered(rect.Center, rect.Size) ? AccentAmber : Rgba.White);
        var stock = held == 0 ? "none held"
            : held < ingredient.Units ? $"{held} of {ingredient.Units} held"
            : lastUsed && !picked ? "last used"
            : ingredient.Units > 1 ? $"{ingredient.Units} of {held} held"
            : $"{held} held";
        var line = ui.FitLine(stock, ui.CountScale, width);
        ui.DrawTextCenteredY(line.Text, left, rect.Center.Y + 11f, line.Scale,
            picked ? PlateInk : !usable ? TextDim : lastUsed ? AccentAmber : Paint);
    }

    // A pixel arrow: rows of blocks that narrow toward its tip
    private void DrawArrow(Vector2 center, bool up)
    {
        const int rows = 4;
        const float step = 2f;
        for (var i = 0; i < rows; i++)
        {
            var y = (i - (rows - 1) * 0.5f) * step;
            ui.DrawRect(center + new Vector2(0f, up ? -y : y), new Vector2((rows - i) * 2f * step, step), AccentAmber);
        }
    }
}
