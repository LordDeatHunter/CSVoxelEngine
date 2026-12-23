using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Volcanoes;

/// <summary>Integer-only rules of the volcano dungeon's shaft, ramp, railing, waystone room, cave mini-dungeons and
/// chamber arena; no seed, registry or column is initialized.</summary>
public sealed class VolcanoDeepShapeTests
{
    private static readonly VolcanoSite Deep = new(true, 0f, 0f, 100f, 40f, 120, 100f,
        new VolcanoDeep(true, 0, 0));
    private static readonly VolcanoSite SurfaceOnly = Deep with { Deep = default };
    private static readonly VolcanoSite Offset = Deep with { X = -0.25f, Z = -0.75f, Floor = 147,
        Deep = new VolcanoDeep(true, -1, -1) };

    private static VolcanoCell At(VolcanoSite site, int x, int y, int z) =>
        VolcanoShape.Classify(site, x, y, z, VolcanoShape.CraterFloorAt(site, x, z));

    /// <summary>Whether a body can stand in or pass through a cell: owned air, or the open sky over the crater
    /// floor (unowned cells there are the cone's air).</summary>
    private static bool Open(VolcanoSite site, int x, int y, int z)
    {
        var cell = At(site, x, y, z);
        return cell == VolcanoCell.Air || (cell == VolcanoCell.None && y > VolcanoShape.CraterFloorAt(site, x, z));
    }

    // A cell a body stands on: rock, a magma stud or a slab (the railing is not a floor)
    private static bool Solid(VolcanoSite site, int x, int y, int z) =>
        At(site, x, y, z) is VolcanoCell.Lining or VolcanoCell.Magma or VolcanoCell.Slab;

    private static bool Rock(VolcanoCell cell) => cell is VolcanoCell.Lining or VolcanoCell.Magma;

    /// <summary>The standing surface of a column near <paramref name="near2"/>, both in half blocks: the top of the
    /// highest floor within a few blocks that has two open cells over it.</summary>
    private static bool TryStand(VolcanoSite site, int x, int z, int near2, out int surface2)
    {
        var center = near2 >> 1;
        for (var y = center + 2; y >= center - 3; y--)
        {
            if (!Solid(site, x, y, z) || !Open(site, x, y + 1, z) || !Open(site, x, y + 2, z)) continue;
            surface2 = 2 * y + (At(site, x, y, z) == VolcanoCell.Slab ? 1 : 2);
            return true;
        }
        surface2 = 0;
        return false;
    }

    [Fact]
    public void NoLavaLiesAboveTheChamberAndTheShaftIsOpenFromTheCraterFloorToTheChamber()
    {
        foreach (var site in new[] { Deep, Offset })
        {
            for (var x = -45; x <= 45; x++)
            for (var z = -45; z <= 45; z++)
            {
                // Above the chamber and the throat; the message is formatted only on a failure, since this loop
                // classifies over a million cells
                var craterFloor = VolcanoShape.CraterFloorAt(site, x, z);
                for (var y = Math.Max(VolcanoShape.ChamberTop, VolcanoShaft.ThroatTop(site)) + 1; y <= site.Floor; y++)
                    if (VolcanoShape.Classify(site, x, y, z, craterFloor) is VolcanoCell.Lava or VolcanoCell.Magma)
                        Assert.Fail($"lava or magma on the crater at {x},{y},{z}");
            }
            // Open all the way down to the platform's lava opening on the axis
            for (var y = WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1; y <= site.Floor; y++)
                Assert.True(Open(site, site.Deep.AxisX, y, site.Deep.AxisZ), $"axis closed at {y}");
            Assert.Equal(VolcanoCell.Lava, At(site, site.Deep.AxisX, WorldGenerationConfig.VolcanoChamberLavaSurfaceY,
                site.Deep.AxisZ));
        }
        for (var y = VolcanoShape.ChamberBottom; y <= SurfaceOnly.Floor; y++)
            Assert.NotEqual(VolcanoCell.Lava, At(SurfaceOnly, 0, y, 0));
    }

    /// <summary>Whether a body can stand on surface <paramref name="surface2"/> (half blocks) of a column: a full block or
    /// a slab right under it and two open cells over it.</summary>
    private static bool Stands(VolcanoSite site, int x, int z, int surface2)
    {
        var feet = (surface2 + 1) >> 1;
        var under = At(site, x, feet - 1, z);
        var floored = (surface2 & 1) == 0 ? Rock(under) : under == VolcanoCell.Slab;
        return floored && Open(site, x, feet, z) && Open(site, x, feet + 1, z);
    }

    /// <summary>Every standing place a body reaches from the ramp's top step walking one column at a time and rising or
    /// falling at most half a block per step (no jumps, no drops): (x, z, surface in half blocks). Walked once per
    /// site (<see cref="Walks"/>), since it is a pure function of the site and several tests read it.</summary>
    private static HashSet<(int X, int Z, int S)> BuildWalk(VolcanoSite site)
    {
        var start = (site.Deep.AxisX + 18, site.Deep.AxisZ, 2 * (VolcanoShaft.ThroatTop(site) + 1));
        Assert.True(Stands(site, start.Item1, start.Item2, start.Item3), "the ramp's top step is no floor");
        var seen = new HashSet<(int X, int Z, int S)> { start };
        var queue = new Queue<(int X, int Z, int S)>();
        queue.Enqueue(start);
        var reach = VolcanoShaft.Reach;
        while (queue.Count > 0)
        {
            var (x, z, s) = queue.Dequeue();
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var nx = x + dx;
                var nz = z + dz;
                if (Math.Abs(nx - site.Deep.AxisX) > reach || Math.Abs(nz - site.Deep.AxisZ) > reach) continue;
                for (var ns = s - 1; ns <= s + 1; ns++)
                {
                    if (seen.Contains((nx, nz, ns)) || !Stands(site, nx, nz, ns)) continue;
                    seen.Add((nx, nz, ns));
                    queue.Enqueue((nx, nz, ns));
                }
            }
        }
        return seen;
    }

    // The walks of Deep (0) and Offset (1), the sites the theories pick by index
    private static readonly Lazy<HashSet<(int X, int Z, int S)>>[] Walks =
        [new(() => BuildWalk(Deep)), new(() => BuildWalk(Offset))];

    // Whether a walk stands beside (or on top of the floor under) a cell at its feet's level
    private static bool Beside(HashSet<(int X, int Z, int S)> walk, int x, int y, int z) =>
        walk.Any(p => (p.S + 1) >> 1 == y && Math.Abs(p.X - x) + Math.Abs(p.Z - z) == 1);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheRampWalksHalfABlockAtATimeThroughEveryDungeonToTheArenaReachingEveryChestAndTheWaystone(int which)
    {
        var site = which == 0 ? Deep : Offset;
        var walk = Walks[which].Value;
        Assert.Contains(walk, p => VolcanoShaft.InArena(site, p.X, (p.S + 1) >> 1, p.Z));
        // The groove is blocked across every dungeon's span, so the walk only goes on through each passage
        var count = VolcanoDungeons.Count(site);
        Assert.True(count > 1);
        for (var index = 1; index <= count; index++)
        {
            var (entrance, exit) = VolcanoDungeons.Ends(site, index);
            var inside = walk.Count(p => VolcanoDungeons.InPassage(site, p.X, (p.S + 1) >> 1, p.Z)
                && (p.S <= VolcanoDungeons.Surface2(site, entrance) && p.S >= VolcanoDungeons.Surface2(site, exit)));
            Assert.True(inside > 0, $"the walk never entered dungeon {index}");
        }
        foreach (var (cx, cy, cz, _) in VolcanoDungeons.Chests(site))
            Assert.True(Beside(walk, cx, cy, cz), $"the chest at {cx},{cy},{cz} is out of reach");
        var (wx, wy, wz) = VolcanoShaft.WaystoneCell(site);
        Assert.True(Beside(walk, wx, wy, wz), "the waystone is out of reach");
    }

    [Fact]
    public void TheWaystoneRoomHoldsBothHalvesOfAWaystoneNearTheTop()
    {
        foreach (var site in new[] { Deep, Offset })
        {
            var (x, y, z) = VolcanoShaft.WaystoneCell(site);
            Assert.Equal(VolcanoCell.Waystone, At(site, x, y, z));
            Assert.Equal(VolcanoCell.WaystoneUpper, At(site, x, y + 1, z));
            Assert.True(Rock(At(site, x, y - 1, z)));
            // Within the ramp's first turn, above every dungeon
            Assert.True(y > VolcanoShaft.ThroatTop(site) - VolcanoShaft.Pitch);
            Assert.True(2 * y > VolcanoDungeons.Surface2(site, VolcanoDungeons.Ends(site, 1).Entrance));
        }
    }

    [Fact]
    public void TheRampsEdgeOverTheVoidIsRailedAndEveryRailingStandsOnRock()
    {
        var walls = 0;
        foreach (var site in new[] { Deep, Offset })
        for (var dx = -14; dx <= 14; dx++)
        for (var dz = -14; dz <= 14; dz++)
        {
            if (!VolcanoShaft.OnLip((long)dx * dx + (long)dz * dz)) continue;
            var x = site.Deep.AxisX + dx;
            var z = site.Deep.AxisZ + dz;
            // From over the platform, whose arms cross the lip ring, up to the throat
            for (var y = WorldGenerationConfig.VolcanoChamberLavaSurfaceY + WorldGenerationConfig.VolcanoArenaArmRise + 3;
                 y < VolcanoShaft.ThroatTop(site); y++)
            {
                var cell = At(site, x, y, z);
                var below = At(site, x, y - 1, z);
                if (cell == VolcanoCell.Wall)
                {
                    walls++;
                    Assert.True(Rock(below), $"a railing floats at {x},{y},{z}");
                }
                else if (Rock(below) && !Rock(cell))
                    Assert.Fail($"an unrailed ramp edge at {x},{y},{z}: {cell}");
            }
        }
        Assert.True(walls > 0);
    }

    [Fact]
    public void EveryDungeonChestStandsFlooredFacingTheAxisWithTiersFallingInDepthOrderAndOneGuaranteedHeart()
    {
        foreach (var site in new[] { Deep, Offset })
        {
            var chests = VolcanoDungeons.Chests(site);
            Assert.True(chests.Count > 1);
            var lastTier = 0;
            var hearts = 0;
            var lastY = int.MaxValue / 2;
            foreach (var (x, y, z, facing) in chests)
            {
                Assert.Equal(VolcanoCell.Chest, At(site, x, y, z));
                Assert.True(Rock(At(site, x, y - 1, z)), $"the chest at {x},{y},{z} has no full floor");
                Assert.True(VolcanoDungeons.InPassage(site, x, y + 1, z) || At(site, x, y + 1, z) == VolcanoCell.Air);
                var state = VolcanoShaft.ChestStateAt(site, x, y, z);
                Assert.Equal(facing, state & 3);
                Assert.Equal(VolcanoDungeons.Facing(site.Deep.AxisX - x, site.Deep.AxisZ - z), facing);
                var tier = ChestProfile.TierOf(state);
                if (tier >= WorldGenerationConfig.VolcanoChestTiers)
                {
                    hearts++;
                    tier -= WorldGenerationConfig.VolcanoChestTiers;
                }
                // Top down: no chest lies over the one before it, and the depth tiers never fall back
                Assert.True(y <= lastY + 2);
                Assert.True(tier >= lastTier && tier < WorldGenerationConfig.VolcanoChestTiers);
                lastTier = tier;
                lastY = y;
            }
            Assert.Equal(1, hearts);
            Assert.Equal(WorldGenerationConfig.VolcanoChestTiers - 1, lastTier);
        }
    }

    [Fact]
    public void EveryOwnedAirCellIsSealedFromTheTerrainButTowardTheSky()
    {
        var reach = VolcanoShaft.Reach + 1;
        var top = VolcanoShaft.ThroatTop(Deep);
        foreach (var y in new[] { top, top - 1, top - 9, 90, 61, 33, 0, -57, -120, -170,
                     VolcanoShape.ChamberTop, VolcanoShape.ChamberTop - 4, -200, -213 })
        for (var x = -reach; x <= reach; x++)
        for (var z = -reach; z <= reach; z++)
        {
            if (At(Deep, x, y, z) != VolcanoCell.Air) continue;
            foreach (var (dx, dy, dz) in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
            {
                if (y + dy > top) continue;
                Assert.NotEqual(VolcanoCell.None, At(Deep, x + dx, y + dy, z + dz));
            }
        }
        // Every dungeon, whose passages reach farthest out, is sealed too.
        for (var index = 1; index <= VolcanoDungeons.Count(Deep); index++)
        {
            var (entrance, exit) = VolcanoDungeons.Ends(Deep, index);
            var top2 = VolcanoDungeons.Surface2(Deep, entrance);
            var low2 = VolcanoDungeons.Surface2(Deep, exit);
            foreach (var y in new[] { top2 / 2, top2 / 2 + 3, (top2 + low2) / 4 + 1, low2 / 2, low2 / 2 + 2 })
            for (var x = -reach; x <= reach; x++)
            for (var z = -reach; z <= reach; z++)
            {
                if (At(Deep, x, y, z) != VolcanoCell.Air) continue;
                foreach (var (dx, dy, dz) in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
                    Assert.NotEqual(VolcanoCell.None, At(Deep, x + dx, y + dy, z + dz));
            }
        }
    }

    [Fact]
    public void TheLavaPoolIsSealed()
    {
        var surface = WorldGenerationConfig.VolcanoChamberLavaSurfaceY;
        var lava = 0;
        for (var x = -50; x <= 50; x++)
        for (var z = -50; z <= 50; z++)
        {
            for (var y = VolcanoShape.ChamberBottom; y <= surface; y++)
            {
                if (At(Deep, x, y, z) != VolcanoCell.Lava) continue;
                lava++;
                foreach (var (dx, dy, dz) in new[] { (1, 0, 0), (-1, 0, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
                    Assert.True(At(Deep, x + dx, y + dy, z + dz) is VolcanoCell.Lava or VolcanoCell.Lining);
            }
        }
        Assert.True(lava > 0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ThePlatformIsAnXOfOneThickArmsRisingOutwardOverTheLavaRoundASunkenRingAndItsOpening(int which)
    {
        var site = which == 0 ? Deep : Offset;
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
                Assert.True(At(site, x, surface, z) == VolcanoCell.Lava || floors > 0 || squared > 30 * 30,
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
            // The ledge's last steps come down over the landing arm: those columns carry the ledge too
            if (VolcanoShaft.InRampBand(squared)
                && Math.Abs(VolcanoShaft.Phase(dx, dz) - VolcanoArena.LandingU(site) % VolcanoShaft.Steps) <= 3) continue;
            armColumns++;
            var cell = At(site, x, surface, z);
            Assert.True(floors + (Rock(cell) ? 1 : 0) == 1, $"the platform is not one thick at {x},{z}");
            Assert.Equal(VolcanoCell.Lava, At(site, x, surface - 1, z));
        }
        Assert.True(armColumns > 0);
        // Going out along the landing arm the surface never falls, and the tip stands above the lava
        var walk = Walks[which].Value;
        var platform = walk.Where(p => VolcanoArena.Cell(site, p.X - site.Deep.AxisX, ((p.S + 1) >> 1) - 1,
            p.Z - site.Deep.AxisZ, (long)(p.X - site.Deep.AxisX) * (p.X - site.Deep.AxisX)
                + (long)(p.Z - site.Deep.AxisZ) * (p.Z - site.Deep.AxisZ)) != VolcanoCell.None).ToList();
        Assert.Contains(platform, p => p.S > 2 * (surface + 1));
        Assert.Contains(platform, p => VolcanoArena.InOpening(site, p.X, (p.S + 1) >> 1, p.Z)
            || Math.Abs(p.X - site.Deep.AxisX) + Math.Abs(p.Z - site.Deep.AxisZ) <= WorldGenerationConfig.VolcanoArenaRingRadius);
        foreach (var p in platform)
        {
            var r = Math.Sqrt((p.X - site.Deep.AxisX) * (p.X - site.Deep.AxisX) + (p.Z - site.Deep.AxisZ) * (p.Z - site.Deep.AxisZ));
            Assert.InRange(p.S, VolcanoArena.ArmSurface2(r - 3) - 1, VolcanoArena.ArmSurface2(r + 3) + 1);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheTopTurnRisesOutOfASlotInTheCraterFloorWithNoDropBesideItsTopStep(int which)
    {
        var site = which == 0 ? Deep : Offset;
        var top = VolcanoShaft.ThroatTop(site);
        var headroom = WorldGenerationConfig.VolcanoShaftHeadroom;
        var open = 0;
        for (var dx = -VolcanoShaft.ThroatRadius; dx <= VolcanoShaft.ThroatRadius; dx++)
        for (var dz = -VolcanoShaft.ThroatRadius; dz <= VolcanoShaft.ThroatRadius; dz++)
        {
            var squared = (long)dx * dx + (long)dz * dz;
            if (!VolcanoShaft.InRampBand(squared) || VolcanoShaft.OnLip(squared)) continue;
            var x = site.Deep.AxisX + dx;
            var z = site.Deep.AxisZ + dz;
            // How far the top turn has fallen under the crater floor's top cell here, in half blocks (the ramp starts
            // flush with the floor, a block over that cell)
            var fallen = VolcanoShaft.Phase(dx, dz) - 2;
            if (fallen < 2 * headroom)
            {
                // The slot the stairs come up through: open to the sky over the ramp
                if (At(site, x, top, z) == VolcanoCell.Air) open++;
                continue;
            }
            // Deeper than a headroom, the crater floor roofs it, flush, so the floor never drops away beside the top step
            Assert.True(Rock(At(site, x, top, z)), $"the crater floor is open over the deep top turn at {dx},{dz}");
        }
        Assert.True(open > 0, "the stairs never come up through the crater floor");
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
    [InlineData(0)]
    [InlineData(1)]
    public void EveryStepStoneIsAJumpFromTheArmsWithRoomToStandUnderTheLedge(int which)
    {
        var site = which == 0 ? Deep : Offset;
        Assert.NotEmpty(VolcanoArena.Stones(site));
        // Every standing column over the pool: the ring, the arms (their surface from the walk) and the stones
        var reached = new List<(int X, int Z, int Feet)>();
        var stones = new List<(int X, int Z, int Feet)>();
        var radius = VolcanoArena.PoolRadius;
        for (var dx = -radius; dx <= radius; dx++)
        for (var dz = -radius; dz <= radius; dz++)
        {
            if (TryStoneAt(site, dx, dz, out var feet))
            {
                stones.Add((dx, dz, feet));
                // Room to stand and jump: nothing, the ledge included, within a body and a jump over it
                for (var y = feet; y <= feet + 3; y++)
                    Assert.Equal(VolcanoCell.Air, At(site, site.Deep.AxisX + dx, y, site.Deep.AxisZ + dz));
                continue;
            }
            var x = site.Deep.AxisX + dx;
            var z = site.Deep.AxisZ + dz;
            var near2 = VolcanoArena.ArmSurface2(Math.Sqrt(dx * dx + dz * dz));
            if (VolcanoShaft.InArena(site, x, (near2 + 1) >> 1, z) && TryStand(site, x, z, near2, out var surface2))
                reached.Add((dx, dz, (surface2 + 1) >> 1));
        }
        // Hop from what is reached to any stone a jump away (under ~2.5 blocks of lava between, at most a block up)
        var left = new List<(int X, int Z, int Feet)>(stones);
        for (var hopped = true; hopped && left.Count > 0;)
        {
            hopped = false;
            for (var i = left.Count - 1; i >= 0; i--)
            {
                var stone = left[i];
                if (!reached.Any(r => (r.X - stone.X) * (r.X - stone.X) + (r.Z - stone.Z) * (r.Z - stone.Z) <= 3.6 * 3.6
                                      && stone.Feet - r.Feet <= 1)) continue;
                reached.Add(stone);
                left.RemoveAt(i);
                hopped = true;
            }
        }
        Assert.True(left.Count == 0, $"stones out of a jump's reach: {string.Join(" ", left)}");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void FootingDistanceMatchesTheStandingCells(int which)
    {
        var site = which == 0 ? Deep : Offset;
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

    [Fact]
    public void ThePlatformsChestStandsAtAnArmsTipFacingTheCenterAtTheDeepestTier()
    {
        foreach (var site in new[] { Deep, Offset })
        {
            var (cx, cy, cz) = VolcanoArena.ChestCellOf(site);
            Assert.Equal(VolcanoCell.Chest, At(site, cx, cy, cz));
            Assert.True(Rock(At(site, cx, cy - 1, cz)));
            Assert.True(VolcanoShaft.InArena(site, cx, cy, cz));
            var state = VolcanoShaft.ChestStateAt(site, cx, cy, cz);
            Assert.Equal(WorldGenerationConfig.VolcanoChestTiers - 1, ChestProfile.TierOf(state));
            Assert.Equal(VolcanoDungeons.Facing(site.Deep.AxisX - cx, site.Deep.AxisZ - cz), state & 3);
            Assert.True(Math.Abs(cx - site.Deep.AxisX) + Math.Abs(cz - site.Deep.AxisZ) > WorldGenerationConfig.VolcanoArenaRadius / 2);
        }
    }

    [Fact]
    public void DeepOwnedBoxesCoverTheShaftAndChamberWithoutChangingSurfaceOnlySites()
    {
        var reach = VolcanoShaft.Reach;
        Assert.True(VolcanoShape.InDeepBox(Deep, 48, -208, 0, 50, -208, 0));
        Assert.True(VolcanoShape.InDeepBox(Deep, reach, 0, 0, reach, 0, 0));
        Assert.False(VolcanoShape.InDeepBox(Deep, reach + 1, 0, 0, reach + 3, 0, 0));
        Assert.False(VolcanoShape.InDeepBox(Deep, 0, VolcanoShaft.ThroatTop(Deep) + 1, 0, 0, Deep.Floor + 9, 0));
        Assert.False(VolcanoShape.InDeepBox(Deep, 55, -208, 0, 56, -208, 0));
        Assert.False(VolcanoShape.InDeepBox(SurfaceOnly, -50, -208, -50, 50, -208, 50));
        Assert.Equal(VolcanoCell.None, VolcanoShape.Classify(SurfaceOnly, 0, -208, 0, 120));
        // Every cell the shaft owns lies inside its box.
        for (var x = -reach - 2; x <= reach + 2; x++)
        for (var z = -reach - 2; z <= reach + 2; z++)
        foreach (var y in new[] { 0, 50, 100 })
            if (At(Deep, x, y, z) != VolcanoCell.None)
                Assert.True(VolcanoShape.InDeepBox(Deep, x, y, z, x, y, z));
    }

    [Fact]
    public void DeepVolumeRespectsConfigRelations()
    {
        Assert.True(VolcanoShape.ChamberTop < WorldGenerationConfig.DynamicOceanFloorHeight
            - WorldGenerationConfig.DynamicTrenchDepth - WorldGenerationConfig.DynamicAbyssDepth);
        Assert.True(VolcanoShape.ChamberBottom > WorldGenerationConfig.CaveDeepTopY
            + WorldGenerationConfig.CaveDeepDriftBlocks);
        Assert.True(VolcanoShape.ChamberBottom > WorldGenerationConfig.BarrierTopY + 1);
        // The stamp's per-column filter is the crater disc or the chamber's reach: the whole shaft must fit inside the
        // latter, and the throat inside the smallest crater, so the funnel has room to slope
        Assert.True(VolcanoShaft.Reach < VolcanoShape.ChamberReach);
        Assert.True(VolcanoShaft.ThroatRadius + 4 < WorldGenerationConfig.VolcanoMinCraterRadius);
        Assert.True(VolcanoShape.ChamberReach + 2 + 11 < WorldGenerationConfig.VolcanoMinRadius);
        Assert.True(WorldGenerationConfig.VolcanoArenaRadius > WorldGenerationConfig.VolcanoShaftRampRadius);
        Assert.True(WorldGenerationConfig.VolcanoArenaRadius < WorldGenerationConfig.VolcanoChamberRadius - 4);
        Assert.True(WorldGenerationConfig.VolcanoShaftHeadroom + 2 < WorldGenerationConfig.VolcanoShaftPitch);
        Assert.True(WorldGenerationConfig.VolcanoChamberLavaSurfaceY >
            WorldGenerationConfig.VolcanoChamberCenterY - WorldGenerationConfig.VolcanoChamberHalfHeight + 1);
        Assert.True(WorldGenerationConfig.VolcanoChamberLavaSurfaceY
            < WorldGenerationConfig.VolcanoChamberCenterY);
    }
}
