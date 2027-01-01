using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Crafting;

/// <summary>
/// The crafting page's list, GL-free: one row per item (<see cref="CraftRow"/>), the ones that can be made now first, the
/// row that is open and the picks made in it, and the answer of the last craft. <see cref="Refresh"/> gathers and lays it
/// out once a frame, and a click is read against that, so it lands on what was drawn.
/// <para>A click must never make something the player did not aim at. So the rows keep their places for a moment after a
/// craft, whatever it used up; when they do move, the list scrolls along with the topmost one; and right after anything
/// under the pointer moved, and while the list glides, no click counts (<see cref="Settled"/>).</para>
/// </summary>
public sealed class CraftList
{
    private readonly record struct Filter(string Query, bool HideMissing, bool Creative);

    private CraftGroup[]? _groups;
    private Filter _filter;
    private float _now;
    private float _holdUntil;
    private float _settledAt;
    private bool _reveal;
    private CraftingRecipe? _pickRecipe;
    private readonly Dictionary<int, ushort> _picks = new();

    private readonly record struct CraftGroup(ushort ResultId, string Name, CraftingRecipe[] Recipes);

    /// <summary>The list as it was last laid out.</summary>
    public CraftListLayout Layout { get; private set; } = CraftListLayout.Empty;

    /// <summary>How many items can be made now, and how many the player may see, whatever the search and HIDE MISSING
    /// leave out.</summary>
    public (int Ready, int Listed) Count { get; private set; }

    /// <summary>The item whose row is open, or 0.</summary>
    public ushort OpenId { get; private set; }

    /// <summary>The last craft's answer, while it still shows.</summary>
    public CraftMade? Made { get; private set; }

    /// <summary>The way the "how many?" popup was opened for.</summary>
    public CraftChoice? Asked { get; set; }

    /// <summary>Whether a click may act: nothing in the list moved just now.</summary>
    public bool Settled(SmoothScroll scroll) => _now >= _settledAt && MathF.Abs(scroll.Target - scroll.Shown) < 2f;

    /// <summary>
    /// Gathers the rows for <paramref name="inventory"/> and lays them out in <paramref name="list"/>. In survival an item
    /// is listed once anything one of its recipes uses is on hand; <paramref name="hideMissing"/> leaves out the recipes
    /// whose materials are not all there, <paramref name="query"/> the items that neither match it nor use a match.
    /// </summary>
    public void Refresh(Inventory inventory, bool creative, string query, bool hideMissing, SmoothScroll scroll,
        UiRect list, float now)
    {
        _now = now;
        if (Made is { } made && now - made.Time > UiConfig.CraftMadeSeconds) Made = null;
        var filter = new Filter(query.Trim(), hideMissing, creative);
        var sameFilter = filter == _filter;
        _filter = filter;
        var rows = Gather(inventory, filter);
        if (sameFilter && now < _holdUntil) rows = InPlace(rows);

        var open = rows.Find(r => r.ResultId == OpenId);
        if (open == null) Close();
        var layout = CraftListLayout.Build(rows, OpenId,
            open == null ? null : CraftWaysLayout.Build(inventory, open.Recipes, list.Size.X));
        if (!SameShape(layout, Layout))
        {
            _settledAt = now + UiConfig.CraftSettleSeconds;
            if (sameFilter) scroll.Shift(Moved(Layout, layout, scroll.Shown));
            scroll.EaseTo(layout.Clamp(scroll.Target, list));
        }
        Layout = layout;
        if (!_reveal) return;
        _reveal = false;
        scroll.EaseTo(layout.Reveal(rows.FindIndex(r => r.ResultId == OpenId), scroll.Target, list));
    }

    /// <summary>Opens <paramref name="row"/>, or closes it when it is the open one.</summary>
    public void Toggle(CraftRow row)
    {
        var opens = OpenId != row.ResultId;
        Close();
        if (!opens) return;
        OpenId = row.ResultId;
        _reveal = true;
    }

    /// <summary>Picks item <paramref name="id"/> for ingredient <paramref name="index"/> of <paramref name="recipe"/> in
    /// the open row. The whole way once nothing is left to pick (an ingredient only one item covers never is), else
    /// null.</summary>
    public CraftChoice? Pick(Inventory inventory, CraftingRecipe recipe, int index, ushort id)
    {
        if (_pickRecipe != recipe) _picks.Clear();
        _pickRecipe = recipe;
        _picks[index] = id;
        var members = new ushort[recipe.Ingredients.Length];
        for (var i = 0; i < members.Length; i++)
        {
            if (_picks.TryGetValue(i, out members[i])) continue;
            if (CraftOptions.EnoughOf(inventory, recipe.Ingredients[i]) is not [var only]) return null;
            members[i] = only;
        }
        return new CraftChoice(recipe, members);
    }

    /// <summary>Whether <paramref name="id"/> is picked for that ingredient, with another still to pick.</summary>
    public bool IsPicked(CraftingRecipe recipe, int index, ushort id) =>
        _pickRecipe == recipe && _picks.GetValueOrDefault(index) == id;

    /// <summary>Whether a pick was made in the open row and another is still to be made.</summary>
    public bool IsPicking => _picks.Count > 0;

    /// <summary>Notes a craft of <paramref name="count"/> <paramref name="id"/>: its row closes and answers, and the rows
    /// keep their places a while.</summary>
    public void NoteMade(ushort id, int count)
    {
        Close();
        Made = new CraftMade(id, count, _now);
        Hold();
    }

    /// <summary>Keeps every row where it is for a while longer: the player is clicking here.</summary>
    public void Hold() => _holdUntil = _now + UiConfig.CraftMadeSeconds;

    /// <summary>Closes the open row and forgets its picks and the last answer, as closing the panel does.</summary>
    public void Reset()
    {
        Close();
        Made = null;
        Asked = null;
        _holdUntil = 0f;
    }

    private void Close()
    {
        OpenId = 0;
        _pickRecipe = null;
        _picks.Clear();
    }

    private List<CraftRow> Gather(Inventory inventory, Filter filter)
    {
        _groups ??= [.. ContentRegistry.CraftingRecipes.GroupBy(r => r.ResultId)
            .Select(g => new CraftGroup(g.Key, Inventory.DisplayName(g.Key), [.. g]))
            .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)];
        var rows = new List<CraftRow>();
        var (ready, listed) = (0, 0);
        foreach (var group in _groups)
        {
            var recipes = filter.Creative ? group.Recipes
                : Array.FindAll(group.Recipes, r => CraftOptions.HoldsAny(inventory, r));
            if (recipes.Length == 0) continue;
            // A machine built in the world is ready once every part to bring to its site is on hand
            var makeable = Array.Exists(recipes, r =>
                r.BuiltAtSite ? CraftOptions.HasMaterials(inventory, r) : CraftOptions.Of(inventory, r).Any());
            listed++;
            if (makeable) ready++;
            if (filter.HideMissing) recipes = Array.FindAll(recipes, r => CraftOptions.HasMaterials(inventory, r));
            if (recipes.Length == 0 || !InventorySearch.Matches(group.Name, recipes, filter.Query)) continue;
            rows.Add(new CraftRow(group.ResultId, group.Name, recipes, makeable));
        }
        Count = (ready, listed);
        return [.. rows.OrderBy(r => !r.Ready).ThenBy(r => InventorySearch.Rank(r.Name, filter.Query))];
    }

    // The rows of the last layout, in their places and under their headings, with what they show brought up to date
    private List<CraftRow> InPlace(List<CraftRow> fresh)
    {
        var byId = fresh.ToDictionary(r => r.ResultId);
        return [.. Layout.Rows.Select(old =>
            byId.TryGetValue(old.ResultId, out var row) ? row with { Ready = old.Ready } : old)];
    }

    private static bool SameShape(CraftListLayout a, CraftListLayout b) =>
        a.Slots.SequenceEqual(b.Slots) && a.Rows.Select(r => r.ResultId).SequenceEqual(b.Rows.Select(r => r.ResultId));

    // How far the topmost row on show moved, for the scroll to follow; a list at its top stays there
    private static float Moved(CraftListLayout from, CraftListLayout to, float offset)
    {
        if (offset < 1f) return 0f;
        foreach (var slot in from.Slots)
        {
            if (slot.Kind != CraftSlotKind.Row || slot.Top < offset) continue;
            var row = from.Rows[slot.Row];
            foreach (var now in to.Slots)
                if (now.Kind == CraftSlotKind.Row && to.Rows[now.Row].ResultId == row.ResultId
                    && to.Rows[now.Row].Ready == row.Ready)
                    return now.Top - slot.Top;
        }
        return 0f;
    }
}
