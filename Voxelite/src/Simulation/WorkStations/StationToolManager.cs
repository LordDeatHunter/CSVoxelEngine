using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.WorkStations;

/// <summary>
/// The tools lying on crafting stations (the saw and the wirecutter on a workbench), keyed by the station's main cell: for
/// each upgrade (<see cref="StationUpgrade"/>) the very <see cref="ItemStack"/> that was set there, with the uses it has
/// left. The station's state bit alone says whether an upgrade is on it (<see cref="StationUpgrade.IsSet"/>): a tool
/// whose bit is clear is forgotten (<see cref="Update"/>), and a set bit without a tool (a save from before tools were
/// kept) stands for an unworn one of the upgrade's item (<see cref="ToolAt"/>). Authoritative in singleplayer and on a
/// server; a client mirrors it and only predicts wear. Main thread only.
/// </summary>
public sealed class StationToolManager
{
    // The tools by the name of their upgrade, which a reordered upgrades list leaves alone
    private readonly Dictionary<(int X, int Y, int Z), Dictionary<string, ItemStack>> _stations = new();
    private readonly List<((int X, int Y, int Z) Cell, string Upgrade)> _stale = [];

    /// <summary>Lays <paramref name="tool"/> (copied, with its wear) on the station as <paramref name="upgrade"/>.</summary>
    public void Put((int X, int Y, int Z) cell, StationUpgrade upgrade, ItemStack tool)
    {
        if (!_stations.TryGetValue(cell, out var tools)) _stations[cell] = tools = new Dictionary<string, ItemStack>();
        tools[upgrade.Name] = tool.CloneAs(0);
    }

    /// <summary>The tool of an upgrade the station carries: the one set there, or an unworn one when none is
    /// recorded.</summary>
    public ItemStack ToolAt((int X, int Y, int Z) cell, StationUpgrade upgrade) =>
        _stations.GetValueOrDefault(cell)?.GetValueOrDefault(upgrade.Name) ?? new ItemStack(0, upgrade.ItemId);

    /// <summary><see cref="ToolAt"/>, taken off: the caller clears the station's state bit.</summary>
    public ItemStack Take((int X, int Y, int Z) cell, StationUpgrade upgrade)
    {
        var tool = ToolAt(cell, upgrade);
        Remove(cell, upgrade.Name);
        return tool;
    }

    /// <summary>Whether a tool is recorded for the upgrade at the cell: how a broken station's loot finds its main cell
    /// from the half that was hit.</summary>
    internal bool Holds((int X, int Y, int Z) cell, StationUpgrade upgrade) =>
        _stations.GetValueOrDefault(cell)?.ContainsKey(upgrade.Name) == true;

    /// <summary>Wears the tool by <paramref name="uses"/>; true when that broke it. One without durability never
    /// wears.</summary>
    public bool Wear((int X, int Y, int Z) cell, StationUpgrade upgrade, int uses)
    {
        var tool = ToolAt(cell, upgrade);
        if (!tool.UsesDurability) return false;
        var broke = tool.Damage(uses);
        Put(cell, upgrade, tool);
        return broke;
    }

    /// <summary>Forgets every tool whose station is gone or no longer carries its upgrade, once its chunk is loaded; what
    /// a break drops was taken out by then.</summary>
    public void Update(ChunkManager chunks)
    {
        _stale.Clear();
        foreach (var (cell, tools) in _stations)
        {
            if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out var state)) continue;
            var upgrades = BlockType.ById[id]?.Upgrades ?? [];
            foreach (var name in tools.Keys)
                if (!upgrades.Any(u => u.Name == name && u.IsSet(state))) _stale.Add((cell, name));
        }
        foreach (var (cell, name) in _stale) Remove(cell, name);
    }

    private void Remove((int X, int Y, int Z) cell, string upgrade)
    {
        if (!_stations.TryGetValue(cell, out var tools)) return;
        tools.Remove(upgrade);
        if (tools.Count == 0) _stations.Remove(cell);
    }

    /// <summary>Every station's tools by content name, for <c>stations.json</c> and the wire.</summary>
    public List<StationSaveData.StationToolsData> Capture()
    {
        var data = new List<StationSaveData.StationToolsData>(_stations.Count);
        foreach (var (cell, tools) in _stations)
        {
            var saved = new Dictionary<string, PlayerSaveData.ToolData?>();
            foreach (var (upgrade, tool) in tools)
                if (InventorySaveCodec.ExportInstance(tool, []) is { } exported) saved[upgrade] = exported;
            data.Add(new StationSaveData.StationToolsData { Cell = [cell.X, cell.Y, cell.Z], Tools = saved });
        }
        return data;
    }

    /// <summary>Adds the tools saved by <see cref="Capture"/> to an empty registry. An entry with a bad cell and a tool
    /// that no longer resolves are dropped; returns how many were.</summary>
    public int Restore(IReadOnlyList<StationSaveData.StationToolsData>? data)
    {
        if (data == null) return 0;
        var skipped = 0;
        foreach (var entry in data)
        {
            if (entry?.Tools == null || !StationSaveCodec.TryCell(entry.Cell, out var cell))
            {
                skipped++;
                continue;
            }
            var tools = new Dictionary<string, ItemStack>();
            foreach (var (upgrade, saved) in entry.Tools)
            {
                if (saved != null && InventorySaveCodec.ImportInstance(0, saved, []) is { } tool) tools[upgrade] = tool;
                else skipped++;
            }
            if (tools.Count > 0) _stations[cell] = tools;
        }
        return skipped;
    }

    /// <summary>Writes every station's tools for a client's mirror.</summary>
    public void WriteNet(PacketWriter writer) => writer.WriteBytes(JsonSerializer.SerializeToUtf8Bytes(Capture()));

    /// <summary>Replaces every station's tools with a snapshot written by <see cref="WriteNet"/>.</summary>
    public void ReadNet(PacketReader reader)
    {
        _stations.Clear();
        Restore(JsonSerializer.Deserialize<List<StationSaveData.StationToolsData>>(reader.ReadBytes()));
    }
}
