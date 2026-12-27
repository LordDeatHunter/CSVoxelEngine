using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Uplands;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Uplands;

/// <summary>
/// The foot shelves' rules (<see cref="FootShelves"/>): absent on Legacy worlds and in the spawn clearing; only ever
/// raising the land, and the land itself where they do not; the same whatever order columns are asked in; far more common
/// by a craggy range than away from one; walked up by single steps from the grassy sides and walled on the other.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FootShelfTests
{
    private const int CellSpan = 70;

    private static void WithDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try { body(); }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static List<FootShelfSite> Sites()
    {
        var sites = new List<FootShelfSite>();
        for (var gx = -CellSpan; gx < CellSpan; gx++)
        for (var gz = -CellSpan; gz < CellSpan; gz++)
            if (FootShelves.SiteAt(gx, gz) is { Exists: true } site) sites.Add(site);
        Assert.NotEmpty(sites);
        return sites;
    }

    private static float LandAt(float x, float z) => TerrainGenerator.LandHeight(x, z, out _, out _, out _, out _);

    [Fact]
    public void ThereIsNoShelfOnLegacyOrInTheSpawnClearing()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            for (var x = -3000; x <= 3000; x += 41)
            for (var z = -3000; z <= 3000; z += 43)
                Assert.False(FootShelves.Sample(x, z).Exists);

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            const float clear = FootShelfConfig.SpawnClearRadius;
            for (var x = -clear; x <= clear; x += 5)
            for (var z = -clear; z <= clear; z += 5)
                if (x * x + z * z <= clear * clear) Assert.False(FootShelves.Sample(x, z).Exists);
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void AShelfOnlyRaisesTheLandAndIsTheLandItselfElsewhere()
    {
        WithDynamic(() =>
        {
            int raised = 0, kept = 0;
            foreach (var site in Sites().Take(80))
            for (var dx = -site.Reach; dx <= site.Reach; dx += 5f)
            for (var dz = -site.Reach; dz <= site.Reach; dz += 5f)
            {
                var land = TerrainGenerator.ShelfFreeLandHeight(site.X + dx, site.Z + dz);
                var applied = FootShelves.Apply(site.X + dx, site.Z + dz, land);
                if (FootShelves.Sample(site.X + dx, site.Z + dz).Raises(land))
                {
                    raised++;
                    Assert.True(applied > land);
                }
                else
                {
                    kept++;
                    Assert.Equal(BitConverter.SingleToInt32Bits(land), BitConverter.SingleToInt32Bits(applied));
                }
            }
            Assert.True(raised > 0 && kept > 0);
        });
    }

    [Fact]
    public void AShelfIsTheSameWhateverOrderItIsAskedIn()
    {
        WithDynamic(() =>
        {
            var columns = new List<(float X, float Z)>();
            foreach (var site in Sites().Take(60))
            for (var d = -30; d <= 30; d += 3)
                columns.Add((site.X + d, site.Z - 0.5f * d));
            var forward = columns.Select(c => FootShelves.Sample(c.X, c.Z)).ToList();
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var i = columns.Count - 1; i >= 0; i--)
                Assert.Equal(forward[i], FootShelves.Sample(columns[i].X, columns[i].Z));
        });
    }

    [Fact]
    public void ShelvesGatherAtTheFootOfTheCraggyRanges()
    {
        WithDynamic(() =>
        {
            int near = 0, nearCells = 0, far = 0, farCells = 0;
            const int cell = FootShelfConfig.CellBlocks;
            for (var gx = -CellSpan; gx < CellSpan; gx++)
            for (var gz = -CellSpan; gz < CellSpan; gz++)
            {
                var exists = FootShelves.SiteAt(gx, gz).Exists ? 1 : 0;
                if (CraggyRanges.IsNear((gx + 0.5f) * cell, (gz + 0.5f) * cell, FootShelfConfig.NearBlocks))
                    (near, nearCells) = (near + exists, nearCells + 1);
                else (far, farCells) = (far + exists, farCells + 1);
            }
            Assert.True(far > 0);
            Assert.True(near / (float)nearCells > 3f * far / farCells);
        });
    }

    [Fact]
    public void AShelfIsWalkedUpFromItsGrassySidesAndWalledOnTheOther()
    {
        WithDynamic(() =>
        {
            // Shelves alone on fairly level land, so the ground's own cliffs and a neighbor's wall have no say
            var sites = Sites();
            var alone = sites.Where(s => IsLevel(s)
                && sites.All(o => o == s || MathF.Abs(o.X - s.X) + MathF.Abs(o.Z - s.Z) > s.Reach + o.Reach)).ToList();
            Assert.NotEmpty(alone);
            foreach (var site in alone)
            {
                var grassy = site.WallAngle + MathF.PI;
                Assert.True(SteepestStep(site, grassy) <= 1, $"the grassy side at {site.X:F0} {site.Z:F0} is no stair");
                Assert.True(SteepestStep(site, site.WallAngle) > 1, $"the wall at {site.X:F0} {site.Z:F0} is a stair");
            }
        });
    }

    private static bool IsLevel(FootShelfSite site)
    {
        for (var k = 0; k < 24; k++)
        {
            var angle = k * MathF.Tau / 24;
            var before = TerrainGenerator.ShelfFreeLandHeight(site.X, site.Z);
            for (var r = 1; r <= (int)site.Reach; r++)
            {
                var land = TerrainGenerator.ShelfFreeLandHeight(site.X + MathF.Cos(angle) * r, site.Z + MathF.Sin(angle) * r);
                if (MathF.Abs(land - before) > 0.5f) return false;
                before = land;
            }
        }
        return true;
    }

    // The largest difference between neighboring blocks walking straight out from the middle past the shelf's foot
    private static int SteepestStep(FootShelfSite site, float angle)
    {
        var steepest = 0;
        var before = (int)LandAt(site.X, site.Z);
        for (var r = 1; r <= (int)site.Reach; r++)
        {
            var height = (int)LandAt(site.X + MathF.Cos(angle) * r, site.Z + MathF.Sin(angle) * r);
            steepest = Math.Max(steepest, Math.Abs(height - before));
            before = height;
        }
        return steepest;
    }
}
