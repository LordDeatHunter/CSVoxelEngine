using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Data;
using VoxelEngine.Items;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The [E] panel's side panel beside the inventory list (<see cref="SidePanelLayout"/>): the CRAFTING and EQUIPMENT
/// page buttons, then either the recipe search, the recipe list and the open recipe's craft card
/// (<see cref="CraftCardRenderer"/>), or the equipment card (<see cref="EquipmentCardRenderer"/>) with the picked
/// item's preview under it. Its rows draw through <see cref="InventoryPanelRenderer.DrawEntryRow"/>, so both lists look
/// alike. Built by <see cref="UIRenderer"/>; render thread only.
/// </summary>
internal sealed class SidePanelRenderer(GL gl, UIRenderer ui)
{
    private const float PreviewSize = 150f;

    /// <summary>The side panel for <paramref name="view"/>'s page.</summary>
    internal void Draw(Inventory inventory, InventoryView view, float time, float headingDegrees, bool creative)
    {
        var screen = ui.ScreenSize;
        ui.DrawPanelFrame(SidePanelLayout.Panel(screen));
        DrawPageButton(SidePage.Crafting,
            $"CRAFTING ({PanelTabLabels.Subtitle(inventory, InventoryCategory.Crafting, creative)})", view);
        DrawPageButton(SidePage.Equipment, "EQUIPMENT", view);

        if (view.Page == SidePage.Equipment)
        {
            ui.EquipmentCard.Draw(inventory, view.SelectedToolInstance, view.HoverCanvas, time, headingDegrees);
            DrawPreview(inventory, view, time);
            return;
        }

        var search = SidePanelLayout.SearchBox(screen);
        ui.DrawInputField(search.Center, search.Size, view.RecipeSearch.Text, view.Focus == InventoryFocus.RecipeSearch,
            "Search recipes", time);
        ui.Bevel.Button(SidePanelLayout.MissingToggle(screen), "HIDE MISSING", true,
            GameSettings.HideMissingRecipes ? AccentAmber : SlotBorderColor);
        DrawRecipeList(inventory, view, view.Recipes(inventory, creative), time, headingDegrees, creative);
        ui.CraftCard.DrawCraftDetail(inventory, view, time, headingDegrees);
    }

    private void DrawPageButton(SidePage page, string label, InventoryView view) =>
        ui.Bevel.Button(SidePanelLayout.PageButton(page, ui.ScreenSize), label, true,
            view.Page == page ? AccentAmber : SlotBorderColor);

    // The recipe list (or the recipe search's hits): ready recipes marked green, the ones missing something gray, the
    // open one picked
    private void DrawRecipeList(Inventory inventory, InventoryView view, IReadOnlyList<CraftingRecipe> recipes, float time,
        float headingDegrees, bool creative)
    {
        var screen = ui.ScreenSize;
        IReadOnlyList<SearchHit>? hits = view.RecipeSearch.IsEmpty ? null : view.RecipeHits(inventory, creative);
        var count = hits?.Count ?? recipes.Count;
        var offset = SidePanelLayout.ClampedRecipeOffset(
            hits != null ? view.RecipeSearch.ScrollOffset : view.RecipeScrollOffset, count, screen);
        var list = SidePanelLayout.RecipeList(screen);
        ui.Bevel.Inset(list);
        var (first, end) = ScrollList.VisibleRange(offset, SidePanelLayout.RowHeight, count, list.Size.Y);

        ui.EnsureDepthCleared();
        var (sx, sy, sw, sh) = UiCanvas.ScissorRect(new Vector2(list.Left, list.Top) + ui.OverlayOffset, list.Size,
            ui.Scale, ui.WindowSize, ui.FramebufferSize);
        gl.Enable(EnableCap.ScissorTest);
        gl.Scissor(sx, sy, (uint)sw, (uint)sh);
        try
        {
            for (var i = first; i < end; i++)
            {
                var recipe = hits != null ? hits[i].Recipe! : recipes[i];
                var ready = recipe.BuiltAtSite ? inventory.HasMaterials(recipe) : inventory.CanCraft(recipe);
                var row = SidePanelLayout.RecipeRow(i, offset, screen);
                var inner = new UiRect(row.Center, row.Size - new Vector2(0f, 4f));
                ui.Panel.DrawEntryRow(inner, list, i, recipe.ResultId, Inventory.DisplayName(recipe.ResultId),
                    recipe.BuiltAtSite ? "build in the world" : $"x{recipe.ResultCount}", view.Craft.Recipe?.Name == recipe.Name || i == view.RecipeSearch.Highlight,
                    !ready, headingDegrees, time, InventoryPanelRenderer.RowRarity(inventory, recipe.ResultId, 0),
                    ready ? ReadyGreen : null);
            }
            if (count == 0)
                using (ui.UseFont(UiFont.Body))
                    ui.DrawTextMiddle(hits != null ? "No recipe matches" : "Nothing to craft yet", list.Center,
                        ui.CountScale, TextDim);
        }
        finally
        {
            gl.Disable(EnableCap.ScissorTest);
        }
        ui.Bevel.Scroll(list, SidePanelLayout.RecipeTrack(screen), count * SidePanelLayout.RowHeight, list.Size.Y, offset,
            InventoryPanelRenderer.ListWell);
    }

    // The picked item, spinning, with its name and stock, under the equipment card
    private void DrawPreview(Inventory inventory, InventoryView view, float time)
    {
        ushort id;
        string stock;
        var hint = "Click a hotbar slot to put it in hand";
        var pickedTool = inventory.ToolItemId(view.SelectedToolInstance);
        if (pickedTool != 0)
        {
            id = pickedTool;
            stock = "one of a kind";
            if (inventory.GetToolStack(view.SelectedToolInstance)?.Item is GearItem)
                hint = "Click a lit slot above to wear it";
        }
        else if (view.SelectedId != 0 && inventory.CountFor(view.SelectedId) > 0)
        {
            id = view.SelectedId;
            stock = $"x{inventory.CountFor(id)} in stock";
        }
        else
        {
            return;
        }

        var screen = ui.ScreenSize;
        var region = SidePanelLayout.EquipmentRegion(screen);
        var top = EquipmentCardLayout.Card(screen).Bottom + SidePanelLayout.PreviewGap;
        var card = UiRect.FromTopLeft(new Vector2(region.Left, top), new Vector2(region.Size.X, region.Bottom - top));
        if (card.Size.Y < PreviewSize) return;
        ui.Bevel.Card(card);

        var spin = time * 0.9f;
        var iconCenter = new Vector2(card.Center.X, card.Top + Space.Lg + PreviewSize * 0.4f);
        if (ItemRegistry.IsItem(id))
            ui.DrawItemIcon(iconCenter, PreviewSize * 0.6f, id, spin);
        else
            ui.DrawBlockIconSpinning(iconCenter, PreviewSize * 0.6f, id, spin);

        var textTop = card.Top + Space.Lg * 2f + PreviewSize * 0.7f;
        using var _ = ui.UseFont(UiFont.Body);
        var name = ui.FitLine(Inventory.DisplayName(id), ui.CountScale, card.Size.X - 2f * Space.Md);
        ui.DrawTextCentered(name.Text, card.Center.X, textTop, name.Scale, Rgba.White);
        ui.DrawTextCentered(stock, card.Center.X, textTop + 28f, ui.CountScale, TextDim);
        ui.DrawTextCentered(hint, card.Center.X, textTop + 52f, ui.CountScale, TextDim);
    }
}
