using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Coast.Wrecks;

/// <summary>
/// Every cell one shipwreck writes, x and z from its middle column and y from its sand, built once from a
/// <see cref="ShipwreckSite"/>. The hull (<see cref="ShipHull"/>) is read at the eight corners of each cell, and the
/// cell takes the block those fill best: a cube, a slab or stairs, so the curved, tilted skin comes out smoother than
/// cubes alone. Its hold is cleared down to the sand, which drifts in level with the beach. Then the mast's stump, the
/// chest, the ropes off the overhanging side and the loose pieces on the sand. A cell it leaves alone is <see cref="Keep"/>.
/// </summary>
internal sealed class ShipwreckBlueprint
{
    /// <summary>A cell the wreck does not touch: the terrain stays.</summary>
    internal const ushort Keep = ushort.MaxValue;

    private const int Reach = ShipwreckConfig.Reach;
    private const int Width = 2 * Reach + 1;
    private const int Rows = ShipwreckConfig.Depth + ShipwreckConfig.Top + 1;

    private static readonly ushort Planks = ContentRegistry.RequireBlock("oak_planks").Id;
    private static readonly ushort PlankSlab = ContentRegistry.RequireBlock("oak_planks_slab").Id;
    private static readonly ushort PlankStairs = ContentRegistry.RequireBlock("oak_planks_stairs").Id;
    private static readonly ushort Timbers = ContentRegistry.RequireBlock("treated_planks").Id;
    private static readonly ushort TimberSlab = ContentRegistry.RequireBlock("treated_planks_slab").Id;
    private static readonly ushort TimberStairs = ContentRegistry.RequireBlock("treated_planks_stairs").Id;
    private static readonly ushort Beam = ContentRegistry.RequireBlock("oak_support_beam").Id;
    private static readonly ushort Rope = ContentRegistry.RequireBlock("rope").Id;
    private static readonly ushort Driftwood = ContentRegistry.RequireBlock("driftwood").Id;
    private static readonly ushort Chest = ContentRegistry.RequireBlock("shipwreck_chest").Id;

    private readonly ShipwreckSite _site;
    private readonly ushort[] _ids = new ushort[Width * Width * Rows];
    private readonly byte[] _state = new byte[Width * Width * Rows];

    private ShipwreckBlueprint(ShipwreckSite site)
    {
        _site = site;
        Array.Fill(_ids, Keep);
    }

    /// <summary>The cell of the wreck's chest, from its middle column and its sand.</summary>
    internal (int X, int Y, int Z) ChestCell { get; private set; }

    /// <summary>The block and state the wreck writes at (<paramref name="x"/>, <paramref name="y"/>,
    /// <paramref name="z"/>); <see cref="Keep"/> where it writes nothing.</summary>
    internal (ushort Id, byte State) At(int x, int y, int z)
    {
        var index = IndexOf(x, y, z);
        return index < 0 ? (Keep, (byte)0) : (_ids[index], _state[index]);
    }

    private static int IndexOf(int x, int y, int z)
    {
        if (Math.Abs(x) > Reach || Math.Abs(z) > Reach || y < -ShipwreckConfig.Depth || y > ShipwreckConfig.Top) return -1;
        return x + Reach + Width * (z + Reach + Width * (y + ShipwreckConfig.Depth));
    }

    private void Set(int x, int y, int z, ushort id, byte state = 0)
    {
        var index = IndexOf(x, y, z);
        if (index < 0) return;
        _ids[index] = id;
        _state[index] = state;
    }

    internal static ShipwreckBlueprint Build(ShipwreckSite site)
    {
        var plan = new ShipwreckBlueprint(site);
        var hull = new ShipHull(site);
        for (var y = -ShipwreckConfig.Depth; y <= ShipwreckConfig.Top; y++)
        for (var z = -Reach; z <= Reach; z++)
        for (var x = -Reach; x <= Reach; x++)
            plan.HullCell(hull, x, y, z);
        plan.DropLoosePieces();
        plan.Mast();
        plan.PlaceChest();
        plan.Ropes();
        plan.Debris();
        return plan;
    }

    private void HullCell(in ShipHull hull, int x, int y, int z)
    {
        var (ax, az) = ShipwreckSite.StepOf(_site.Inland);
        Span<HullPart> parts = stackalloc HullPart[8];
        var mask = 0;
        var timber = 0;
        for (var i = 0; i < 8; i++)
        {
            var px = x + ((i & 1) == 0 ? -0.25f : 0.25f);
            var pz = z + ((i & 2) == 0 ? -0.25f : 0.25f);
            // The sand's top face is up 0
            var up = y - 0.5f + ((i & 4) == 0 ? -0.25f : 0.25f);
            parts[i] = hull.At(px * ax + pz * az, px * az - pz * ax, up);
            if (parts[i] < HullPart.Plank) continue;
            mask |= 1 << i;
            if (parts[i] == HullPart.Timber) timber++;
        }
        var (shape, state) = ShapeOf(mask);
        if (shape != Shape.None)
        {
            var dark = timber * 2 > System.Numerics.BitOperations.PopCount((uint)mask);
            Set(x, y, z, shape switch
            {
                Shape.Slab => dark ? TimberSlab : PlankSlab,
                Shape.Stairs => dark ? TimberStairs : PlankStairs,
                _ => dark ? Timbers : Planks,
            }, state);
            return;
        }
        var inside = 0;
        foreach (var part in parts)
            if (part is HullPart.Hold or HullPart.OverDeck) inside++;
        if (inside < 4) return;
        Set(x, y, z, y > 0 ? BlockType.Air : TerrainGenerator.SandBlock);
    }

    private enum Shape : byte { None, Slab, Stairs, Cube }

    // The block that fills the eighths of a mask best (bit 0 +x, bit 1 +z, bit 2 the upper half)
    private static (Shape Shape, byte State) ShapeOf(int mask)
    {
        var low = mask & 15;
        var high = mask >> 4;
        var highCount = System.Numerics.BitOperations.PopCount((uint)high);
        if (low == 15)
        {
            if (highCount == 0) return (Shape.Slab, 0);
            if (highCount > 2) return (Shape.Cube, 0);
            // The stairs' high half lies toward their facing: north -Z, south +Z, west -X, east +X
            if ((high & 0b1100) == 0) return (Shape.Stairs, 0);
            if ((high & 0b0011) == 0) return (Shape.Stairs, 1);
            return (high & 0b1010) == 0 ? (Shape.Stairs, (byte)2) : (Shape.Stairs, (byte)3);
        }
        return System.Numerics.BitOperations.PopCount((uint)mask) >= 4 ? (Shape.Cube, (byte)0) : (Shape.None, (byte)0);
    }

    // The holes and the break can cut a plank off from the rest: what no longer hangs together down to the sand is gone
    private void DropLoosePieces()
    {
        var held = new bool[_ids.Length];
        var open = new Stack<(int X, int Y, int Z)>();
        for (var z = -Reach; z <= Reach; z++)
        for (var x = -Reach; x <= Reach; x++)
            Hold(x, 0, z);
        while (open.TryPop(out var cell))
        {
            Hold(cell.X + 1, cell.Y, cell.Z);
            Hold(cell.X - 1, cell.Y, cell.Z);
            Hold(cell.X, cell.Y + 1, cell.Z);
            Hold(cell.X, cell.Y - 1, cell.Z);
            Hold(cell.X, cell.Y, cell.Z + 1);
            Hold(cell.X, cell.Y, cell.Z - 1);
        }
        for (var i = Width * Width * (ShipwreckConfig.Depth + 1); i < _ids.Length; i++)
            if (!held[i] && _ids[i] is not (Keep or BlockType.Air)) (_ids[i], _state[i]) = (Keep, 0);

        void Hold(int x, int y, int z)
        {
            var index = IndexOf(x, y, z);
            if (index < 0 || held[index] || _ids[index] is Keep or BlockType.Air) return;
            held[index] = true;
            open.Push((x, y, z));
        }
    }

    // A column along the hull from its middle toward the whole end, and across it
    private (int X, int Z) Column(int along, int across)
    {
        var (ax, az) = ShipwreckSite.StepOf(_site.Inland);
        return (ax * along + az * across, az * along - ax * across);
    }

    // The mast's stump, snapped off above the deck
    private void Mast()
    {
        var (x, z) = Column(-2, 0);
        var top = 7 + (int)(SplitMix64.Unit(_site.Hash, 10) * 3f);
        for (var y = 1; y <= top; y++) Set(x, y, z, Beam, Placement.UprightHollow);
    }

    // As far toward the whole end as the hold has a floor and headroom, its latch facing the break
    private void PlaceChest()
    {
        for (var along = Reach; along >= -Reach; along--)
        for (var i = 0; i < 7; i++)
        {
            var (x, z) = Column(along, (i & 1) == 0 ? i / 2 : -(i + 1) / 2);
            for (var y = 1; y <= 3; y++)
            {
                if (At(x, y, z).Id != BlockType.Air || At(x, y + 1, z).Id != BlockType.Air) continue;
                var under = At(x, y - 1, z).Id;
                if (under != TerrainGenerator.SandBlock && under != Planks && under != Timbers) continue;
                Set(x, y, z, Chest, (byte)(_site.Inland ^ 1));
                ChestCell = (x, y, z);
                return;
            }
        }
    }

    private int GroundAt(int x, int z) => RuinPlacement.HeightAt(_site.CenterX + x, _site.CenterZ + z) - _site.Ground;

    // Rope ends hanging off the side that leans out over the sand
    private void Ropes()
    {
        var hung = 0;
        for (var i = 0; i < 60 && hung < 3; i++)
        {
            var h = SplitMix64.Mix(_site.Hash + 900UL + (ulong)i);
            var (x, z) = Column((int)(SplitMix64.Unit(h, 0) * 12f) - 5, (int)(SplitMix64.Unit(h, 1) * 13f) - 6);
            for (var y = 8; y > 3; y--)
            {
                if (At(x, y, z).Id is var over && over != Planks && over != Timbers) continue;
                if (At(x, y - 1, z).Id != Keep) break;
                var length = 1 + (int)(SplitMix64.Unit(h, 2) * 3f);
                for (var k = 1; k <= length && y - k > GroundAt(x, z) && At(x, y - k, z).Id == Keep; k++)
                    Set(x, y - k, z, Rope);
                hung++;
                break;
            }
        }
    }

    // Planks, beams and driftwood strewn on the sand round the hull, more of them off the broken end
    private void Debris()
    {
        for (var i = 0; i < ShipwreckConfig.DebrisTries; i++)
        {
            var h = SplitMix64.Mix(_site.Hash + 500UL + (ulong)i);
            var along = (int)(SplitMix64.Unit(h, 0) * 20f) - Reach + 1;
            var across = (int)(SplitMix64.Unit(h, 1) * 23f) - 11;
            var (x, z) = Column(along, across);
            var kind = SplitMix64.Unit(h, 2);
            var facing = (byte)(SplitMix64.Mix(h + 3) & 3);
            if (kind < 0.3f)
            {
                // A spar or a plank a few blocks long, only on ground that is level under all of it
                var (sx, sz) = ShipwreckSite.StepOf(facing);
                var length = 2 + (int)(SplitMix64.Unit(h, 4) * 3f);
                var level = true;
                for (var k = 0; k < length && level; k++)
                    level = Free(x + sx * k, z + sz * k) && GroundAt(x + sx * k, z + sz * k) == GroundAt(x, z);
                for (var k = 0; k < length && level; k++)
                    Set(x + sx * k, GroundAt(x, z) + 1, z + sz * k, kind < 0.16f ? Beam : PlankSlab,
                        kind < 0.16f ? facing : (byte)0);
                continue;
            }
            if (!Free(x, z)) continue;
            var y = GroundAt(x, z) + 1;
            if (kind < 0.55f) Set(x, y, z, PlankSlab);
            else if (kind < 0.7f) Set(x, y, z, TimberSlab);
            else if (kind < 0.8f) Set(x, y, z, PlankStairs, facing);
            else Set(x, y, z, Driftwood, facing);
        }
    }

    // Dry sand the wreck has nothing on or over
    private bool Free(int x, int z)
    {
        if (Math.Abs(x) > Reach || Math.Abs(z) > Reach) return false;
        for (var y = 0; y <= 6; y++)
            if (At(x, y, z).Id != Keep) return false;
        var ground = GroundAt(x, z);
        return Math.Abs(ground) <= 2
               && !TerrainGenerator.IsWaterColumn(_site.CenterX + x, _site.CenterZ + z, ground + _site.Ground);
    }
}
