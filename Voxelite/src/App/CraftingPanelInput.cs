using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Data;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Rendering;
using VoxelEngine.UI;
using VoxelEngine.UI.AmountMenu;
using VoxelEngine.UI.Crafting;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.App;

/// <summary>
/// The input of the [E] panel's side panel (<see cref="SidePanelLayout"/>): its page buttons, and on the crafting page
/// the recipe search field (typing, Up/Down through its hits, Enter), the wheel and the clicks on the crafting list
/// (<see cref="CraftList"/>). A click on a row makes its item, or opens it when there is a choice; shift makes as many as
/// the stock allows and ctrl asks how many; a big machine gives its ghost instead. Its [?] only shows the steps to it. A
/// craft is applied at once and sent through the client session. Built by <see cref="InventoryPanelInput"/>; main thread
/// only.
/// </summary>
internal sealed class CraftingPanelInput(RenderManager renderManager, InventoryView view, ClientSession session,
    TextFieldKeys textKeys, InventoryPanelInput panel)
{
    private const float WheelStep = 3f * CraftRowLayout.Height;

    private static readonly Dictionary<int, Rgba> NoColors = new();

    private Vector2 Canvas(Vector2 window) => renderManager.Ui.ToCanvas(window);

    private Vector2 Screen => renderManager.Ui.ScreenSize;

    private UiRect List => SidePanelLayout.CraftList(Screen);

    // What a point of the crafting list is on: a row and how it stands, its [?], its toggle, one of its parts (an index, else -1),
    // or a button of the open row's ways
    private readonly record struct Target(CraftRow Row, CraftPick Pick, bool OnHelp, bool OnToggle, int Part, CraftWayButton? Way,
        UiRect Rect);

    private Target? TargetAt(Vector2 window, Inventory inventory)
    {
        if (view.Page != SidePage.Crafting) return null;
        var layout = view.Crafts.Layout;
        var offset = layout.Clamp(view.CraftScroll.Shown, List);
        var point = Canvas(window);
        if (layout.SlotAt(point, offset, List) is not { Row: >= 0 } slot) return null;
        var row = layout.Rows[slot.Row];
        var pick = CraftPick.Of(inventory, row);
        var rect = CraftListLayout.RectOf(slot, offset, List);
        if (slot.Kind == CraftSlotKind.Ways)
            return new Target(row, pick, false, false, -1, layout.Ways?.ButtonAt(point - new Vector2(rect.Left, rect.Top)), rect);
        var geometry = CraftRowLayout.Of(rect, pick, view.Crafts.OpenId == row.ResultId);
        return new Target(row, pick, geometry.Help.Contains(point), geometry.Toggle?.Contains(point) == true, geometry.PartAt(point),
            null, rect);
    }

    /// <summary>The tooltip for what is under a window-pixel point of the crafting list: a part's item, a way's, the
    /// row's own, or what its arrow is for. It stands beside the panel, level with the row.</summary>
    internal HoverTooltip? TooltipAt(Vector2 window, Inventory inventory) =>
        TargetAt(window, inventory) is { } target && TooltipFor(target, window, inventory) is { } tip
            ? tip with { Beside = new TooltipBeside(target.Rect, SidePanelLayout.Panel(Screen), InventoryPanelLayout.Panel(Screen)) }
            : null;

    private HoverTooltip? TooltipFor(in Target target, Vector2 window, Inventory inventory)
    {
        if (target.OnHelp)
            return new HoverTooltip(window, ["The steps to it"], NoColors, Rarity.Common);
        if (target.OnToggle)
            return new HoverTooltip(window, [view.Crafts.OpenId == target.Row.ResultId ? "Close" : "Choose another way"],
                NoColors, Rarity.Common);
        ushort id;
        if (target.Part >= 0) id = target.Pick.Shown.Members[target.Part];
        else if (target.Way != null) id = target.Way.Others == null ? target.Way.Id : (ushort)0;
        else if (view.Crafts.Layout.SlotAt(Canvas(window), view.Crafts.Layout.Clamp(view.CraftScroll.Shown, List), List)
                 is { Kind: CraftSlotKind.Row }) id = target.Row.ResultId;
        else return null;
        if (id != 0) return ItemTooltip.Hover(window, id, null, inventory.Equipment);
        var ingredient = target.Way is { } way
            ? way.Recipe.Ingredients[way.Ingredient]
            : target.Pick.Shown.Recipe.Ingredients[target.Part];
        return new HoverTooltip(window, [$"Any of: {CraftWaysLayout.NameOf(ingredient)}"], NoColors, Rarity.Common);
    }

    /// <summary>Whether a window-pixel point is on a row's [?].</summary>
    internal bool OverHelp(Vector2 window, Inventory inventory) => TargetAt(window, inventory) is { OnHelp: true };

    /// <summary>Clicks row <paramref name="index"/> (0-based) of the list, scrolled into view; a scenario's pick.</summary>
    internal void PickRecipe(int index, Inventory inventory)
    {
        var rows = view.Crafts.Layout.Rows;
        if (index < 0 || index >= rows.Count)
            throw new InvalidOperationException($"Crafting row {index + 1} is not listed ({rows.Count} rows).");
        Reveal(index);
        ClickRow(rows[index], CraftPick.Of(inventory, rows[index]), inventory, Screen * 0.5f);
    }

    /// <summary>Whether a left-click at <paramref name="window"/> would land on one of the side panel's buttons (a page
    /// tab, HIDE MISSING, a row's toggle or a way's button): what the button click sounds answer to. A row is not one: what
    /// it makes has a sound of its own.</summary>
    internal bool OverButton(Vector2 window, Inventory inventory) =>
        SidePanelLayout.PageAt(Canvas(window), Screen) != null
        || view.Page == SidePage.Crafting
        && (SidePanelLayout.MissingToggle(Screen).Contains(Canvas(window))
            || TargetAt(window, inventory) is { } target && (target.OnHelp || target.OnToggle || target.Way is { Others: null }));

    /// <summary>
    /// A left click on the side panel: a page button switches the page, the recipe field takes the keyboard, HIDE MISSING
    /// toggles the recipes the player lacks materials for, and the crafting list acts. False when the click is not the side
    /// panel's.
    /// </summary>
    internal bool HandleClick(Vector2 window, Inventory inventory)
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
        if (!List.Contains(p)) return false;
        // A click that lands just as the rows move was aimed at something else
        if (!view.Crafts.Settled(view.CraftScroll) || TargetAt(window, inventory) is not { } target) return true;
        if (target.Way is { } way) ClickWay(way, inventory, p);
        else if (target.OnHelp) view.Steps.Toggle(target.Row.ResultId);
        else if (target.OnToggle) view.Crafts.Toggle(target.Row);
        else if (view.Crafts.Layout.SlotAt(p, view.Crafts.Layout.Clamp(view.CraftScroll.Shown, List), List)
                 is { Kind: CraftSlotKind.Row })
            ClickRow(target.Row, target.Pick, inventory, p);
        return true;
    }

    // Saved with the settings, like the map's shape; both lists restart at their top, since their rows changed
    private void ToggleMissing()
    {
        GameSettings.HideMissingRecipes = !GameSettings.HideMissingRecipes;
        GameSettings.Save();
        view.RecipeScroll.JumpTo(0f);
        view.RecipeSearch.ScrollOffset = 0f;
        view.RecipeSearch.Highlight = -1;
    }

    // The one place that says what a click on a crafting row does: an open row closes, one with a choice to make opens,
    // a big machine gives its ghost to set down in the world, and the others make the way they show. A row that misses something opens too when it has other ways to show.
    private void ClickRow(CraftRow row, in CraftPick pick, Inventory inventory, Vector2 anchor)
    {
        var open = view.Crafts.OpenId == row.ResultId;
        if (pick.State == CraftPickState.Site) panel.BuildInWorld(pick.Shown.Recipe);
        else if (!open && pick.State == CraftPickState.Ready) MakeShare(inventory, pick.Shown, anchor);
        else if (open || pick.Openable) view.Crafts.Toggle(row);
        else view.Crafts.Hold();
    }

    // A way's button picks its item, and makes the way once nothing else in it is left to pick
    private void ClickWay(CraftWayButton way, Inventory inventory, Vector2 anchor)
    {
        if (way.Others != null || !CraftOptions.CanUse(inventory, way.Recipe, way.Ingredient, way.Id)) return;
        if (view.Crafts.Pick(inventory, way.Recipe, way.Ingredient, way.Id) is { } choice)
            MakeShare(inventory, choice, anchor);
    }

    // One craft, or with shift all the stock allows; with ctrl the amount popup asks
    private void MakeShare(Inventory inventory, CraftChoice choice, Vector2 anchor)
    {
        var most = CraftOptions.Most(inventory, choice);
        if (panel.StackShare != StackShare.Ask)
        {
            Make(inventory, choice, panel.StackShare == StackShare.All ? most : 1);
            return;
        }
        view.Crafts.Asked = choice;
        panel.Amount.Open(AmountPurpose.Make, choice.Recipe.ResultId, -1, most, anchor, choice.Recipe.ResultCount);
    }

    /// <summary>Makes <paramref name="choice"/> <paramref name="count"/> times: here at once, and on the server through the
    /// same rule.</summary>
    internal void Make(Inventory inventory, CraftChoice choice, int count)
    {
        // The station's tool may break first, which ends the batch there
        var made = Math.Min(count, inventory.NearTools.UsesLeft(choice.Recipe));
        if (!inventory.Craft(choice.Recipe, count, choice.Members)) return;
        session.SendInventoryIntent(InventoryIntent.Craft(choice.Recipe.Name, count, choice.Members));
        view.Crafts.NoteMade(choice.Recipe.ResultId, made * choice.Recipe.ResultCount);
    }

    /// <summary>A right click on the crafting list opens or closes the row under it, making nothing. False when the click is
    /// not the list's.</summary>
    internal bool HandleRightClick(Vector2 window, Inventory inventory)
    {
        if (TargetAt(window, inventory) is not { } target) return false;
        if (target.Way == null && target.Pick.Openable) view.Crafts.Toggle(target.Row);
        return true;
    }

    /// <summary>The wheel over the crafting list scrolls it.</summary>
    internal void HandleScroll(Vector2 window, float wheelY)
    {
        if (view.Page != SidePage.Crafting || !List.Contains(Canvas(window))) return;
        view.CraftScroll.EaseTo(view.Crafts.Layout.Clamp(view.CraftScroll.Target - wheelY * WheelStep, List));
    }

    /// <summary>Types one printable character into the recipe field.</summary>
    internal void Type(char c)
    {
        if (!view.RecipeSearch.Text.TryAppend(c)) return;
        view.RecipeSearch.Highlight = -1;
        view.RecipeSearch.ScrollOffset = 0f;
    }

    /// <summary>The recipe field's editing keys, Up/Down through its hits and Enter, which clicks the highlighted row. With
    /// none highlighted Enter only highlights the first, so a search never makes something by itself.</summary>
    internal void HandleKey(Key key, Inventory inventory)
    {
        var search = view.RecipeSearch;
        if (textKeys.TryHandle(search.Text, key, upDownJump: false, out var changed))
        {
            if (!changed) return;
            search.Highlight = -1;
            search.ScrollOffset = 0f;
            return;
        }
        var rows = view.Crafts.Layout.Rows;
        if (search.IsEmpty || rows.Count == 0) return;
        switch (key)
        {
            case Key.Enter or Key.KeypadEnter when search.Highlight >= 0 && search.Highlight < rows.Count:
                if (!view.Crafts.Settled(view.CraftScroll)) return;
                var row = rows[search.Highlight];
                ClickRow(row, CraftPick.Of(inventory, row), inventory, List.Center);
                return;
            case Key.Enter or Key.KeypadEnter:
                search.Highlight = 0;
                break;
            case Key.Up or Key.Down:
                var delta = key == Key.Down ? 1 : -1;
                search.Highlight = search.Highlight < 0
                    ? (delta > 0 ? 0 : rows.Count - 1)
                    : Math.Clamp(search.Highlight + delta, 0, rows.Count - 1);
                break;
            default:
                return;
        }
        Reveal(search.Highlight);
    }

    private void Reveal(int row) =>
        view.CraftScroll.EaseTo(view.Crafts.Layout.Reveal(row, view.CraftScroll.Target, List));
}
