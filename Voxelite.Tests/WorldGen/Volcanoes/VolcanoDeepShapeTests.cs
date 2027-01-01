using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Volcanoes;

/// <summary>Integer-only rules of the volcano dungeon: its shaft and stairs, the three halls, the stairwells, the
/// antechamber, the gate and the chamber's arena; no seed, registry or column is initialized. The sites are synthetic,
/// one per entrance side, with crater floors across the legal range.</summary>
public sealed class VolcanoDeepShapeTests(ITestOutputHelper output)
{
    private static readonly VolcanoSite SurfaceOnly = new(true, 0f, 0f, 100f, 40f, 130, 100f);
    private static readonly VolcanoSite[] Sites = BuildSites();

    // One site per entrance side, the lowest and the highest legal crater floors among them
    private static VolcanoSite[] BuildSites()
    {
        var lowest = (int)WorldGenerationConfig.VolcanoMinSummit - WorldGenerationConfig.VolcanoCraterDrop;
        var highest = (int)WorldGenerationConfig.VolcanoMaxSummit - WorldGenerationConfig.VolcanoCraterDrop - 1;
        var floors = new[] { lowest, highest, (lowest + highest) / 2, lowest + 9 };
        var sites = new List<VolcanoSite>();
        for (var axis = -40; sites.Count < 4; axis += 7)
        {
            var site = new VolcanoSite(true, axis + 0.25f, -axis + 0.75f, 300f, 40f, floors[sites.Count], 100f,
                new VolcanoDeep(true, axis, -axis));
            if (sites.All(s => VolcanoLayout.FacingOf(s) != VolcanoLayout.FacingOf(site))) sites.Add(site);
        }
        return sites.ToArray();
    }

    public static TheoryData<int> SiteIndexes => new() { 0, 1, 2, 3 };

    private static VolcanoCell At(VolcanoSite site, int x, int y, int z) =>
        VolcanoShape.Classify(site, x, y, z, VolcanoShape.CraterFloorAt(site, x, z));

    /// <summary>Whether a body can stand in or pass through a cell: owned air, or the open sky over the crater
    /// floor (unowned cells there are the cone's air).</summary>
    private static bool Open(VolcanoSite site, int x, int y, int z)
    {
        var cell = At(site, x, y, z);
        return cell == VolcanoCell.Air || (cell == VolcanoCell.None && y > VolcanoShape.CraterFloorAt(site, x, z));
    }

    // A full block a body stands on (a railing, a chest, a waystone and a lantern are not floors)
    private static bool Rock(VolcanoCell cell) => cell is VolcanoCell.Lining or VolcanoCell.Magma or VolcanoCell.Brick
        or VolcanoCell.Paving or VolcanoCell.Basalt or VolcanoCell.Obsidian or VolcanoCell.Ember or VolcanoCell.Cracked or VolcanoCell.Brazier;

    /// <summary>Whether a body can stand on surface <paramref name="surface2"/> (half blocks) of a column: a full block or
    /// a slab right under it and two open cells over it.</summary>
    private static bool Stands(VolcanoSite site, int x, int z, int surface2)
    {
        var feet = (surface2 + 1) >> 1;
        var under = At(site, x, feet - 1, z);
        var floored = (surface2 & 1) == 0 ? Rock(under) : under == VolcanoCell.Slab;
        return floored && Open(site, x, feet, z) && Open(site, x, feet + 1, z);
    }

    /// <summary>Every standing place a body reaches from the crater floor beside the hole walking one column at a time
    /// and rising or falling at most half a block per step (no jumps, no drops, no digging), with the steps it took to
    /// get there: (x, z, surface in half blocks). Walked once per site, since several tests read it.</summary>
    private static Dictionary<(int X, int Z, int S), int> BuildWalk(VolcanoSite site)
    {
        var start = (site.Deep.AxisX + WorldGenerationConfig.VolcanoThroatRadius - 3, site.Deep.AxisZ,
            2 * (VolcanoShaft.ThroatTop(site) + 1));
        Assert.True(Stands(site, start.Item1, start.Item2, start.Item3), "the crater floor is no floor");
        var seen = new Dictionary<(int X, int Z, int S), int> { [start] = 0 };
        var queue = new Queue<(int X, int Z, int S)>();
        queue.Enqueue(start);
        var reach = VolcanoShape.DeepReach;
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var nx = at.X + dx;
                var nz = at.Z + dz;
                if (Math.Abs(nx - site.Deep.AxisX) > reach || Math.Abs(nz - site.Deep.AxisZ) > reach) continue;
                for (var ns = at.S - 1; ns <= at.S + 1; ns++)
                {
                    if (seen.ContainsKey((nx, nz, ns)) || !Stands(site, nx, nz, ns)) continue;
                    seen[(nx, nz, ns)] = seen[at] + 1;
                    queue.Enqueue((nx, nz, ns));
                }
            }
        }
        return seen;
    }

    private static readonly Lazy<Dictionary<(int X, int Z, int S), int>>[] Walks =
        Sites.Select(site => new Lazy<Dictionary<(int X, int Z, int S), int>>(() => BuildWalk(site))).ToArray();

    // Whether a walk stands beside a cell at its feet's level
    private static bool Beside(Dictionary<(int X, int Z, int S), int> walk, int x, int y, int z) =>
        walk.Keys.Any(p => (p.S + 1) >> 1 == y && Math.Abs(p.X - x) + Math.Abs(p.Z - z) == 1);

    // The standing place on the arena's gallery where the gate's tunnel opens into the chamber
    private static (int X, int Z, int S) GateLanding(VolcanoSite site)
    {
        var (fx, fz) = VolcanoLayout.Forward(site);
        const int along = WorldGenerationConfig.VolcanoChamberRadius - 2;
        return (site.Deep.AxisX + fx * along, site.Deep.AxisZ + fz * along, 2 * VolcanoArena.DeckLevel);
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheWayDownWalksFromTheCraterToTheArenaPastEveryChestPostAndWaystoneInUnderNinetySeconds(int which)
    {
        var site = Sites[which];
        var walk = Walks[which].Value;
        Assert.Contains(walk.Keys, p => VolcanoArena.ZoneAt(site, p.X - site.Deep.AxisX, p.Z - site.Deep.AxisZ)
            == VolcanoArenaZone.Core);
        foreach (var (cx, cy, cz, _) in VolcanoRooms.Chests(site))
            Assert.True(Beside(walk, cx, cy, cz), $"the chest at {cx},{cy},{cz} is out of reach");
        var (ax, ay, az) = VolcanoArena.ChestCellOf(site);
        Assert.True(Beside(walk, ax, ay, az), "the arena's chest is out of reach");
        foreach (var (wx, wy, wz) in VolcanoShaft.WaystoneCells(site))
            Assert.True(Beside(walk, wx, wy, wz), $"the waystone at {wx},{wy},{wz} is out of reach");
        for (var floor = 0; floor < VolcanoRooms.Floors; floor++)
            foreach (var (px, py, pz, _) in VolcanoRooms.Posts(site, floor))
                Assert.True(walk.ContainsKey((px, pz, 2 * py)), $"the post at {px},{py},{pz} is no reachable floor");

        // The plain walk to the arena's gate, at the player's walking speed
        var steps = walk[GateLanding(site)];
        var drop = VolcanoShaft.ThroatTop(site) + 1 - VolcanoLayout.GateLevel;
        output.WriteLine($"site {which}: {drop} blocks down, {steps} steps, {steps / PlayerPhysics.BaseSpeed:F0} s");
        Assert.True(steps / PlayerPhysics.BaseSpeed <= 90f, $"{steps} steps to the arena");
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void EveryOpenCellIsSealedFromTheTerrainButTowardTheSkyAndNoLavaLiesBesideAir(int which)
    {
        var site = Sites[which];
        var reach = VolcanoShape.DeepReach + 1;
        var top = VolcanoShaft.ThroatTop(site);
        var sides = new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
        var lava = 0;
        for (var y = VolcanoShape.ChamberBottom; y <= top; y++)
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            var x = site.Deep.AxisX + dx;
            var z = site.Deep.AxisZ + dz;
            var cell = At(site, x, y, z);
            if (cell is VolcanoCell.None || Rock(cell)) continue;
            foreach (var (sx, sy, sz) in sides)
            {
                var beside = At(site, x + sx, y + sy, z + sz);
                // The formatted message is built only on a failure: this loop classifies millions of cells
                if (cell != VolcanoCell.Lava)
                {
                    if (beside == VolcanoCell.None && y + sy <= top) Assert.Fail($"{cell} at {x},{y},{z} opens on the terrain");
                    continue;
                }
                lava++;
                // Lava is held on every side and from below: only its surface meets air
                if (sy <= 0 && beside != VolcanoCell.Lava && !Rock(beside))
                    Assert.Fail($"lava at {x},{y},{z} runs out into {beside}");
            }
        }
        Assert.True(lava > 0);
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void EveryChestStandsFlooredFacingOpenFloorWithTiersNeverFallingAndOneGuaranteedHeart(int which)
    {
        var site = Sites[which];
        var chests = VolcanoRooms.Chests(site);
        Assert.True(chests.Count > 1);
        var faces = new[] { (0, -1), (0, 1), (-1, 0), (1, 0) };
        var lastTier = 0;
        var hearts = 0;
        var lastY = int.MaxValue / 2;
        foreach (var (x, y, z, state) in chests)
        {
            Assert.Equal(VolcanoCell.Chest, At(site, x, y, z));
            Assert.True(Rock(At(site, x, y - 1, z)), $"the chest at {x},{y},{z} has no full floor");
            Assert.Equal(state, VolcanoShaft.ChestStateAt(site, x, y, z));
            var (fx, fz) = faces[state & 3];
            Assert.Equal(VolcanoCell.Air, At(site, x + fx, y, z + fz));
            var tier = ChestProfile.TierOf(state);
            if (tier >= WorldGenerationConfig.VolcanoChestTiers)
            {
                hearts++;
                tier -= WorldGenerationConfig.VolcanoChestTiers;
            }
            // Top down: the depth tiers never fall back
            Assert.True(y <= lastY + 1 && tier >= lastTier && tier < WorldGenerationConfig.VolcanoChestTiers);
            lastTier = tier;
            lastY = y;
        }
        Assert.Equal(1, hearts);
        Assert.Equal(WorldGenerationConfig.VolcanoChestTiers - 1, lastTier);
        // The arena's own chest is of the deepest tier and never the heart
        var (ax, ay, az) = VolcanoArena.ChestCellOf(site);
        Assert.Equal(VolcanoCell.Chest, At(site, ax, ay, az));
        Assert.True(Rock(At(site, ax, ay - 1, az)));
        Assert.True(VolcanoShaft.InArena(site, ax, ay, az));
        var arena = VolcanoShaft.ChestStateAt(site, ax, ay, az);
        Assert.Equal(WorldGenerationConfig.VolcanoChestTiers - 1, ChestProfile.TierOf(arena));
        Assert.Equal(VolcanoLayout.FaceToward(site.Deep.AxisX - ax, site.Deep.AxisZ - az), arena & 3);
        // On the far side of the arena from the entrance
        var (ex, ez) = VolcanoLayout.Forward(site);
        Assert.True((ax - site.Deep.AxisX) * ex + (az - site.Deep.AxisZ) * ez < -WorldGenerationConfig.VolcanoArenaRadius / 2);
    }

    [Fact]
    public void DeepOwnedBoxesCoverEveryOwnedCellWithoutChangingSurfaceOnlySites()
    {
        var site = Sites[0];
        var reach = VolcanoShape.DeepReach;
        var (ax, az) = (site.Deep.AxisX, site.Deep.AxisZ);
        var mid = WorldGenerationConfig.VolcanoChamberCenterY;
        Assert.True(VolcanoShape.InDeepBox(site, ax + reach, mid, az, ax + reach, mid, az));
        Assert.False(VolcanoShape.InDeepBox(site, ax + reach + 1, mid, az, ax + reach + 3, mid, az));
        Assert.False(VolcanoShape.InDeepBox(site, ax, VolcanoShaft.Top(site) + 1, az, ax, site.Floor + 9, az));
        Assert.False(VolcanoShape.InDeepBox(site, ax, VolcanoShape.ChamberBottom - 9, az, ax, VolcanoShape.ChamberBottom - 1, az));
        Assert.False(VolcanoShape.InDeepBox(SurfaceOnly, -50, mid, -50, 50, mid, 50));
        Assert.Equal(VolcanoCell.None, VolcanoShape.Classify(SurfaceOnly, 0, mid, 0, SurfaceOnly.Floor));
        // Every cell the dungeon owns under the crater floor lies inside its box.
        for (var y = VolcanoShape.ChamberBottom - 2; y <= VolcanoShaft.Top(site); y++)
        for (var dx = -reach - 2; dx <= reach + 2; dx++)
        for (var dz = -reach - 2; dz <= reach + 2; dz++)
            if (y < VolcanoShaft.ThroatTop(site) - WorldGenerationConfig.VolcanoLiningThickness
                && At(site, ax + dx, y, az + dz) != VolcanoCell.None
                && !VolcanoShape.InDeepBox(site, ax + dx, y, az + dz, ax + dx, y, az + dz))
                Assert.Fail($"an owned cell outside the deep box at {dx},{y},{dz}");
    }
}
