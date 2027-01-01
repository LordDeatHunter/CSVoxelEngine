using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Chests;

/// <summary>
/// The magnifying glass's chest filter, GL-free: the local player's search term, the nearby chests that hold something of
/// that name, and how gold those (<see cref="GoldOf"/>) and how dim the others (<see cref="LitShareOf"/>) are drawn while the glass is in either hand. The term stays
/// when the glass goes away. An authoritative world searches its own chests; a client holds no chest contents, so its
/// server searches for it (<c>ChestFilterSessions</c>) and sends the matches. Main thread only.
/// </summary>
public sealed class ChestFilter
{
    private HashSet<(int X, int Y, int Z)>? _matches;
    private float _untilSearch;
    private float _shown;

    /// <summary>The name searched for; empty filters nothing.</summary>
    public string Term { get; private set; } = "";

    /// <summary>Whether <paramref name="item"/> is a magnifying glass.</summary>
    public static bool IsGlass(Item? item) => item?.UseAction == ItemUseAction.FilterChests;

    /// <summary>Whether a glass is in either hand.</summary>
    public static bool IsHeld(Inventory inventory) =>
        IsGlass(inventory.HeldItem) || inventory.OffhandId != 0 && IsGlass(ItemRegistry.TryGet(inventory.OffhandId));

    /// <summary>A typed term as it is searched for: trimmed and cut to <see cref="ChestConfig.FilterMaxLength"/>.</summary>
    public static string Clean(string term)
    {
        term = term.Trim();
        return term.Length > ChestConfig.FilterMaxLength ? term[..ChestConfig.FilterMaxLength].TrimEnd() : term;
    }

    /// <summary>The used chests around <paramref name="eye"/> holding something named like <paramref name="term"/>, a little
    /// past the distance the others dim within, so walking up to a match never shows it dim first.</summary>
    public static HashSet<(int X, int Y, int Z)> Find(ChestManager chests, ChunkManager chunks, Vector3 eye, string term)
    {
        var found = new HashSet<(int X, int Y, int Z)>();
        foreach (var (cell, chest) in chests.Used)
        {
            if (found.Count >= ChestConfig.MaxChests) break;
            if (!IsWithin(cell, eye, ChestConfig.FilterBlocks + ChestConfig.FilterMarginBlocks)) continue;
            if (Holds(chest, term) && ChestManager.TryProfileAt(chunks, cell.X, cell.Y, cell.Z, out _)) found.Add(cell);
        }
        return found;
    }

    private static bool Holds(ChestState chest, string term)
    {
        for (var i = 0; i < chest.SlotCount; i++)
            if (chest[i].IsNamed(term))
                return true;
        return false;
    }

    /// <summary>Filters by <paramref name="term"/> from now on. The chests keep their look until the new matches are in.</summary>
    public void Search(string term)
    {
        Term = Clean(term);
        _untilSearch = 0f;
    }

    /// <summary>Takes the matches a server found.</summary>
    public void SetMatches(HashSet<(int X, int Y, int Z)> matches) => _matches = matches;

    /// <summary>Whether the filter is on and the chest at the cell holds a match.</summary>
    public bool IsMatch((int X, int Y, int Z) cell) => Term.Length > 0 && _matches?.Contains(cell) == true;

    /// <summary>Once a frame: eases the look in and out and, given the world's <paramref name="chests"/> (null on a client),
    /// searches them again every <see cref="ChestConfig.FilterIntervalSeconds"/>.</summary>
    public void Update(float deltaTime, Inventory inventory, ChestManager? chests, ChunkManager chunks, Vector3 eye)
    {
        var on = Term.Length > 0 && IsHeld(inventory);
        _untilSearch -= deltaTime;
        if (on && chests != null && _untilSearch <= 0f)
        {
            _matches = Find(chests, chunks, eye, Term);
            _untilSearch = ChestConfig.FilterIntervalSeconds;
        }
        var step = deltaTime / ChestConfig.FilterEaseSeconds;
        _shown = Math.Clamp(_shown + (on && _matches != null ? step : -step), 0f, 1f);
    }

    /// <summary>How much of the gold tint the chest at the cell is drawn with, 0 to 1: none for a chest without a match, for
    /// one out of range and while the filter is off, all of it for a match once the tint has eased in.</summary>
    public float GoldOf((int X, int Y, int Z) cell, Vector3 eye) =>
        IsJudged(cell, eye) && _matches!.Contains(cell) ? _shown : 0f;

    /// <summary>The share of its lit color the chest at the cell is drawn with: all of it for a match, for one out of range and
    /// while the filter is off, down to <see cref="ChestConfig.FilterDimmedLight"/> for a chest without a match.</summary>
    public float LitShareOf((int X, int Y, int Z) cell, Vector3 eye) =>
        IsJudged(cell, eye) && !_matches!.Contains(cell) ? MathUtils.Lerp(1f, ChestConfig.FilterDimmedLight, _shown) : 1f;

    // Whether the filter shows on the chest at the cell at all, one way or the other
    private bool IsJudged((int X, int Y, int Z) cell, Vector3 eye) =>
        _shown > 0f && _matches != null && IsWithin(cell, eye, ChestConfig.FilterBlocks);

    private static bool IsWithin((int X, int Y, int Z) cell, Vector3 eye, float blocks) =>
        Vector3.DistanceSquared(eye, new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f)) <= blocks * blocks;
}
