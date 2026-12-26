using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Structures;

/// <summary>
/// The ruin rule of a conquered battle tower (<see cref="TowerRuin"/>, BT-8) over the whole box of a few tower shapes: it is a
/// pure function of the cell, nothing unbreakable survives, nothing outside the tower or on its apron is touched, the ruin is
/// far lower than the tower and empties every room above the ground floor's dressing, the ground floor's chests stay while every
/// higher chest goes, rubble that falls always rests on solid ground, and the ruin is made of its biome's stone.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TowerRuinTests
{
    public TowerRuinTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public static IEnumerable<object[]> Shapes()
    {
        yield return [WorldGenerationConfig.TowerMinRadius, WorldGenerationConfig.TowerMinFloors, 0];
        yield return [WorldGenerationConfig.TowerMaxRadius, WorldGenerationConfig.TowerMaxFloors, 3];
        yield return [(WorldGenerationConfig.TowerMinRadius + WorldGenerationConfig.TowerMaxRadius) / 2, 6, 1];
    }

    // Every cell of a site's box: the ruin result and the tower's own cell
    private sealed class Ruin
    {
        public required TowerSite Site;
        public required int[] Result;
        public required int[] Original;

        public int Index(int x, int y, int z) =>
            ((y - Site.BottomY) * (Site.MaxZ - Site.MinZ + 1) + (z - Site.MinZ)) * (Site.MaxX - Site.MinX + 1) + (x - Site.MinX);

        public IEnumerable<(int X, int Y, int Z)> Cells()
        {
            for (var y = Site.BottomY; y <= Site.TopY; y++)
            for (var z = Site.MinZ; z <= Site.MaxZ; z++)
            for (var x = Site.MinX; x <= Site.MaxX; x++)
                yield return (x, y, z);
        }

        // The block the cell holds after the collapse, or null where the tower writes nothing
        public ushort? After(int x, int y, int z)
        {
            var i = Index(x, y, z);
            if (Result[i] >= 0) return StructureCell.BlockOf(Result[i]);
            return Original[i] >= 0 ? StructureCell.BlockOf(Original[i]) : null;
        }
    }

    private static Ruin Evaluate(TowerSite site)
    {
        var size = (site.MaxX - site.MinX + 1) * (site.MaxZ - site.MinZ + 1) * (site.TopY - site.BottomY + 1);
        var ruin = new Ruin { Site = site, Result = new int[size], Original = new int[size] };
        foreach (var (x, y, z) in ruin.Cells())
        {
            var i = ruin.Index(x, y, z);
            ruin.Result[i] = TowerRuin.RuinAt(site, x, y, z, out ruin.Original[i]);
        }
        return ruin;
    }

    private static TowerRing RingOf(TowerSite s, int x, int z)
    {
        var step = TowerShell.StepOf(s, x - s.CenterX, z - s.CenterZ);
        return TowerShell.RingOf(s, x - s.CenterX, z - s.CenterZ, step);
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void ItIsPure(int radius, int floors, int turns)
    {
        var site = TowerSiteFixture.SiteOf(radius, floors, turns);
        var ruin = Evaluate(site);
        var cells = ruin.Cells().ToArray();
        new Random(1234).Shuffle(cells);
        foreach (var (x, y, z) in cells)
        {
            var i = ruin.Index(x, y, z);
            Assert.Equal(ruin.Result[i], TowerRuin.RuinAt(site, x, y, z, out var original));
            Assert.Equal(ruin.Original[i], original);
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void NoUnbreakableBlockSurvives(int radius, int floors, int turns)
    {
        var ruin = Evaluate(TowerSiteFixture.SiteOf(radius, floors, turns));
        var unbreakable = 0;
        foreach (var (x, y, z) in ruin.Cells())
        {
            var i = ruin.Index(x, y, z);
            if (ruin.Original[i] < 0 || !BlockType.IsUnbreakable(StructureCell.BlockOf(ruin.Original[i]))) continue;
            unbreakable++;
            Assert.True(ruin.Result[i] >= 0, $"unbreakable cell ({x}, {y}, {z}) kept");
            Assert.False(BlockType.IsUnbreakable(StructureCell.BlockOf(ruin.Result[i])));
        }
        Assert.True(unbreakable > 0);
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void CellsOutsideTheTowerAndTheApronAreKept(int radius, int floors, int turns)
    {
        var site = TowerSiteFixture.SiteOf(radius, floors, turns);
        var ruin = Evaluate(site);
        foreach (var (x, y, z) in ruin.Cells())
        {
            var i = ruin.Index(x, y, z);
            if (ruin.Original[i] < 0 || RingOf(site, x, z) == TowerRing.Apron)
                Assert.Equal(-1, ruin.Result[i]);
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void TheRuinIsLowerThanTheTower(int radius, int floors, int turns)
    {
        var site = TowerSiteFixture.SiteOf(radius, floors, turns);
        var ruin = Evaluate(site);
        foreach (var (x, y, z) in ruin.Cells())
        {
            if (ruin.After(x, y, z) is not { } after) continue;
            if (BlockType.IsSolid(after)) Assert.True(y < site.RoofY, $"solid ruin cell ({x}, {y}, {z}) at or over the roof");
            if (y > site.GroundY + 1 && RingOf(site, x, z) == TowerRing.Room)
                Assert.Equal(BlockType.Air, after);
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void FloorZeroDressingStaysAndHigherChestsAreRemoved(int radius, int floors, int turns)
    {
        var site = TowerSiteFixture.SiteOf(radius, floors, turns);
        foreach (var (x, y, z) in TowerGenerator.ChestCells(site, 0))
            Assert.Equal(-1, TowerRuin.RuinAt(site, x, y, z, out _));
        var higher = Enumerable.Range(1, site.Floors - 1).SelectMany(k => TowerGenerator.ChestCells(site, k))
            .Concat(TowerGenerator.AltarChestCells(site)).ToList();
        Assert.NotEmpty(higher);
        foreach (var (x, y, z) in higher)
            Assert.Equal(BlockType.Air, TowerRuin.RuinAt(site, x, y, z, out _));
    }

    [Theory]
    [InlineData(Biome.Desert)]
    [InlineData(Biome.Taiga)]
    [InlineData(Biome.Frozen)]
    [InlineData(Biome.Charred)]
    public void NoPlainStoneIsLeftOfATowerInABiomeWithRockOfItsOwn(Biome biome)
    {
        var plain = TowerRubble.For(Biome.Forest);
        ushort[] gray = [plain.Dressed, plain.Cobble, plain.Loose, plain.Slab, plain.Wall];
        var floors = StructureRegistry.Of(StructureKind.TowerFloor).Count;
        // Every floor template takes its turn on the ground floor, whose dressing stays
        for (var first = 0; first < floors; first++)
        {
            var site = TowerSiteFixture.SyntheticSite(StructureRegistry.Of(StructureKind.TowerFloor)[first],
                StructureRegistry.Of(StructureKind.TowerAltar)[0], first, biome);
            var ruin = Evaluate(site);
            var left = new HashSet<ushort>();
            foreach (var (x, y, z) in ruin.Cells())
                if (ruin.After(x, y, z) is { } after) left.Add(after);
            Assert.DoesNotContain(left, id => gray.Contains(id));
            Assert.Contains(site.Rubble.Dressed, left);
            Assert.Contains(site.Rubble.Cobble, left);
            Assert.Contains(site.Rubble.Loose, left);
            Assert.Contains(site.Rubble.Slab, left);
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void RubbleOnlyRestsOnSolidGround(int radius, int floors, int turns)
    {
        // The desert's, whose loose rubble falls like the plain one's
        var site = TowerSiteFixture.SiteOf(radius, floors, turns, Biome.Desert);
        var ruin = Evaluate(site);
        var piles = 0;
        foreach (var (x, y, z) in ruin.Cells())
        {
            var i = ruin.Index(x, y, z);
            if (ruin.Result[i] < 0) continue;
            var block = StructureCell.BlockOf(ruin.Result[i]);
            if (BlockType.IsSolid(block) && ruin.Original[i] >= 0 && !BlockType.IsSolid(StructureCell.BlockOf(ruin.Original[i])))
            {
                Assert.Equal(site.GroundY + 1, y);
                piles++;
            }
            if (!BlockType.IsFalling(block)) continue;
            Assert.True(y > site.BottomY);
            Assert.True(ruin.After(x, y - 1, z) is { } below && BlockType.IsSolid(below),
                $"falling rubble at ({x}, {y}, {z}) over a non-solid cell");
        }
        Assert.True(piles > 0);
    }
}
