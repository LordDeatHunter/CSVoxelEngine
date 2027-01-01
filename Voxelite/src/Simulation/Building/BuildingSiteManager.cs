using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Building;

/// <summary>
/// Block-entity registry of the building sites (<see cref="BlockRenderer.BuildingSite"/>): what each builds and which
/// parts are in it. Authoritative in singleplayer and on the server; a client's copy is replaced by the station snapshots.
/// A site whose block is gone, however it went, drops its parts once and is forgotten; one in an unloaded chunk waits.
/// Main thread only.
/// </summary>
public sealed class BuildingSiteManager
{
    private readonly Dictionary<(int X, int Y, int Z), BuildingSite> _sites = new();
    private readonly List<(int X, int Y, int Z)> _stale = [];

    /// <summary>Every site with its cell.</summary>
    public IReadOnlyDictionary<(int X, int Y, int Z), BuildingSite> All => _sites;

    /// <summary>Whether the world holds as many sites as a snapshot can carry; no more may be begun then.</summary>
    public bool IsFull => _sites.Count >= StationNetCodec.MaxEntries;

    /// <summary>The site in a cell, or null.</summary>
    public BuildingSite? At((int X, int Y, int Z) cell) => _sites.GetValueOrDefault(cell);

    /// <summary>Whether a block is a building site.</summary>
    public static bool IsSite(ushort blockId) => BlockType.ById[blockId]?.Renderer == BlockRenderer.BuildingSite;

    /// <summary>The block a site stands as.</summary>
    public static ushort BlockId => ContentRegistry.RequireBlock("building_site").Id;

    /// <summary>Begins a site with nothing in it.</summary>
    internal void Begin((int X, int Y, int Z) cell, CraftingRecipe recipe) => _sites[cell] = new BuildingSite(recipe);

    /// <summary>Forgets a site, handing it to the caller with whatever is in it.</summary>
    internal BuildingSite? Take((int X, int Y, int Z) cell) => _sites.Remove(cell, out var site) ? site : null;

    /// <summary>Drops the parts of a site whose block is gone where it was, and forgets it.</summary>
    public void NotifyBlockRemoved((int X, int Y, int Z) cell, DropManager drops)
    {
        if (Take(cell) is { } site) Spill(site, cell, drops);
    }

    /// <summary>Drops everything in <paramref name="site"/> in the middle of the cell.</summary>
    internal static void Spill(BuildingSite site, (int X, int Y, int Z) cell, DropManager drops)
    {
        var at = new Vector3(cell.X, cell.Y, cell.Z);
        var (counted, instances) = site.TakeOut(_ => true);
        foreach (var (id, count) in counted) drops.Spawn(id, at, count);
        foreach (var stack in instances) drops.SpawnInstance(stack, at + new Vector3(0.5f));
    }

    /// <summary>Lets go of every site that lost its block without an edit of its own (a blast, a falling block).</summary>
    public void Update(ChunkManager chunks, DropManager drops)
    {
        if (_sites.Count == 0) return;
        _stale.Clear();
        foreach (var cell in _sites.Keys)
            if (chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && !IsSite(id))
                _stale.Add(cell);
        foreach (var cell in _stale) NotifyBlockRemoved(cell, drops);
    }

    /// <summary>Every site by content name, for <c>stations.json</c>.</summary>
    internal List<BuildingSiteData> Capture()
    {
        List<string> unnamed = [];
        var data = _sites.Select(entry => new BuildingSiteData
        {
            Cell = [entry.Key.X, entry.Key.Y, entry.Key.Z],
            Builds = SaveNames.NameOf(entry.Value.Recipe.ResultId),
            Parts = [.. entry.Value.Counts.Select(c => new BuildingSiteData.PartData { Item = SaveNames.NameOf(c.Key), Count = c.Value })],
            Instances = [.. entry.Value.Instances.Select(s => InventorySaveCodec.ExportInstance(s, unnamed)).OfType<PlayerSaveData.ToolData>()],
        }).ToList();
        if (unnamed.Count > 0) Log.Warn($"Building sites: left out content with no save name: {string.Join(", ", unnamed)}");
        return data;
    }

    /// <summary>Adds the sites saved by <see cref="Capture"/> to an empty registry. A site whose cell is bad or whose
    /// machine is no longer built this way is dropped, as is a part that no longer resolves; returns how many were.</summary>
    internal int Restore(IReadOnlyList<BuildingSiteData>? saved)
    {
        var skipped = 0;
        foreach (var data in saved ?? [])
        {
            if (data == null || IsFull || !StationSaveCodec.TryCell(data.Cell, out var cell)
                || !SaveNames.TryResolve(data.Builds, out var builds) || ContentRegistry.SiteRecipeFor(builds) is not { } recipe)
            {
                skipped++;
                continue;
            }
            var site = new BuildingSite(recipe);
            foreach (var part in data.Parts ?? [])
            {
                if (part is { Count: > 0 } && SaveNames.TryResolve(part.Item, out var id)) site.Put(id, part.Count);
                else skipped++;
            }
            foreach (var instance in data.Instances ?? [])
            {
                if (instance != null && InventorySaveCodec.ImportInstance(0, instance, []) is { } stack) site.Put(stack);
                else skipped++;
            }
            _sites[cell] = site;
        }
        return skipped;
    }

    /// <summary>Writes every site (cell, machine, what is in it) for the station broadcast.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        writer.Write(_sites.Count);
        foreach (var (cell, site) in _sites)
        {
            StationNetCodec.WriteCell(writer, cell.X, cell.Y, cell.Z);
            writer.WriteId(site.Recipe.ResultId);
            var ids = site.Counts.Keys.Concat(site.Instances.Select(s => s.DefinitionId)).Distinct().ToArray();
            writer.Write((byte)Math.Min(ids.Length, byte.MaxValue));
            foreach (var id in ids.Take(byte.MaxValue))
            {
                writer.WriteId(id);
                writer.Write(site.CountOf(id));
            }
        }
    }

    /// <summary>Replaces the sites with a snapshot written by <see cref="WriteNet"/>: a client's display-only mirror.</summary>
    internal void ReadNet(PacketReader reader)
    {
        _sites.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var cell = StationNetCodec.ReadCell(reader);
            var builds = reader.ReadId();
            var site = ContentRegistry.SiteRecipeFor(builds) is { } recipe ? new BuildingSite(recipe) : null;
            for (var left = reader.ReadByte(); left > 0; left--)
            {
                var id = reader.ReadId();
                var held = reader.ReadInt();
                site?.Put(id, held);
            }
            if (site != null) _sites[cell] = site;
        }
    }
}
