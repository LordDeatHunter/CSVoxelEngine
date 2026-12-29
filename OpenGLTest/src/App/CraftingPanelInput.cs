using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Rendering;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.App;

/// <summary>
/// The input of the [E] panel's side panel (<see cref="SidePanelLayout"/>): its page buttons, and on the crafting page
/// the recipe search field (typing, Up/Down through its hits, Enter opens one), the recipe list (a click opens a
/// recipe at the top of its card), the craft card's controls and the wheel over the list or the card. A craft is
/// applied at once and sent through the client session. A big machine has no card: picking it hands it to
/// <paramref name="buildInWorld"/>. Built by <see cref="InventoryPanelInput"/>; main thread only.
/// </summary>
internal sealed class CraftingPanelInput(RenderManager renderManager, InventoryView view, ClientSession session,
    TextFieldKeys textKeys, Action<CraftingRecipe> buildInWorld)
{
    private Vector2 Canvas(Vector2 window) => renderManager.Ui.ToCanvas(window);

    private Vector2 Screen => renderManager.Ui.ScreenSize;

    /// <summary>The recipes the list shows this frame: the recipe search's hits while it has a query, else every
    /// recipe the player may see; the scroll offset they are clamped with.</summary>
    private (IReadOnlyList<CraftingRecipe> Recipes, float Offset) CurrentList(Inventory inventory, bool creative)
    {
        IReadOnlyList<CraftingRecipe> recipes;
        float offset;
        if (view.RecipeSearch.IsEmpty)
        {
            recipes = view.Recipes(inventory, creative);
            offset = view.RecipeScrollOffset;
        }
        else
        {
            var hits = view.RecipeHits(inventory, creative);
            var list = new List<CraftingRecipe>(hits.Count);
            foreach (var hit in hits)
                if (hit.Recipe != null)
                    list.Add(hit.Recipe);
            recipes = list;
            offset = view.RecipeSearch.ScrollOffset;
        }
        return (recipes, SidePanelLayout.ClampedRecipeOffset(offset, recipes.Count, Screen));
    }

    /// <summary>The recipe whose row is under a window-pixel point on the crafting page, if any.</summary>
    internal CraftingRecipe? RecipeAt(Vector2 window, Inventory inventory, bool creative)
    {
        if (view.Page != SidePage.Crafting) return null;
        var (recipes, offset) = CurrentList(inventory, creative);
        return SidePanelLayout.RecipeRowAt(Canvas(window), Screen, offset, recipes.Count) is { } row ? recipes[row] : null;
    }


    /// <summary>Opens a recipe on the crafting page, at the top of its card; one built in the world closes the panel and
    /// gives its ghost to set down instead.</summary>
    internal void OpenRecipe(CraftingRecipe recipe)
    {
        if (recipe.BuiltAtSite)
        {
            buildInWorld(recipe);
            return;
        }
        view.Page = SidePage.Crafting;
        view.Craft.Select(recipe);
        view.CraftScrollOffset = 0f;
        view.Focus = InventoryFocus.None;
    }

    /// <summary>Opens the recipe of list row <paramref name="row"/> (0-based), as a click on it does; a scenario's
    /// pick.</summary>
    internal void PickRecipe(int row, Inventory inventory, bool creative)
    {
        var (recipes, _) = CurrentList(inventory, creative);
        if (row < 0 || row >= recipes.Count)
            throw new InvalidOperationException($"Recipe row {row + 1} is not listed ({recipes.Count} rows).");
        OpenRecipe(recipes[row]);
        // A scenario's frames run no gameplay input, which feeds the open card
        view.Craft.AutoFeed(inventory);
    }

    /// <summary>Whether a left-click at <paramref name="window"/> would land on one of the side panel's buttons (a page
    /// tab, HIDE MISSING, or a stepper, a member chip or CRAFT on the craft card): what the button click sounds answer
    /// to.</summary>
    internal bool OverButton(Vector2 window) =>
        SidePanelLayout.PageAt(Canvas(window), Screen) != null
        || view.Page == SidePage.Crafting
        && (SidePanelLayout.MissingToggle(Screen).Contains(Canvas(window))
            || renderManager.Ui.CraftCard.CraftHitAt(window, view).Kind != CraftHitKind.None);

    /// <summary>
    /// A left click on the side panel: a page button switches the page, the recipe field takes the keyboard, HIDE MISSING
    /// toggles the recipes the player lacks materials for, a recipe row opens its recipe, and the craft card's controls
    /// act. False when the click is not the side panel's.
    /// </summary>
    internal bool HandleClick(Vector2 window, Inventory inventory, bool creative)
    {
        var p = Canvas(window);
        if (SidePanelLayout.PageAt(p, Screen) is { } page)
        {
            view.ShowPage(page);
            return true;
        }
        if (view.Page != SidePage.Crafting) return false;
        if (SidePanelLayout.SearchBox(Screen).Contains(p))
        {
            view.Focus = InventoryFocus.RecipeSearch;
            return true;
        }
        if (SidePanelLayout.MissingToggle(Screen).Contains(p))
        {
            ToggleMissing();
            return true;
        }
        if (RecipeAt(window, inventory, creative) is { } recipe)
        {
            OpenRecipe(recipe);
            return true;
        }
        return ClickCraftCard(window, inventory);
    }

    // Saved with the settings, like the map's shape; both lists restart at their top, since their rows changed
    private void ToggleMissing()
    {
        GameSettings.HideMissingRecipes = !GameSettings.HideMissingRecipes;
        GameSettings.Save();
        view.RecipeScrollOffset = 0f;
        view.RecipeSearch.ScrollOffset = 0f;
        view.RecipeSearch.Highlight = -1;
    }

    // The craft card's steppers, member chips and CRAFT button
    private bool ClickCraftCard(Vector2 window, Inventory inventory)
    {
        var hit = renderManager.Ui.CraftCard.CraftHitAt(window, view);
        var craft = view.Craft;
        switch (hit.Kind)
        {
            case CraftHitKind.BatchMinus:
                if (craft.CanDecreaseBatch) craft.SetBatch(craft.Batch - 1);
                return true;
            case CraftHitKind.BatchPlus:
                if (craft.CanIncreaseBatch(inventory)) craft.SetBatch(craft.Batch + 1);
                return true;
            case CraftHitKind.BatchMax:
                if (craft.CanSetBatchToMax(inventory)) craft.SetBatch(craft.MaxBatchAffordable(inventory));
                return true;
            case CraftHitKind.IngMinus:
                craft.FeedLess(hit.IngredientIndex);
                return true;
            case CraftHitKind.IngPlus:
                if (textKeys.ShiftHeld) craft.FeedAll(hit.IngredientIndex, inventory);
                else craft.FeedMore(hit.IngredientIndex, inventory);
                return true;
            case CraftHitKind.MemberChip:
                craft.SetMember(hit.IngredientIndex, hit.MemberId, inventory);
                if (textKeys.ShiftHeld) craft.FeedAll(hit.IngredientIndex, inventory);
                else craft.FeedMore(hit.IngredientIndex, inventory);
                return true;
            case CraftHitKind.CraftButton:
            {
                // The fed members are read before the craft, which spends the reservation
                var recipe = craft.Recipe;
                var batch = craft.Batch;
                var members = new ushort[recipe?.Ingredients.Length ?? 0];
                for (var i = 0; i < members.Length; i++)
                    members[i] = craft.FedAt(i).MemberId;
                if (craft.Craft(inventory) && recipe != null)
                    session.SendInventoryIntent(InventoryIntent.Craft(recipe.Name, batch, members));
                return true;
            }
            default:
                return false;
        }
    }

    /// <summary>A right click on the side panel: on a craft card ingredient it feeds one less (shift: none); on a
    /// recipe row it opens it, as a left click does. False when the click is not the side panel's.</summary>
    internal bool HandleRightClick(Vector2 window, Inventory inventory, bool creative)
    {
        if (view.Page != SidePage.Crafting) return false;
        if (renderManager.Ui.CraftCard.CraftHitAt(window, view) is
            { Kind: CraftHitKind.IngPlus or CraftHitKind.IngMinus or CraftHitKind.MemberChip } fedHit)
        {
            if (textKeys.ShiftHeld) view.Craft.FeedNone(fedHit.IngredientIndex);
            else view.Craft.FeedLess(fedHit.IngredientIndex);
            return true;
        }
        if (RecipeAt(window, inventory, creative) is not { } recipe) return false;
        OpenRecipe(recipe);
        return true;
    }

    /// <summary>The wheel over the recipe list scrolls it, over the craft card the card; false elsewhere.</summary>
    internal bool HandleScroll(Vector2 window, float wheelY, Inventory inventory, bool creative)
    {
        if (view.Page != SidePage.Crafting) return false;
        var p = Canvas(window);
        if (SidePanelLayout.RecipeList(Screen).Contains(p))
        {
            var (recipes, _) = CurrentList(inventory, creative);
            var scroll = view.RecipeSearch.IsEmpty ? view.RecipeScroll : view.RecipeSearch.Scroll;
            scroll.EaseTo(SidePanelLayout.ClampedRecipeOffset(
                scroll.Target - wheelY * InventoryPanelLayout.WheelStepRows * SidePanelLayout.RowHeight, recipes.Count,
                Screen));
            return true;
        }
        if (!renderManager.Ui.CraftCard.IsOverCraftCard(window)) return false;
        view.CraftScrollOffset = renderManager.Ui.CraftCard.ClampCraftScroll(
            view.CraftScrollOffset - wheelY * CraftCardLayout.WheelStep);
        return true;
    }

    /// <summary>Types one printable character into the recipe field.</summary>
    internal void Type(char c)
    {
        if (!view.RecipeSearch.Text.TryAppend(c)) return;
        view.RecipeSearch.Highlight = -1;
        view.RecipeSearch.ScrollOffset = 0f;
    }

    /// <summary>The recipe field's editing keys, Up/Down through its hits and Enter, which opens the highlighted one
    /// (or the first).</summary>
    internal void HandleKey(Key key, Inventory inventory, bool creative)
    {
        if (textKeys.TryHandle(view.RecipeSearch.Text, key, upDownJump: false, out var changed))
        {
            if (!changed) return;
            view.RecipeSearch.Highlight = -1;
            view.RecipeSearch.ScrollOffset = 0f;
            return;
        }
        var (recipes, _) = CurrentList(inventory, creative);
        if (view.RecipeSearch.IsEmpty || recipes.Count == 0) return;
        var search = view.RecipeSearch;
        switch (key)
        {
            case Key.Enter or Key.KeypadEnter:
                OpenRecipe(recipes[search.Highlight >= 0 && search.Highlight < recipes.Count ? search.Highlight : 0]);
                return;
            case Key.Up or Key.Down:
                var delta = key == Key.Down ? 1 : -1;
                search.Highlight = search.Highlight < 0
                    ? (delta > 0 ? 0 : recipes.Count - 1)
                    : Math.Clamp(search.Highlight + delta, 0, recipes.Count - 1);
                KeepHighlightVisible(recipes.Count);
                return;
        }
    }

    private void KeepHighlightVisible(int count)
    {
        var search = view.RecipeSearch;
        var offset = ScrollList.OffsetToReveal(search.Highlight, search.Scroll.Target, SidePanelLayout.RowHeight,
            SidePanelLayout.RecipeList(Screen).Size.Y);
        search.Scroll.EaseTo(SidePanelLayout.ClampedRecipeOffset(offset, count, Screen));
    }
}
