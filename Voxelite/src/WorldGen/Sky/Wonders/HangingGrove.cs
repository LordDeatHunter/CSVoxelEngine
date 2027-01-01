using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// The grove under an island (<see cref="SkyIslandFeature.Grove"/>): whole trees that grow downward from its hull, great
/// roots that curl out of it, curtains of vines and glowing pods, and a way through it all. The way starts on the land: a
/// great root climbs over the rim, vines hang beside it down to a ledge, and root bridges lead from ledge to ledge under the
/// hull, each ledge slung from the rock by a root of its own. In the frost highland the trees are of crystal. A tree is one
/// of the surface's own, grown in the mirrored air (<see cref="GroveSpace.Mirror"/>) with its parent links turned over, so
/// felling and leaf decay treat it like any other. Pure.
/// </summary>
internal sealed class HangingGrove
{
    private const ulong VineSalt = 0x534B4756UL, KindSalt = 0x534B474BUL;

    private static readonly ushort SkyVine = ContentRegistry.RequireBlock("sky_vine").Id;
    private static readonly ushort HangingMoss = ContentRegistry.RequireBlock("hanging_moss").Id;
    private static readonly ushort Bellflower = ContentRegistry.RequireBlock("amber_bellflower").Id;
    private static readonly ushort GlowVine = ContentRegistry.RequireBlock("glowfruit_vine").Id;
    private static readonly ushort Turf = ContentRegistry.RequireBlock("sky_grass").Id;
    private static readonly ushort GlowMoss = ContentRegistry.RequireBlock("glow_moss").Id;
    private static readonly ushort Fern = ContentRegistry.RequireBlock("fern").Id;
    private static readonly ushort FrostFern = ContentRegistry.RequireBlock("frost_fern").Id;
    private static readonly ushort GlowMushroom = ContentRegistry.RequireBlock("glow_mushroom").Id;

    private readonly SkyIslandPlan _plan;
    private readonly SkyIslandBody _body;
    private readonly GroveSpace _space;
    private readonly ulong _hash;
    private readonly bool _frost;
    private readonly ushort _wood;
    private readonly List<(int X, int Y, int Z, float Radius)> _ledges = [];

    /// <summary>The lowest row a grove under <paramref name="plan"/> may reach.</summary>
    internal static int LowestRow(SkyIslandPlan plan) =>
        Math.Max(WorldGenerationConfig.SkyIslandBottomY + 1, plan.Y - plan.Drop - plan.Hang);

    internal static SkyGrowth Grow(SkyIslandPlan plan)
    {
        var grove = new HangingGrove(plan);
        grove.LayPaths();
        grove.GrowTrees();
        grove.CurlRoots();
        grove.HangVines();
        return new SkyGrowth(grove._space.Cells, grove._ledges.Count == 0 ? null : (grove._ledges[0].X, grove._ledges[0].Y + 1, grove._ledges[0].Z));
    }

    private HangingGrove(SkyIslandPlan plan)
    {
        (_plan, _body) = (plan, plan.Body);
        _hash = SplitMix64.Mix(plan.Hash + 95);
        _frost = _body.Biome == SkyBiome.FrostHighland;
        _wood = TreeSpeciesRegistry.Require(_frost ? "crystal_tree" : "sky_oak").WoodId;
        _space = new GroveSpace(plan, LowestRow(plan), _body.HighY + 4);
    }

    private float Roll(int index) => SplitMix64.Unit(_hash, index);

    // The lowest rock over open air in a column, or null off the island
    private int? HullAt(int x, int z)
    {
        var spans = _body.At(x, z);
        return spans.IsEmpty ? null : spans[0].Bottom;
    }

    // --- The way ---

    private void LayPaths()
    {
        var count = _plan.Tier <= SkyIslandBodyConfig.GreatTier ? 3 : 2;
        var turn = Roll(0) * MathF.Tau;
        (int X, int Y, int Z)? heart = null;
        for (var i = 0; i < count; i++)
        {
            var angle = turn + (i + 0.5f * Roll(1 + i)) * MathF.Tau / count;
            if (FindRim(angle) is not { } rim) continue;
            var ledge = DropFromRim(rim, angle);
            heart ??= FindHeart();
            if (heart is not { } middle) continue;
            LeadTo(ledge, middle, 10 + i);
        }

        if (heart is { } at) BuildLedge(at.X, at.Y, at.Z, SkyWonderConfig.GroveLedgeMaxRadius + 0.6f, HullAt(at.X, at.Z));
        // The ledges are dressed when every bridge has come in, so none ends in a fern
        foreach (var ledge in _ledges) DressLedge(ledge);
    }

    // The heart of the grove: under the hull's low middle, with air to stand in
    private (int X, int Y, int Z)? FindHeart()
    {
        for (var i = 0; i < 20; i++)
        {
            var angle = Roll(20 + 2 * i) * MathF.Tau;
            var away = Roll(21 + 2 * i) * _plan.Size * 0.4f;
            int x = _plan.X + (int)(MathF.Cos(angle) * away), z = _plan.Z + (int)(MathF.Sin(angle) * away);
            if (HullAt(x, z) is not { } hull) continue;
            var y = hull - SkyWonderConfig.GroveLedgeDepth - 2;
            if (y - 6 > _space.MinY) return (x, y, z);
        }

        return null;
    }

    // The last column of the land along a direction, with the sky under the way out
    private (int X, int Z, int Top)? FindRim(float angle)
    {
        for (var turn = 0; turn < 9; turn++)
        {
            var toward = angle + (turn % 2 == 0 ? 1 : -1) * (turn + 1) / 2 * 0.16f;
            float dx = MathF.Cos(toward), dz = MathF.Sin(toward);
            for (var i = _plan.Radius; i > 6; i--)
            {
                int x = _plan.X + (int)MathF.Round(dx * i), z = _plan.Z + (int)MathF.Round(dz * i);
                if (!_body.TryTop(x, z, out var span)) continue;
                // A thin rim alone: under a thick one the climb down is a long way along bare rock
                if (span.Water > span.Top || span.Top - _body.At(x, z)[0].Bottom > SkyWonderConfig.GroveRimMost) break;
                return (x, z, span.Top);
            }
        }

        return null;
    }

    // The root over the rim with the strands beside it, down to the first ledge
    private (int X, int Y, int Z) DropFromRim((int X, int Z, int Top) rim, float angle)
    {
        var outward = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
        var edge = new Vector3(rim.X, rim.Top + 1, rim.Z);
        var knee = edge + outward * 4f + new Vector3(0f, 0.6f, 0f);
        var hull = _body.At(rim.X, rim.Z)[0].Bottom;
        var down = Math.Max(SkyWonderConfig.GroveLedgeDepth + 2, rim.Top - hull + 5);
        var ledge = edge + outward * 4.5f - new Vector3(0f, down, 0f);
        var (lx, ly, lz) = ((int)MathF.Round(ledge.X), (int)ledge.Y, (int)MathF.Round(ledge.Z));
        BuildLedge(lx, ly, lz, SkyWonderConfig.GroveLedgeMinRadius + 0.4f, null);
        Limb([edge - outward * 5f - Vector3.UnitY, edge, knee, knee + outward * 2f - new Vector3(0f, 3f, 0f), new Vector3(lx, ly, lz) + outward * 2f], 1.25f, 0.9f);

        // Strands from the root's back down to the ledge, on both sides of it
        var side = new Vector3(-outward.Z, 0f, outward.X);
        foreach (var (along, across) in ((float, float)[])[(1.5f, 1f), (2.5f, -1f), (3f, 1f), (3.5f, 0f)])
        {
            var at = edge + outward * along + side * across;
            int x = (int)MathF.Round(at.X), z = (int)MathF.Round(at.Z);
            for (var y = rim.Top + 3; y > rim.Top - 4; y--)
            {
                if (!_space.TryGet(x, y, z, out var holder) || holder.Block != _wood || !_space.IsOpen(x, y - 1, z)) continue;
                Hang(x, y - 1, z, SkyVine, y - 1 - ly);
                break;
            }
        }

        return (lx, ly, lz);
    }

    // Root bridges from one ledge to another with ledges between, a step at most a block
    private void LeadTo((int X, int Y, int Z) from, (int X, int Y, int Z) to, int salt)
    {
        float dx = to.X - from.X, dz = to.Z - from.Z;
        var length = MathF.Sqrt(dx * dx + dz * dz);
        var legs = Math.Max(1, (int)MathF.Round(length / SkyWonderConfig.GroveLegBlocks));
        var side = length < 1f ? Vector2.Zero : new Vector2(-dz, dx) / length;
        var at = from;
        for (var leg = 1; leg <= legs; leg++)
        {
            var share = leg / (float)legs;
            var bend = leg == legs ? 0f : (SplitMix64.Unit(_hash, 100 * salt + leg) - 0.5f) * 14f;
            int x = from.X + (int)(dx * share + side.X * bend), z = from.Z + (int)(dz * share + side.Y * bend);
            var y = leg == legs ? to.Y : (int)MathUtils.Lerp(from.Y, to.Y, share);
            if (leg < legs && HullAt(x, z) is { } hull) y = Math.Min(y, hull - SkyWonderConfig.GroveLedgeDepth);
            y = Math.Max(y, _space.MinY + 6);
            Bridge(at, (x, y, z));
            if (leg < legs)
                BuildLedge(x, y, z, MathUtils.Lerp(SkyWonderConfig.GroveLedgeMinRadius, SkyWonderConfig.GroveLedgeMaxRadius,
                    SplitMix64.Unit(_hash, 100 * salt + 50 + leg)), HullAt(x, z));
            at = (x, y, z);
        }
    }

    // A root two or three blocks wide to walk on: it stays clear of the hull and no step in it is higher than a block
    private void Bridge((int X, int Y, int Z) from, (int X, int Y, int Z) to)
    {
        float dx = to.X - from.X, dz = to.Z - from.Z;
        var steps = Math.Max(2, (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dz * dz)));
        var rows = new int[steps + 1];
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var row = MathUtils.Lerp(from.Y, to.Y, t) - 4f * SkyWonderConfig.GroveBridgeSag * steps * t * (1f - t);
            rows[i] = (int)MathF.Round(row);
            if (HullAt(from.X + (int)MathF.Round(dx * t), from.Z + (int)MathF.Round(dz * t)) is { } hull) rows[i] = Math.Min(rows[i], hull - 5);
        }

        for (var i = 1; i <= steps; i++) rows[i] = Math.Min(rows[i], rows[i - 1] + 1);
        for (var i = steps - 1; i >= 0; i--) rows[i] = Math.Min(rows[i], rows[i + 1] + 1);
        var state = MathF.Abs(dx) > MathF.Abs(dz) ? WoodState.LyingX : WoodState.LyingZ;
        var side = Vector2.Normalize(new Vector2(-dz, dx));
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            for (var across = -1f; across <= 1f; across += 0.5f)
            {
                int x = (int)MathF.Round(from.X + dx * t + side.X * across), z = (int)MathF.Round(from.Z + dz * t + side.Y * across);
                _space.Put(x, rows[i], z, _wood, state);
                for (var up = 1; up <= 3; up++) _space.Keep(x, rows[i] + up, z);
            }
        }
    }

    // A round floor of roots to stand on, slung from the hull by a root at its back
    private void BuildLedge(int x, int y, int z, float radius, int? hull)
    {
        var reach = (int)MathF.Ceiling(radius);
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            var d = MathF.Sqrt(dx * dx + dz * dz);
            if (d > radius + 0.3f) continue;
            _space.Put(x + dx, y, z + dz, Turf, 0, over: true);
            if (d < radius - 0.4f) _space.Put(x + dx, y - 1, z + dz, _wood, WoodState.LyingX);
            if (d < radius - 1.6f) _space.Put(x + dx, y - 2, z + dz, _wood, WoodState.LyingZ);
            for (var up = 1; up <= 4; up++) _space.Keep(x + dx, y + up, z + dz);
        }

        _ledges.Add((x, y, z, radius));
        if (hull is not { } rock) return;
        var angle = SplitMix64.Unit(SplitMix64.Mix(_hash + (ulong)(uint)(x * 31 + z)), 0) * MathF.Tau;
        var back = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
        var foot = new Vector3(x, y - 1, z) + back * (radius - 0.5f);
        Limb([foot, foot + back * 2f + new Vector3(0f, (rock - y) * 0.5f, 0f), foot + back * 0.5f + new Vector3(0f, rock - y + 4f, 0f)], 0.8f, 1.5f);
    }

    private void DressLedge((int X, int Y, int Z, float Radius) ledge)
    {
        var reach = (int)MathF.Ceiling(ledge.Radius);
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            int x = ledge.X + dx, z = ledge.Z + dz;
            if (!_space.TryGet(x, ledge.Y, z, out var floor) || floor.Block != Turf) continue;
            var hash = SkyBiomes.Hash(x, z, KindSalt);
            var roll = SplitMix64.Unit(hash, 0);
            if (roll < 0.12f) _space.Put(x, ledge.Y, z, GlowMoss, 0, over: true);
            else if (roll < 0.34f && _space.IsOpen(x, ledge.Y + 1, z)) _space.Put(x, ledge.Y + 1, z, roll < 0.17f ? GlowMushroom : _frost ? FrostFern : Fern, 0);

            // A beard of vines and a pod or two under it
            if (LowestOf(x, ledge.Y, z) is not { } under || !_space.IsOpen(x, under - 1, z)) continue;
            roll = SplitMix64.Unit(hash, 1);
            if (roll < 0.1f) Hang(x, under - 1, z, SkyHarvest.LanternPod, 1);
            else if (roll < 0.45f) Hang(x, under - 1, z, roll < 0.3f ? SkyVine : HangingMoss, 2 + (int)(SplitMix64.Unit(hash, 2) * 7f));
        }
    }

    // The lowest of the grove's solid cells stacked under a ledge's floor
    private int? LowestOf(int x, int y, int z)
    {
        while (_space.TryGet(x, y - 1, z, out var under) && BlockType.IsSolid(under.Block)) y--;
        return y;
    }

    // --- Trees ---

    private void GrowTrees()
    {
        var most = (int)MathUtils.Lerp(SkyWonderConfig.GroveMinTrees, SkyWonderConfig.GroveMaxTrees,
            MathUtils.Clamp01((_plan.Size - SkyWonderConfig.GroveMinReach) / (SkyIslandBodyConfig.MaxReach[SkyIslandBodyConfig.GreatTier] - SkyWonderConfig.GroveMinReach)));
        var roots = new List<(int X, int Z)>();
        for (var attempt = 0; attempt < most * 8 && roots.Count < most; attempt++)
        {
            var roll = SplitMix64.Mix(_hash + (ulong)(4000 + attempt));
            var x = _body.MinX + (int)(SplitMix64.Unit(roll, 0) * (_body.MaxX - _body.MinX + 1));
            var z = _body.MinZ + (int)(SplitMix64.Unit(roll, 1) * (_body.MaxZ - _body.MinZ + 1));
            if (HullAt(x, z) is not { } hull || roots.Exists(r => Math.Max(Math.Abs(r.X - x), Math.Abs(r.Z - z)) < SkyWonderConfig.GroveTreeSpacing)) continue;
            // Flat over it, so the trunk does not grow along a flank
            if (HullAt(x + 2, z) is not { } a || HullAt(x - 2, z) is not { } b || HullAt(x, z + 2) is not { } c || HullAt(x, z - 2) is not { } d
                || Math.Min(Math.Min(a, b), Math.Min(c, d)) < hull - 3) continue;
            var species = _frost ? "crystal_tree" : SplitMix64.Unit(roll, 2) < SkyWonderConfig.GroveCedarShare ? "windcedar" : "sky_oak";
            if (GrowDown(TreeSpeciesRegistry.Require(species), x, hull, z)) roots.Add((x, z));
        }
    }

    private bool GrowDown(TreeSpecies species, int x, int hull, int z)
    {
        // The tree stands on the row under the hull with the world turned over
        var mirror = new GroveSpace.Mirror(_space, hull - 1);
        var foot = mirror.RowOf(hull - 1);
        for (var up = 0; up < 5; up++)
            if (!mirror.IsFree(x, foot + up, z)) return false;
        var graph = TreeGrower.GrowToMaturity(species, x, foot, z, mirror);
        var cells = TreeRasterizer.Rasterize(graph, species, mirror, out var woodCount).ToArray();
        for (var i = 0; i < cells.Length; i++)
        {
            var cell = cells[i];
            if (cell.Block != species.WoodId && cell.Block != species.LeavesId) continue;
            _space.Put(cell.X, mirror.RowOf(cell.Y), cell.Z, cell.Block, i < woodCount ? TurnOver(cell.State) : cell.State);
        }

        return true;
    }

    // A wood cell's state upside down: up and down change places in its link. The root is marked a shell, which holds the
    // tree as well and leaves no stump standing under a ceiling when it is cut
    private static byte TurnOver(byte state) => WoodState.Parent(state) switch
    {
        TreeDirections.Up => WoodState.WithParent(state, TreeDirections.Down),
        TreeDirections.Down => WoodState.WithParent(state, TreeDirections.Up),
        WoodState.ParentRoot => WoodState.WithShell(state, true),
        _ => state,
    };

    // --- Roots and vines ---

    // Great roots curling out of the hull and down, thinner to the tip
    private void CurlRoots()
    {
        var count = (int)MathUtils.Lerp(4f, 11f, MathUtils.Clamp01(_plan.Size / SkyIslandBodyConfig.MaxReach[SkyIslandBodyConfig.GreatTier]));
        for (var i = 0; i < count; i++)
        {
            var roll = SplitMix64.Mix(_hash + (ulong)(6000 + i));
            var angle = (i + SplitMix64.Unit(roll, 0)) * MathF.Tau / count;
            var away = MathUtils.Lerp(0.35f, 0.85f, SplitMix64.Unit(roll, 1)) * _plan.Size;
            int x = _plan.X + (int)(MathF.Cos(angle) * away), z = _plan.Z + (int)(MathF.Sin(angle) * away);
            if (HullAt(x, z) is not { } hull) continue;
            var length = MathF.Min(MathUtils.Lerp(12f, 26f, SplitMix64.Unit(roll, 2)), hull - _space.MinY - 3);
            if (length < 8f) continue;
            var outward = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
            var side = new Vector3(-outward.Z, 0f, outward.X) * MathUtils.Lerp(-7f, 7f, SplitMix64.Unit(roll, 3));
            var top = new Vector3(x, hull + 2, z);
            var tip = top + outward * 5f + side - Vector3.UnitY * length;
            Limb([top, top + outward * 7f - Vector3.UnitY * (length * 0.35f), top + outward * 8f + side - Vector3.UnitY * (length * 0.7f), tip], 1.7f, 0.45f);
            var (tx, ty, tz) = ((int)MathF.Round(tip.X), (int)MathF.Round(tip.Y), (int)MathF.Round(tip.Z));
            for (var y = ty + 2; y > ty - 3; y--)
            {
                if (!_space.TryGet(tx, y, tz, out _) || !_space.IsOpen(tx, y - 1, tz)) continue;
                Hang(tx, y - 1, tz, GlowVine, 3);
                break;
            }
        }
    }

    // A round limb of wood along a smooth line through the points
    private void Limb(Vector3[] points, float fromRadius, float toRadius)
    {
        var length = 0f;
        for (var i = 1; i < points.Length; i++) length += Vector3.Distance(points[i - 1], points[i]);
        var steps = Math.Max(2, (int)(length * 2.2f));
        var before = points[0];
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var at = PointOn(points, t);
            var run = Vector3.Abs(at - before);
            var state = i == 0 || run.Y >= run.X && run.Y >= run.Z ? WoodState.Detached : run.X > run.Z ? WoodState.LyingX : WoodState.LyingZ;
            before = at;
            var radius = MathUtils.Lerp(fromRadius, toRadius, t);
            var reach = (int)MathF.Ceiling(radius);
            for (var dx = -reach; dx <= reach; dx++)
            for (var dy = -reach; dy <= reach; dy++)
            for (var dz = -reach; dz <= reach; dz++)
            {
                int x = (int)MathF.Round(at.X) + dx, y = (int)MathF.Round(at.Y) + dy, z = (int)MathF.Round(at.Z) + dz;
                if ((dx, dy, dz) != (0, 0, 0) && Vector3.DistanceSquared(new Vector3(x, y, z), at) > radius * radius) continue;
                _space.Put(x, y, z, _wood, state);
            }
        }
    }

    // A point at 0..1 along a Catmull-Rom line through the points
    private static Vector3 PointOn(Vector3[] points, float t)
    {
        var at = t * (points.Length - 1);
        var i = Math.Min((int)at, points.Length - 2);
        var s = at - i;
        Vector3 a = points[Math.Max(i - 1, 0)], b = points[i], c = points[i + 1], d = points[Math.Min(i + 2, points.Length - 1)];
        return 0.5f * (2f * b + (c - a) * s + (2f * a - 5f * b + 4f * c - d) * (s * s) + (3f * b - a - 3f * c + d) * (s * s * s));
    }

    // Curtains of vines from the hull in patches, lights between them, and strands from the boughs
    private void HangVines()
    {
        for (var x = _body.MinX; x <= _body.MaxX; x++)
        for (var z = _body.MinZ; z <= _body.MaxZ; z++)
        {
            if (HullAt(x, z) is not { } hull || !_space.IsOpen(x, hull - 1, z)) continue;
            var hash = SkyBiomes.Hash(x, z, VineSalt);
            if (hash % SkyWonderConfig.GroveLampRate == 0)
            {
                var lamp = (hash >> 20) % 5;
                if (lamp < 2) Hang(x, hull - 1, z, Bellflower, 1);
                else Hang(x, hull - 1, z, GlowVine, 1 + (int)lamp);
                continue;
            }

            var patch = 0.5f + 0.5f * SkyIslands.OutlineNoise.GetNoise(x * 4f + 210f, z * 4f - 530f);
            if (SplitMix64.Unit(hash, 0) >= MathUtils.Lerp(SkyWonderConfig.GroveVineMin, SkyWonderConfig.GroveVineMax, patch * patch)) continue;
            var roll = SplitMix64.Unit(hash, 1);
            Hang(x, hull - 1, z, SplitMix64.Unit(hash, 2) < 0.6f ? SkyVine : HangingMoss,
                2 + (int)(roll * roll * roll * patch * SkyWonderConfig.GroveVineMaxLength));
        }

        var boughs = new List<TreeCell>();
        foreach (var cell in _space.Cells)
            if (BlockType.IsSolid(cell.Block) && _space.IsOpen(cell.X, cell.Y - 1, cell.Z)
                && SplitMix64.Unit(SkyBiomes.Hash(cell.X, cell.Z, VineSalt ^ (ulong)(uint)cell.Y), 0) < SkyWonderConfig.GroveBoughVineShare)
                boughs.Add(cell);
        foreach (var cell in boughs)
        {
            var hash = SkyBiomes.Hash(cell.X, cell.Z, KindSalt ^ (ulong)(uint)cell.Y);
            // Pods glow but light nothing, so every other one is a bellflower
            if (hash % 9 == 0) Hang(cell.X, cell.Y - 1, cell.Z, hash % 2 == 0 ? Bellflower : SkyHarvest.LanternPod, 1);
            else Hang(cell.X, cell.Y - 1, cell.Z, _frost || hash % 3 != 0 ? SkyVine : HangingMoss, 1 + (int)((hash >> 16) % 5));
        }
    }

    // A strand hanging down from the cell (x, y, z), as far as the air goes
    private void Hang(int x, int y, int z, ushort block, int length)
    {
        for (var i = 0; i < length; i++)
            if (!_space.IsOpen(x, y - i, z) || !_space.Put(x, y - i, z, block, 0)) return;
    }
}
