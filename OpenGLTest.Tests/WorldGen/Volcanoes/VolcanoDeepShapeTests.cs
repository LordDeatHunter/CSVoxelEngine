using System;
using VoxelEngine.Content.Blocks;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Volcanoes;

/// <summary>Integer-only rules of the volcano dungeon's shaft, ramp, railing, alcoves and chamber arena; no seed,
/// registry or column is initialized.</summary>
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
            for (var y = VolcanoShape.ChamberTop + 1; y <= site.Floor; y++)
                Assert.True(At(site, x, y, z) is not (VolcanoCell.Lava or VolcanoCell.Magma)
                    || y <= VolcanoShaft.ThroatTop(site), $"lava or magma on the crater at {x},{y},{z}");
            // Open all the way down to the arena's heart, which stands on the axis over the disc
            for (var y = WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 2; y <= site.Floor; y++)
                Assert.True(Open(site, site.Deep.AxisX, y, site.Deep.AxisZ), $"axis closed at {y}");
            Assert.Equal(VolcanoCell.Heart, At(site, site.Deep.AxisX, WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1,
                site.Deep.AxisZ));
        }
        for (var y = VolcanoShape.ChamberBottom; y <= SurfaceOnly.Floor; y++)
            Assert.NotEqual(VolcanoCell.Lava, At(SurfaceOnly, 0, y, 0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheRampWalksFromTheThroatDownToTheArenaHalfABlockAtATime(int which)
    {
        var site = which == 0 ? Deep : Offset;
        const int radius = (WorldGenerationConfig.VolcanoShaftVoidRadius
            + WorldGenerationConfig.VolcanoShaftRampRadius) / 2;
        // The ramp starts flush with the funnel's bottom, on +X
        var surface2 = 2 * (VolcanoShaft.ThroatTop(site) + 1);
        var arena2 = 2 * (WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1);
        var turns = 0.0;
        var lastX = int.MinValue;
        var lastZ = int.MinValue;
        var x = 0;
        var z = 0;
        while (surface2 > arena2)
        {
            turns += 1.0 / 2048;
            Assert.True(turns < 64, $"the ramp never reached the arena (surface {surface2 / 2f})");
            var angle = turns * 2 * Math.PI;
            x = site.Deep.AxisX + (int)Math.Round(radius * Math.Cos(angle));
            z = site.Deep.AxisZ + (int)Math.Round(radius * Math.Sin(angle));
            if (x == lastX && z == lastZ) continue;
            lastX = x;
            lastZ = z;
            Assert.True(TryStand(site, x, z, surface2, out var next), $"no floor at {x},{z} near {surface2 / 2f}");
            Assert.True(Math.Abs(next - surface2) <= 1, $"a step of {(next - surface2) / 2f} at {x},{z}");
            surface2 = next;
        }
        Assert.True(VolcanoShaft.InArena(site, x, surface2 / 2, z));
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
            for (var y = WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 2; y < VolcanoShaft.ThroatTop(site); y++)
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
    public void EveryAlcoveHoldsAFlooredChestFacingTheRampItOpensOnto()
    {
        foreach (var site in new[] { Deep, Offset })
        {
            var count = VolcanoShaft.AlcoveCount(site);
            Assert.True(count > 1);
            var lastTier = 0;
            for (var index = 1; index <= count; index++)
            {
                var (x, floorY, z, facing) = VolcanoShaft.Alcove(site, index);
                Assert.Equal(VolcanoCell.Chest, At(site, x, floorY + 1, z));
                Assert.True(Solid(site, x, floorY, z), $"alcove {index}'s chest has no floor");
                var state = VolcanoShaft.ChestStateAt(site, x, floorY + 1, z);
                Assert.Equal(facing, state & 3);
                // The chests' depth tiers start at the top, never fall going down and reach the deepest tier
                var tier = ChestProfile.TierOf(state);
                Assert.True(tier >= lastTier && tier < WorldGenerationConfig.VolcanoChestTiers);
                if (index == 1) Assert.Equal(0, tier);
                if (index == count) Assert.Equal(WorldGenerationConfig.VolcanoChestTiers - 1, tier);
                lastTier = tier;
                Assert.True(floorY - 2 > VolcanoShape.ChamberTop);
                // Walk from the chest toward the axis along its facing onto the ramp's groove.
                var (fx, fz) = facing switch { 0 => (0, -1), 1 => (0, 1), 2 => (-1, 0), _ => (1, 0) };
                var cx = x;
                var cz = z;
                var level = floorY;
                for (var step = 0; step < WorldGenerationConfig.VolcanoAlcoveDepth + 4; step++)
                {
                    cx += fx;
                    cz += fz;
                    if (!Open(site, cx, level + 1, cz)) level++;
                    else if (!Solid(site, cx, level, cz)) level--;
                    Assert.True(Math.Abs(level - floorY) <= 2, $"alcove {index} drops away from its room");
                    Assert.True(Open(site, cx, level + 1, cz) && Open(site, cx, level + 2, cz));
                }
                var dx = (long)cx - site.Deep.AxisX;
                var dz = (long)cz - site.Deep.AxisZ;
                Assert.True(VolcanoShaft.InRampBand(dx * dx + dz * dz));
            }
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
        // Every alcove room, whose lining reaches farthest out, is sealed too.
        for (var index = 1; index <= VolcanoShaft.AlcoveCount(Deep); index++)
        {
            var (ax, floorY, az, _) = VolcanoShaft.Alcove(Deep, index);
            for (var x = ax - 3; x <= ax + 3; x++)
            for (var z = az - 3; z <= az + 3; z++)
            for (var y = floorY; y <= floorY + WorldGenerationConfig.VolcanoAlcoveHeight + 1; y++)
            {
                if (At(Deep, x, y, z) != VolcanoCell.Air) continue;
                foreach (var (dx, dy, dz) in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
                    Assert.NotEqual(VolcanoCell.None, At(Deep, x + dx, y + dy, z + dz));
            }
        }
    }

    [Fact]
    public void TheArenaStandsInASealedLavaPool()
    {
        var surface = WorldGenerationConfig.VolcanoChamberLavaSurfaceY;
        var lava = 0;
        for (var x = -50; x <= 50; x++)
        for (var z = -50; z <= 50; z++)
        {
            if (VolcanoShaft.InArena(Deep, x, surface + 1, z))
                Assert.Equal(VolcanoCell.Lining, At(Deep, x, surface, z));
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

    [Fact]
    public void TheArenaHoldsItsHeartAndADeepestTierChestFacingIt()
    {
        var heart = VolcanoShaft.HeartCell(Deep);
        Assert.Equal(VolcanoCell.Heart, At(Deep, heart.X, heart.Y, heart.Z));
        Assert.True(VolcanoShaft.InArena(Deep, heart.X + 3, heart.Y, heart.Z));
        var (cx, cy, cz) = VolcanoShaft.ArenaChestCell(Deep);
        Assert.Equal(VolcanoCell.Chest, At(Deep, cx, cy, cz));
        Assert.True(Solid(Deep, cx, cy - 1, cz));
        Assert.True(VolcanoShaft.InArena(Deep, cx, cy, cz));
        var state = VolcanoShaft.ChestStateAt(Deep, cx, cy, cz);
        Assert.Equal(WorldGenerationConfig.VolcanoChestTiers - 1, ChestProfile.TierOf(state));
        // Its front faces the heart: the face toward smaller X (west) for a chest on the +X edge
        Assert.True(cx > heart.X);
        Assert.Equal(2, state & 3);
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
