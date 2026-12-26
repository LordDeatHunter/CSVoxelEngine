using System;
using System.Collections.Generic;
using VoxelEngine.Content.Structures;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// The blocks of the gardens' gates on the authoritative side. A gate stays solid while it opens
/// (<see cref="GardenPlayConfig.GateOpenSeconds"/>, shown by <see cref="GardenShowKind.GateOpening"/>); then its nine cells
/// go to the record's <see cref="GardenRecord.GatesLeft"/>, which is swept until every one is air, however long its chunk
/// takes to load. The thorn vines over a fight room's doorway are written and cleared here the same way. Every write runs
/// the block-edit hooks through <see cref="TowerBlockWriter"/>. Main thread only.
/// </summary>
internal sealed class GardenGates(TowerBlockWriter writer, Action<GardenShow> show)
{
    private readonly List<(GardenRecord Record, GardenLink Link, bool Vines, float Left)> _opening = [];
    private readonly Dictionary<(int, int, int), float> _rattling = [];

    /// <summary>Opens the gate of <paramref name="link"/> in front of everybody.</summary>
    internal void Open(GardenRecord record, GardenLink link)
    {
        _opening.Add((record, link, false, GardenPlayConfig.GateOpenSeconds));
        show(new GardenShow(GardenShowKind.GateOpening, record.Key, link.Index));
    }

    /// <summary>Clears the gate of <paramref name="link"/> without a show: it opened before the world was loaded.</summary>
    internal static void Clear(GardenRecord record, GardenLink link)
    {
        var site = record.Site;
        foreach (var (u, y, v) in link.GateCells)
        {
            var (x, z) = site.ToWorld(u, v);
            record.GatesLeft.Add((x, y, z, GardenPalette.GateBlock(link, u, y, v)));
        }
    }

    /// <summary>Clears whatever gate stands in any doorway off <paramref name="floor"/>, of a kind the layout does not name
    /// there too: a chunk saved before the gates were dealt anew still holds the old one.</summary>
    internal static void ClearFloor(GardenRecord record, int floor)
    {
        var site = record.Site;
        foreach (var link in site.Layout.Links)
        {
            if (site.Layout.Spaces[link.A].Floor != floor) continue;
            var (heartU, heartV) = link.ColumnAt(0, 0);
            foreach (var (u, y, v) in link.FrontCells)
            {
                var (x, z) = site.ToWorld(u, v);
                if ((u, y, v) != (heartU, link.FloorY + 2, heartV)) record.GatesLeft.Add((x, y, z, GardenPalette.GateLeaves));
                else
                    foreach (var heart in GardenPalette.GateHearts) record.GatesLeft.Add((x, y, z, heart));
            }
        }
    }

    /// <summary>Shakes a gate that stays shut, unless one of the garden's was shaken a moment ago.</summary>
    internal void Rattle(GardenRecord record, GardenLink link)
    {
        if (!_rattling.TryAdd(record.Key, GardenPlayConfig.GateRattleSeconds)) return;
        show(new GardenShow(GardenShowKind.GateRattle, record.Key, link.Index));
    }

    /// <summary>Shows the vines growing over the doorway of <paramref name="link"/>; <see cref="GrowVines"/> writes
    /// them.</summary>
    internal void RaiseVines(GardenRecord record, GardenLink link) =>
        show(new GardenShow(GardenShowKind.VinesRising, record.Key, link.Index));

    /// <summary>Writes the vines' cells that still stand open, over whatever a body walks through there. Asked every frame
    /// of a fight, so a cell whose write was put off is filled on the next.</summary>
    internal void GrowVines(GardenRecord record, GardenLink link)
    {
        var (du, dv) = link.Facing;
        foreach (var (u, y, v, block) in VineCells(link))
        {
            var (x, z) = record.Site.ToWorld(u, v);
            if (!writer.TryRead(x, y, z, out var held) || BlockType.IsSolid(held)) continue;
            var state = StructureCell.StateOf(GardenDressing.Turned(record.Site, block, du, dv));
            writer.TryReplace(x, y, z, held, block, state);
        }
    }

    /// <summary>Withers the vines over the doorway in front of everybody.</summary>
    internal void DropVines(GardenRecord record, GardenLink link)
    {
        _opening.Add((record, link, true, GardenPlayConfig.VinesFallSeconds));
        show(new GardenShow(GardenShowKind.VinesFalling, record.Key, link.Index));
    }

    /// <summary>Clears vines a fight left standing when the world closed on it.</summary>
    internal static void ClearVines(GardenRecord record, GardenLink link)
    {
        foreach (var (u, y, v, block) in VineCells(link))
        {
            var (x, z) = record.Site.ToWorld(u, v);
            record.GatesLeft.Add((x, y, z, block));
        }
    }

    /// <summary>The cells thorn vines fill in a doorway, the layer behind its gate's, and the block of each.</summary>
    internal static IEnumerable<(int U, int Y, int V, ushort Block)> VineCells(GardenLink link)
    {
        for (var h = 1; h <= GardenConfig.GateRows; h++)
        for (var across = -1; across <= 1; across++)
        {
            var (u, v) = link.ColumnAt(1, across);
            yield return (u, link.FloorY + h, v, GardenPalette.VineBlock(h, across));
        }
    }

    internal void Update(float deltaTime)
    {
        if (_rattling.Count > 0)
            foreach (var key in new List<(int, int, int)>(_rattling.Keys))
                if ((_rattling[key] -= deltaTime) <= 0f) _rattling.Remove(key);
        for (var i = _opening.Count - 1; i >= 0; i--)
        {
            var (record, link, vines, left) = _opening[i];
            left -= deltaTime;
            if (left > 0f)
            {
                _opening[i] = (record, link, vines, left);
                continue;
            }
            _opening.RemoveAt(i);
            if (vines) ClearVines(record, link);
            else Clear(record, link);
        }
    }

    /// <summary>Clears what is left of the record's opened gates.</summary>
    internal void Sweep(GardenRecord record)
    {
        for (var i = record.GatesLeft.Count - 1; i >= 0; i--)
        {
            var (x, y, z, block) = record.GatesLeft[i];
            if (writer.TryClear(x, y, z, block) is TowerWriteResult.Written or TowerWriteResult.Gone)
                record.GatesLeft.RemoveAt(i);
        }
    }

    /// <summary>Whether vines over the doorway are still withering or waiting to be cleared.</summary>
    internal bool AreVinesFalling(GardenRecord record, GardenLink link)
    {
        foreach (var opening in _opening)
            if (opening.Vines && opening.Record == record && opening.Link.Index == link.Index) return true;
        foreach (var (u, y, v, block) in VineCells(link))
        {
            var (x, z) = record.Site.ToWorld(u, v);
            if (record.GatesLeft.Contains((x, y, z, block))) return true;
        }
        return false;
    }
}
