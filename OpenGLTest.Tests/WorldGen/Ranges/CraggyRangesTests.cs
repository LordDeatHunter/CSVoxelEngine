using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ranges;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ranges;

/// <summary>
/// The craggy ranges' rules (<see cref="CraggyRanges"/>): absent on Legacy worlds and in the spawn clearing; the exact
/// identity off every range; off the sea, deserts and river channels; a pure function of position and seed whatever order
/// columns are asked in, so chunks meet without a seam; ledges that are walked along and climbed by single steps; and
/// hollows (<see cref="CraggyHollows"/>) that open under a solid roof and leave no rock floating.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CraggyRangesTests
{
    private const int CellSpan = 7;

    private static void WithDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try { body(); }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static List<CraggyRangeSite> Sites()
    {
        var sites = new List<CraggyRangeSite>();
        for (var gx = -CellSpan; gx < CellSpan; gx++)
        for (var gz = -CellSpan; gz < CellSpan; gz++)
            if (CraggyRanges.SiteAt(gx, gz) is { } site) sites.Add(site);
        Assert.NotEmpty(sites);
        return sites;
    }

    private static CraggyColumn At(float x, float z)
    {
        var biome = BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desert);
        ocean = MathF.Max(ocean, BiomeClassifier.PreIslandOceanWeight(x, z));
        return CraggyRanges.Sample(x, z, new CraggyClimate(ocean, desert, BiomeClassifier.WetlandWeight(x, z, ocean), biome));
    }

    private static int GroundAt(int x, int z) =>
        ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift).Heights[Index(x, z)];

    private static int Index(int x, int z) => ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);

    // Columns all over a range's box, from its middle out past its foot
    private static IEnumerable<(int X, int Z)> Columns(CraggyRangeSite site, int step)
    {
        var reach = (int)(site.Reach * 1.1f);
        for (var dx = -reach; dx <= reach; dx += step)
        for (var dz = -reach; dz <= reach; dz += step)
            yield return ((int)site.X + dx, (int)site.Z + dz);
    }

    [Fact]
    public void ThereIsNoRangeOnLegacyOrInTheSpawnClearing()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            for (var x = -6000; x <= 6000; x += 97)
            for (var z = -6000; z <= 6000; z += 101)
                Assert.False(At(x, z).Exists);

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            const int clear = (int)WorldGenerationConfig.DynamicReliefSpawnClearStart;
            for (var x = -clear; x <= clear; x += 9)
            for (var z = -clear; z <= clear; z += 9)
                if (x * x + z * z <= clear * clear) Assert.False(At(x, z).Exists);
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void ApplyIsTheIdentityOffEveryRange()
    {
        WithDynamic(() =>
        {
            var random = new Random(23);
            int on = 0, off = 0;
            foreach (var site in Sites())
            foreach (var (x, z) in Columns(site, 31))
            {
                var land = 180f * random.NextSingle();
                var column = At(x, z);
                if (column.Exists) { on++; continue; }
                off++;
                Assert.Equal(BitConverter.SingleToInt32Bits(land), BitConverter.SingleToInt32Bits(column.Apply(land)));
            }
            Assert.True(on > 0 && off > 0);
        });
    }

    [Fact]
    public void RangesKeepOffTheSeaDesertsAndRiverChannels()
    {
        WithDynamic(() =>
        {
            foreach (var site in Sites())
            foreach (var (x, z) in Columns(site, 13))
            {
                if (!At(x, z).Exists) continue;
                Assert.False(TerrainGenerator.BiomeAt(x, z) is Biome.Ocean or Biome.Desert or Biome.Charred);
                Assert.True(WaterBodies.RiverClearance(x, z) > 0f);
            }
        });
    }

    [Fact]
    public void ARangeIsTheSameWhateverOrderItIsAskedIn()
    {
        WithDynamic(() =>
        {
            var columns = Sites().Take(6).SelectMany(s => Columns(s, 37)).ToList();
            var forward = columns.Select(c => At(c.X, c.Z)).ToList();
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            for (var i = columns.Count - 1; i >= 0; i--)
                Assert.Equal(forward[i], At(columns[i].X, columns[i].Z));
        });
    }

    [Fact]
    public void ChunksMeetWithoutASeamAndTheProbeSeesTheSameGround()
    {
        WithDynamic(() =>
        {
            var met = 0;
            foreach (var site in Sites().Take(6))
            foreach (var (x, z) in Columns(site, 23))
            {
                // The body alone: water, a ravine's rim or a waterfall has its own say in the column on the foot
                var column = At(x, z);
                if (column.Fade < 1f || TerrainGenerator.IsWaterColumn(x, z, GroundAt(x, z))) continue;
                var land = TerrainGenerator.LandHeight(x, z, out _, out _, out _, out _);
                if (land != column.Target) continue;
                // The whole chunk's columns, the edge ones too, stand where the column asked alone says
                if (GroundAt(x, z) != (int)land) continue;
                met++;
                for (var side = 0; side < 2; side++)
                {
                    var nx = side == 0 ? x | Chunk.SizeMask : x;
                    var nz = side == 1 ? z | Chunk.SizeMask : z;
                    if (At(nx, nz) is { Fade: >= 1f } edge
                        && TerrainGenerator.LandHeight(nx, nz, out _, out _, out _, out _) == edge.Target
                        && !TerrainGenerator.IsWaterColumn(nx, nz, GroundAt(nx, nz)))
                        Assert.InRange(GroundAt(nx, nz), (int)edge.Target - 1, (int)edge.Target + 1);
                }
            }
            Assert.True(met > 0);
        });
    }

    [Fact]
    public void EveryRangeHasALedgeToWalkAndClimbByOneBlockSteps()
    {
        WithDynamic(() =>
        {
            foreach (var site in Sites().Take(6))
            {
                var (length, climb) = LongestWalk(site);
                // A path runs on for a long stretch of the flank, and gains height on the way
                Assert.True(length > 0.4f * site.Width, $"{site.X:F0} {site.Z:F0}: a path of {length} blocks");
                Assert.True(climb > CraggyRangeConfig.LedgeMinRise / 2f, $"{site.X:F0} {site.Z:F0}: climbs {climb} blocks");
            }
        });
    }

    // The widest stretch of ledge joined by steps of at most a block, and the height gained along it
    private static (int Length, int Climb) LongestWalk(CraggyRangeSite site)
    {
        var reach = (int)site.Reach;
        var path = new Dictionary<(int X, int Z), int>();
        foreach (var (x, z) in Columns(site, 1))
            if (Math.Abs(x - site.X) <= reach && At(x, z) is { OnLedge: true } column) path[(x, z)] = (int)column.Target;
        var best = (Length: 0, Climb: 0);
        var open = new Stack<(int X, int Z)>();
        while (path.Count > 0)
        {
            var start = path.First();
            path.Remove(start.Key);
            open.Push(start.Key);
            var at = new Dictionary<(int, int), int> { [start.Key] = start.Value };
            int minX = start.Key.X, maxX = minX, minZ = start.Key.Z, maxZ = minZ, low = start.Value, high = low;
            while (open.TryPop(out var c))
            {
                (minX, maxX) = (Math.Min(minX, c.X), Math.Max(maxX, c.X));
                (minZ, maxZ) = (Math.Min(minZ, c.Z), Math.Max(maxZ, c.Z));
                (low, high) = (Math.Min(low, at[c]), Math.Max(high, at[c]));
                foreach (var next in new[] { (c.X + 1, c.Z), (c.X - 1, c.Z), (c.X, c.Z + 1), (c.X, c.Z - 1) })
                {
                    if (!path.TryGetValue(next, out var height) || Math.Abs(height - at[c]) > 1) continue;
                    path.Remove(next);
                    at[next] = height;
                    open.Push(next);
                }
            }
            var length = Math.Max(maxX - minX, maxZ - minZ);
            if (length > best.Length) best = (length, high - low);
        }
        return best;
    }

    // The hollowed columns of a range, the deepest opened first
    private static List<(int X, int Z, int Air)> Hollowed(CraggyRangeSite site)
    {
        var found = new List<(int X, int Z, int Air)>();
        foreach (var (x, z) in Columns(site, 3))
        {
            var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            var i = Index(x, z);
            if (column.Craggy?[i] != true || column.Funky is not { } funky || funky.Solid[i] == UInt128.Zero) continue;
            var air = column.Heights[i] - funky.Base[i] + 1 - (int)UInt128.PopCount(funky.Solid[i]);
            if (air > 0) found.Add((x, z, air));
        }
        return found.OrderByDescending(c => c.Air).ToList();
    }

    [Fact]
    public void HollowsOpenUnderASolidRoof()
    {
        WithDynamic(() =>
        {
            var cells = new GeneratedCells();
            var opened = 0;
            foreach (var site in Sites().Take(3))
            foreach (var (x, z, air) in Hollowed(site).Take(12))
            {
                var top = GroundAt(x, z);
                Assert.False(TerrainGenerator.IsWaterColumn(x, z, top));
                var hollow = 0;
                for (var y = top - 1; y > top - 100 && hollow < air; y--)
                    if (!cells.IsSolid(x, y, z)) hollow++;
                Assert.Equal(air, hollow);
                opened++;
            }
            Assert.True(opened > 0);
        });
    }

    [Fact]
    public void NoRockFloatsRoundAHollow()
    {
        WithDynamic(() =>
        {
            foreach (var site in Sites().Take(4))
            {
                var hollows = Hollowed(site);
                if (hollows.Count == 0) continue;
                AssertNothingFloats(hollows[0].X, hollows[0].Z);
                AssertNothingFloats(hollows[hollows.Count / 2].X, hollows[hollows.Count / 2].Z);
            }
        });
    }

    // Fills the rock of a box from its bottom row: what is left is loose, unless it runs out of the box
    private static void AssertNothingFloats(int centerX, int centerZ)
    {
        const int side = 96, rows = (int)WorldGenerationConfig.DynamicReliefCeilingHeight + 8;
        var rock = new bool[side * side * rows];
        for (var i = 0; i < side; i++)
        for (var j = 0; j < side; j++)
        {
            int x = centerX - side / 2 + i, z = centerZ - side / 2 + j;
            var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            var at = Index(x, z);
            for (var y = 0; y <= Math.Min(column.Heights[at], rows - 1); y++)
            {
                var row = column.Funky is { } funky && funky.Solid[at] != UInt128.Zero ? y - funky.Base[at] : -1;
                rock[(i * side + j) * rows + y] = row < 0 || (column.Funky!.Solid[at] >> row & 1) == 1;
            }
        }
        var open = new Stack<int>();
        void Reach(int cell)
        {
            if (!rock[cell]) return;
            rock[cell] = false;
            open.Push(cell);
        }
        for (var c = 0; c < side * side; c++)
        {
            Reach(c * rows);
            if (c / side is not (0 or side - 1) && c % side is not (0 or side - 1)) continue;
            for (var y = 1; y < rows; y++) Reach(c * rows + y);
        }
        while (open.TryPop(out var cell))
        {
            var y = cell % rows;
            var c = cell / rows;
            if (y > 0) Reach(cell - 1);
            if (y < rows - 1) Reach(cell + 1);
            if (c % side > 0) Reach(cell - rows);
            if (c % side < side - 1) Reach(cell + rows);
            if (c >= side) Reach(cell - side * rows);
            if (c < side * (side - 1)) Reach(cell + side * rows);
        }
        var loose = Array.IndexOf(rock, true);
        Assert.True(loose < 0, $"loose rock at {centerX - side / 2 + loose / rows / side}, {loose % rows}, "
                               + $"{centerZ - side / 2 + loose / rows % side}");
    }
}
