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
        or VolcanoCell.Paving or VolcanoCell.Basalt or VolcanoCell.Obsidian;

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

    // The entrance arm's tip: the standing place the gate's causeway meets
    private static (int X, int Z, int S) ArmTip(VolcanoSite site)
    {
        var (fx, fz) = VolcanoLayout.Forward(site);
        const int radius = WorldGenerationConfig.VolcanoArenaRadius;
        return (site.Deep.AxisX + fx * radius, site.Deep.AxisZ + fz * radius, VolcanoArena.ArmSurface2(radius));
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheWayDownWalksFromTheCraterToTheArenaPastEveryChestPostAndWaystoneInUnderNinetySeconds(int which)
    {
        var site = Sites[which];
        var walk = Walks[which].Value;
        Assert.Contains(walk.Keys, p => VolcanoArena.InOpening(site, p.X, ((p.S + 1) >> 1) - 1, p.Z)
            || Math.Abs(p.X - site.Deep.AxisX) + Math.Abs(p.Z - site.Deep.AxisZ) <= WorldGenerationConfig.VolcanoArenaRingRadius);
        foreach (var (cx, cy, cz, _) in VolcanoRooms.Chests(site))
            Assert.True(Beside(walk, cx, cy, cz), $"the chest at {cx},{cy},{cz} is out of reach");
        var (ax, ay, az) = VolcanoArena.ChestCellOf(site);
        Assert.True(Beside(walk, ax, ay, az), "the arena's chest is out of reach");
        foreach (var (wx, wy, wz) in VolcanoShaft.WaystoneCells(site))
            Assert.True(Beside(walk, wx, wy, wz), $"the waystone at {wx},{wy},{wz} is out of reach");
        for (var floor = 0; floor < VolcanoRooms.Floors; floor++)
            foreach (var (px, py, pz, _) in VolcanoRooms.Posts(site, floor))
                Assert.True(walk.ContainsKey((px, pz, 2 * py)), $"the post at {px},{py},{pz} is no reachable floor");

        // The plain walk to the arm's tip, at the player's walking speed
        var steps = walk[ArmTip(site)];
        var drop = VolcanoShaft.ThroatTop(site) + 1 - VolcanoLayout.GateLevel;
        output.WriteLine($"site {which}: {drop} blocks down, {steps} steps, {steps / PlayerPhysics.BaseSpeed:F0} s");
        Assert.True(steps / PlayerPhysics.BaseSpeed <= 90f, $"{steps} steps to the arena");
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheWayDownCrossesEveryHallAndBothStairwells(int which)
    {
        var site = Sites[which];
        var layout = VolcanoLayout.Of(site);
        var walk = Walks[which].Value;
        var tip = ArmTip(site);
        var toTip = walk[tip];
        foreach (var level in new[] { layout.GateHall, layout.Foundry, layout.Vault, layout.Gate })
        {
            // Every standing place on the story's floor, off the stairs, is reached before the arm's tip
            var onFloor = walk.Where(p => p.Key.S == 2 * level).ToList();
            Assert.True(onFloor.Count > 100, $"the story at {level} is hardly a floor");
            Assert.Contains(onFloor, p => p.Value < toTip);
        }
        // Each story lies under the one before it, the first under the throat
        Assert.True(layout.Top > layout.GateHall && layout.GateHall > layout.Foundry && layout.Foundry > layout.Vault
            && layout.Vault > layout.Gate);
        // The walk steps onto each hall at its balcony or its stairwell door in turn: the steps to reach a story's
        // posts never fall going down
        var last = 0;
        for (var floor = 0; floor < VolcanoRooms.Floors; floor++)
        {
            var nearest = VolcanoRooms.Posts(site, floor).Min(p => walk[(p.X, p.Z, 2 * p.Y)]);
            Assert.True(nearest > last, $"hall {floor} is reached before the one above it");
            last = nearest;
        }
        Assert.True(toTip > last);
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
    public void TheVoidIsOpenFromTheCraterFloorToTheLavaOpeningAndRailedOnEveryFloor(int which)
    {
        var site = Sites[which];
        for (var y = WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1; y <= site.Floor; y++)
            Assert.True(Open(site, site.Deep.AxisX, y, site.Deep.AxisZ), $"axis closed at {y}");
        Assert.Equal(VolcanoCell.Lava, At(site, site.Deep.AxisX, WorldGenerationConfig.VolcanoChamberLavaSurfaceY,
            site.Deep.AxisZ));
        // No standing place of the walk lies on the lip without a railing between it and the void: a body on the lip
        // would stand in the railing's own cell
        foreach (var (x, z, s) in Walks[which].Value.Keys)
        {
            var dx = (long)x - site.Deep.AxisX;
            var dz = (long)z - site.Deep.AxisZ;
            if (VolcanoShaft.OnLip(dx * dx + dz * dz) && (s + 1) >> 1 > VolcanoShape.ChamberTop)
                Assert.Fail($"the walk stands on the void's lip at {x},{z},{s}");
        }
        // And every floor of the lip that could be stood on carries one
        var walls = 0;
        for (var dx = -13; dx <= 13; dx++)
        for (var dz = -13; dz <= 13; dz++)
        {
            if (!VolcanoShaft.OnLip((long)dx * dx + (long)dz * dz)) continue;
            for (var y = VolcanoShape.ChamberTop + 2; y <= VolcanoShaft.ThroatTop(site) + 1; y++)
            {
                var cell = At(site, site.Deep.AxisX + dx, y, site.Deep.AxisZ + dz);
                var below = At(site, site.Deep.AxisX + dx, y - 1, site.Deep.AxisZ + dz);
                if (cell != VolcanoCell.Wall) continue;
                walls++;
                Assert.True(Rock(below) || below == VolcanoCell.Wall, $"a railing floats at {dx},{y},{dz}");
            }
        }
        Assert.True(walls > 0);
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
        // At the tip of the arm opposite the entrance
        var (ex, ez) = VolcanoLayout.Forward(site);
        Assert.True((ax - site.Deep.AxisX) * ex + (az - site.Deep.AxisZ) * ez < -WorldGenerationConfig.VolcanoArenaRadius / 2);
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void AWaystoneStandsInTheGateHallAndAnotherBeforeTheArenaAndNoGuardIsPostedBesideEither(int which)
    {
        var site = Sites[which];
        var layout = VolcanoLayout.Of(site);
        var stones = VolcanoShaft.WaystoneCells(site);
        Assert.Equal(2, stones.Count);
        foreach (var (x, y, z) in stones)
        {
            Assert.Equal(VolcanoCell.Waystone, At(site, x, y, z));
            Assert.Equal(VolcanoCell.WaystoneUpper, At(site, x, y + 1, z));
            Assert.True(Rock(At(site, x, y - 1, z)));
        }
        // One on the first floor under the crater, one level with the arena's gate
        Assert.Equal(layout.GateHall, stones[0].Y);
        Assert.Equal(VolcanoArena.ArmSurface2(WorldGenerationConfig.VolcanoArenaRadius), 2 * stones[1].Y);
        // The guards keep to their halls: none on the arena, none on the gate's level, none within a few blocks of a
        // waystone, and every post is a plain floor under a body's height of air
        for (var floor = 0; floor < VolcanoRooms.Floors; floor++)
        {
            var posts = VolcanoRooms.Posts(site, floor);
            Assert.NotEmpty(posts);
            foreach (var (px, py, pz, _) in posts)
            {
                Assert.Equal(VolcanoRooms.Level(layout, floor), py);
                Assert.False(VolcanoShaft.InArena(site, px, py, pz));
                Assert.True(Rock(At(site, px, py - 1, pz)));
                for (var up = 0; up < 3; up++) Assert.Equal(VolcanoCell.Air, At(site, px, py + up, pz));
                foreach (var (x, y, z) in stones)
                    Assert.True(y != py || Math.Abs(x - px) + Math.Abs(z - pz) > 8, "a guard is posted at a waystone");
            }
        }
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheGateOpensLevelWithAndInLineWithTheEntranceArmsTip(int which)
    {
        var site = Sites[which];
        var (fx, fz) = VolcanoLayout.Forward(site);
        var tip = ArmTip(site);
        var walk = Walks[which].Value;
        var (wx, _, wz) = VolcanoShaft.WaystoneCells(site)[1];
        var room = (wx - site.Deep.AxisX) * fx + (wz - site.Deep.AxisZ) * fz;
        Assert.True(room > WorldGenerationConfig.VolcanoChamberRadius, "the antechamber lies inside the chamber");
        // Straight out along the arm's line from its tip, level all the way through the wall into the antechamber
        for (var along = WorldGenerationConfig.VolcanoArenaRadius; along <= room; along++)
            Assert.True(walk.ContainsKey((site.Deep.AxisX + fx * along, site.Deep.AxisZ + fz * along, tip.S)),
                $"the way in breaks {along} blocks out");
        // The causeway is footing like the arm it continues
        var mid = (WorldGenerationConfig.VolcanoArenaRadius + WorldGenerationConfig.VolcanoChamberRadius) / 2;
        Assert.True(VolcanoArena.FootingDistance(site, fx * mid, fz * mid) < 0);
        Assert.True(VolcanoShaft.InArena(site, site.Deep.AxisX + fx * mid, (tip.S + 1) >> 1, site.Deep.AxisZ + fz * mid));
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void ThePlatformIsAnXOfOneThickArmsRisingOutwardOverTheLavaRoundASunkenRingAndItsOpening(int which)
    {
        var site = Sites[which];
        var surface = WorldGenerationConfig.VolcanoChamberLavaSurfaceY;
        var top = surface + WorldGenerationConfig.VolcanoArenaArmRise + 1;
        var armColumns = 0;
        for (var dx = -WorldGenerationConfig.VolcanoArenaRadius; dx <= WorldGenerationConfig.VolcanoArenaRadius; dx++)
        for (var dz = -WorldGenerationConfig.VolcanoArenaRadius; dz <= WorldGenerationConfig.VolcanoArenaRadius; dz++)
        {
            var x = site.Deep.AxisX + dx;
            var z = site.Deep.AxisZ + dz;
            var squared = dx * dx + dz * dz;
            if (squared <= WorldGenerationConfig.VolcanoArenaRingRadius * WorldGenerationConfig.VolcanoArenaRingRadius)
            {
                // The ring sunk into the lava's surface layer on a floor under it; its middle a lava opening
                var opening = squared <= WorldGenerationConfig.VolcanoArenaOpeningRadius * WorldGenerationConfig.VolcanoArenaOpeningRadius;
                Assert.Equal(opening ? VolcanoCell.Lava : VolcanoCell.Lining, At(site, x, surface, z));
                Assert.True(Rock(At(site, x, surface - 1, z)));
                Assert.Equal(VolcanoCell.Air, At(site, x, surface + 1, z));
                continue;
            }
            // Every other platform column holds exactly one floor cell, a block or a slab, with lava under it and none
            // of the platform reaching down into the pool
            var floors = 0;
            for (var y = surface + 1; y <= top; y++)
                if (At(site, x, y, z) is VolcanoCell.Lining or VolcanoCell.Slab) floors++;
            if (!VolcanoShaft.InArena(site, x, surface + 1, z))
            {
                Assert.True(At(site, x, surface, z) == VolcanoCell.Lava
                    || squared > WorldGenerationConfig.VolcanoArenaRadius * WorldGenerationConfig.VolcanoArenaRadius,
                    $"no lava under the open chamber at {x},{z}");
                continue;
            }
            // A stepping stone is a pillar out of the lava's surface layer up to its standing cell, lava under it
            if (TryStoneAt(site, dx, dz, out var feet))
            {
                for (var y = surface; y < feet; y++)
                    Assert.Equal(VolcanoCell.Lining, At(site, x, y, z));
                Assert.Equal(VolcanoCell.Air, At(site, x, feet, z));
                Assert.Equal(VolcanoCell.Lava, At(site, x, surface - 1, z));
                continue;
            }
            armColumns++;
            var cell = At(site, x, surface, z);
            Assert.True(floors + (Rock(cell) ? 1 : 0) == 1, $"the platform is not one thick at {x},{z}");
            Assert.Equal(VolcanoCell.Lava, At(site, x, surface - 1, z));
        }
        Assert.True(armColumns > 0);
        // Going out along an arm the surface never falls, and the tips stand above the lava
        var walk = Walks[which].Value;
        var platform = walk.Keys.Where(p => VolcanoShaft.InArena(site, p.X, (p.S + 1) >> 1, p.Z)).ToList();
        Assert.Contains(platform, p => p.S > 2 * (surface + 1));
        foreach (var p in platform)
        {
            var r = Math.Sqrt((p.X - site.Deep.AxisX) * (p.X - site.Deep.AxisX) + (p.Z - site.Deep.AxisZ) * (p.Z - site.Deep.AxisZ));
            Assert.InRange(p.S, VolcanoArena.ArmSurface2(r - 3) - 1, VolcanoArena.ArmSurface2(r + 3) + 1);
        }
    }

    // Whether an axis-relative column lies on a stepping stone, and the cell a body stands in on it
    private static bool TryStoneAt(VolcanoSite site, int dx, int dz, out int feet)
    {
        const double radius = WorldGenerationConfig.VolcanoArenaStoneRadius;
        foreach (var (x, z, stoneFeet) in VolcanoArena.Stones(site))
        {
            if ((dx - x) * (dx - x) + (dz - z) * (dz - z) > radius * radius) continue;
            feet = stoneFeet;
            return true;
        }
        feet = 0;
        return false;
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void EveryStepStoneIsAJumpFromTheArmsWithRoomToStand(int which)
    {
        var site = Sites[which];
        Assert.NotEmpty(VolcanoArena.Stones(site));
        var walk = Walks[which].Value;
        var reached = walk.Keys.Where(p => VolcanoShaft.InArena(site, p.X, (p.S + 1) >> 1, p.Z))
            .Select(p => (X: p.X - site.Deep.AxisX, Z: p.Z - site.Deep.AxisZ, Feet: (p.S + 1) >> 1)).ToList();
        var stones = new List<(int X, int Z, int Feet)>();
        var radius = VolcanoArena.PoolRadius;
        for (var dx = -radius; dx <= radius; dx++)
        for (var dz = -radius; dz <= radius; dz++)
        {
            if (!TryStoneAt(site, dx, dz, out var feet)) continue;
            stones.Add((dx, dz, feet));
            // Room to stand and jump: nothing within a body and a jump over it
            for (var y = feet; y <= feet + 3; y++)
                Assert.Equal(VolcanoCell.Air, At(site, site.Deep.AxisX + dx, y, site.Deep.AxisZ + dz));
        }
        // Hop from what is reached to any stone a jump away (under ~2.5 blocks of lava between, at most a block up)
        for (var hopped = true; hopped && stones.Count > 0;)
        {
            hopped = false;
            for (var i = stones.Count - 1; i >= 0; i--)
            {
                var stone = stones[i];
                if (!reached.Any(r => (r.X - stone.X) * (r.X - stone.X) + (r.Z - stone.Z) * (r.Z - stone.Z) <= 3.6 * 3.6
                                      && stone.Feet - r.Feet <= 1)) continue;
                reached.Add(stone);
                stones.RemoveAt(i);
                hopped = true;
            }
        }
        Assert.True(stones.Count == 0, $"stones out of a jump's reach: {string.Join(" ", stones)}");
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void FootingDistanceMatchesTheStandingCells(int which)
    {
        var site = Sites[which];
        var radius = VolcanoArena.PoolRadius;
        for (var dx = -radius; dx <= radius; dx += 3)
        for (var dz = -radius; dz <= radius; dz += 3)
        {
            var x = site.Deep.AxisX + dx;
            var z = site.Deep.AxisZ + dz;
            var on = VolcanoShaft.InArena(site, x, (VolcanoArena.ArmSurface2(Math.Sqrt(dx * dx + dz * dz)) + 1) >> 1, z)
                     || dx * dx + dz * dz <= WorldGenerationConfig.VolcanoArenaRingRadius * WorldGenerationConfig.VolcanoArenaRingRadius;
            var distance = VolcanoArena.FootingDistance(site, dx, dz);
            // A column well inside the footing reads as on it, one well off it as off it
            if (distance < -0.8) Assert.True(on, $"{dx},{dz} reads {distance} but stands on nothing");
            if (distance > 0.8) Assert.False(on, $"{dx},{dz} reads {distance} but is footing");
        }
    }

    [Theory]
    [MemberData(nameof(SiteIndexes))]
    public void TheCraterFloorIsWholeButForTheHoleAndTheSlotTheStairsComeUpThrough(int which)
    {
        var site = Sites[which];
        var top = VolcanoShaft.ThroatTop(site);
        var slot = 0;
        for (var dx = -WorldGenerationConfig.VolcanoThroatRadius; dx <= WorldGenerationConfig.VolcanoThroatRadius; dx++)
        for (var dz = -WorldGenerationConfig.VolcanoThroatRadius; dz <= WorldGenerationConfig.VolcanoThroatRadius; dz++)
        {
            var squared = dx * dx + dz * dz;
            const int flat = WorldGenerationConfig.VolcanoThroatRadius - 2;
            if (squared <= WorldGenerationConfig.VolcanoShaftVoidRadius * WorldGenerationConfig.VolcanoShaftVoidRadius
                || squared > flat * flat) continue;
            var cell = At(site, site.Deep.AxisX + dx, top, site.Deep.AxisZ + dz);
            if (Rock(cell)) continue;
            // An opening in the floor lies in the stair band and has the stair's own floor a headroom or less under it
            slot++;
            Assert.True(squared <= WorldGenerationConfig.VolcanoShaftStairRadius * WorldGenerationConfig.VolcanoShaftStairRadius);
            var floored = Enumerable.Range(1, WorldGenerationConfig.VolcanoShaftHeadroom + 1)
                .Any(down => At(site, site.Deep.AxisX + dx, top - down, site.Deep.AxisZ + dz)
                    is VolcanoCell.Lining or VolcanoCell.Magma or VolcanoCell.Slab);
            Assert.True(floored, $"the crater floor drops away at {dx},{dz}");
        }
        Assert.True(slot > 0, "the stairs never come up through the crater floor");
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

    [Fact]
    public void DeepVolumeRespectsConfigRelations()
    {
        Assert.True(VolcanoShape.ChamberBottom > WorldGenerationConfig.BarrierTopY + 1);
        // The stamp finds its site with one cone lookup from a chunk's center: the whole dungeon lies well inside the
        // smallest cone, and the throat inside the smallest crater, so the funnel has room to slope
        Assert.True(VolcanoShape.DeepReach + 2 + 11 < WorldGenerationConfig.VolcanoMinRadius / 2);
        Assert.True(VolcanoShaft.ThroatRadius + 4 < WorldGenerationConfig.VolcanoMinCraterRadius);
        Assert.True(WorldGenerationConfig.VolcanoShaftStairRadius + WorldGenerationConfig.VolcanoShaftLining
            < VolcanoShaft.ThroatRadius);
        Assert.True(WorldGenerationConfig.VolcanoArenaRadius < WorldGenerationConfig.VolcanoChamberRadius - 4);
        Assert.True(WorldGenerationConfig.VolcanoChamberLavaSurfaceY >
            WorldGenerationConfig.VolcanoChamberCenterY - WorldGenerationConfig.VolcanoChamberHalfHeight + 1);
        Assert.True(WorldGenerationConfig.VolcanoChamberLavaSurfaceY < WorldGenerationConfig.VolcanoChamberCenterY);
        // The vault's floor clears the chamber's roof, and the second helix runs from one balcony's edge to the next
        Assert.True(VolcanoLayout.VaultLevel - 1 - WorldGenerationConfig.VolcanoShaftLining > VolcanoShape.ChamberTop);
        Assert.Equal(VolcanoShaft.ArrivalStep - VolcanoShaft.DepartureStep, 2 * WorldGenerationConfig.VolcanoFoundryRise);
        Assert.Equal(0, WorldGenerationConfig.VolcanoVaultRise % WorldGenerationConfig.VolcanoStairwellLoopDrop);
        // Every legal summit leaves the first helix its least drop, and the descent stays a fraction of the mountain
        foreach (var site in Sites)
        {
            var layout = VolcanoLayout.Of(site);
            Assert.True(layout.Top + 1 - layout.GateHall >= WorldGenerationConfig.VolcanoHelixMinDrop);
            Assert.InRange(layout.Top + 1 - layout.Gate, 85, 135);
        }
    }
}
