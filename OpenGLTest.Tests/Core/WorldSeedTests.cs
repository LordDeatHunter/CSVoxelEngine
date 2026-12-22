using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Core;

/// <summary>
/// The re-seedable worldgen: <see cref="WorldSeed.Apply"/> rebuilds every static noise from the new
/// seed, clears the worldgen caches, a swap and a swap back reproduce the original terrain, and a
/// live world refuses the swap.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public class WorldSeedTests
{
    public WorldSeedTests() => TestContent.EnsureLoaded();

    private static readonly FieldInfo NoiseSeedField =
        typeof(FastNoiseLite).GetField("mSeed", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("FastNoiseLite no longer has an mSeed field");

    private static List<FieldInfo> StaticNoiseFields() =>
        typeof(WorldSeed).Assembly.GetTypes()
            .SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public
                                         | BindingFlags.DeclaredOnly))
            .Where(f => f.FieldType == typeof(FastNoiseLite))
            .ToList();

    private static int SeedOf(FieldInfo field) => (int)NoiseSeedField.GetValue(field.GetValue(null))!;

    [Fact]
    public void EveryStaticNoiseFollowsTheSeed()
    {
        var fields = StaticNoiseFields();
        Assert.NotEmpty(fields);
        Assert.All(fields, f => Assert.False(f.IsInitOnly, $"{f.DeclaringType!.Name}.{f.Name} is readonly"));

        try
        {
            // A profile may leave a noise it never reads unbuilt (null); every noise it builds follows the seed.
            foreach (var profile in new[] { WorldGenProfile.Legacy, WorldGenProfile.Dynamic })
            {
                WorldSeed.Apply(WorldSeed.Default, profile);
                var built = fields.Where(f => f.GetValue(null) != null).ToList();
                Assert.NotEmpty(built);
                var before = built.ToDictionary(f => f, SeedOf);
                WorldSeed.Apply(WorldSeed.Default + 101, profile);
                foreach (var field in built)
                    Assert.True(unchecked(SeedOf(field) - before[field]) == 101,
                        $"{profile} {field.DeclaringType!.Name}.{field.Name} did not follow the seed");
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void ApplyChangesUncachedTerrainAndApplyBackRestoresIt()
    {
        try
        {
            var a = TerrainGenerator.Compute(3, -2);
            WorldSeed.Apply(WorldSeed.Default ^ 0x5A5A);
            var b = TerrainGenerator.Compute(3, -2);
            WorldSeed.Apply(WorldSeed.Default);
            var c = TerrainGenerator.Compute(3, -2);

            Assert.False(b.Heights.SequenceEqual(a.Heights), "a different seed must change the terrain");
            Assert.True(c.Heights.SequenceEqual(a.Heights));
            Assert.True(c.Bed.SequenceEqual(a.Bed));
            Assert.True(c.WaterLevel.SequenceEqual(a.WaterLevel));
            Assert.True(c.DirtDepth.SequenceEqual(a.DirtDepth));
            Assert.True(c.Biomes.SequenceEqual(a.Biomes));
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void ApplyIsRefusedWhileAWorldIsLive()
    {
        WorldSeed.BeginWorld();
        try
        {
            Assert.Throws<InvalidOperationException>(() => WorldSeed.Apply(WorldSeed.Default + 1));
            Assert.Equal(WorldSeed.Default, WorldSeed.Value);
        }
        finally
        {
            WorldSeed.EndWorld();
        }
    }

    [Fact]
    public void ApplyRoundTripReproducesCachedColumnData()
    {
        (int X, int Z)[] columns = [(0, 0), (-7, 3), (40, -40)];
        try
        {
            var a = columns.Select(c => ColumnCache.Get(c.X, c.Z)).ToArray();
            var surface = new Vector3(0, SurfaceChunkY(), 0);
            var blocksBefore = BlocksOf(new Chunk(null!, surface, generateBlockData: true));

            WorldSeed.Apply(WorldSeed.Default + 7);
            var b = columns.Select(c => ColumnCache.Get(c.X, c.Z)).ToArray();
            for (var i = 0; i < columns.Length; i++)
                Assert.False(ReferenceEquals(a[i], b[i]), $"column {columns[i]} was served from the old seed's cache");
            Assert.Contains(Enumerable.Range(0, columns.Length), i => !b[i].Heights.SequenceEqual(a[i].Heights));

            WorldSeed.Apply(WorldSeed.Default);
            var c = columns.Select(col => ColumnCache.Get(col.X, col.Z)).ToArray();
            for (var i = 0; i < columns.Length; i++)
            {
                Assert.False(ReferenceEquals(a[i], c[i]), $"column {columns[i]} survived two cache clears");
                Assert.True(c[i].Heights.SequenceEqual(a[i].Heights));
                Assert.True(c[i].Bed.SequenceEqual(a[i].Bed));
                Assert.True(c[i].WaterLevel.SequenceEqual(a[i].WaterLevel));
                Assert.True(c[i].DirtDepth.SequenceEqual(a[i].DirtDepth));
                Assert.True(c[i].Biomes.SequenceEqual(a[i].Biomes));
            }

            var blocksAfter = BlocksOf(new Chunk(null!, surface, generateBlockData: true));
            Assert.True(blocksAfter.SequenceEqual(blocksBefore), "the surface chunk did not regenerate identically");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void ProfileSelectionResetsCachedColumnsEvenForTheSameSeed()
    {
        Assert.False(WorldSeed.WorldIsLive);
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            var first = ColumnCache.Get(27, 51);
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            var repeated = ColumnCache.Get(27, 51);
            Assert.NotSame(first, repeated);
            Assert.Equal(first.Heights, repeated.Heights);

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var dynamic = ColumnCache.Get(27, 51);
            Assert.NotSame(repeated, dynamic);
            Assert.Equal(WorldGenProfile.Dynamic, WorldSeed.Profile);

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var repeatedDynamic = ColumnCache.Get(27, 51);
            Assert.NotSame(dynamic, repeatedDynamic);
            Assert.Equal(dynamic.Heights, repeatedDynamic.Heights);

            WorldSeed.BeginWorld();
            try
            {
                Assert.Throws<InvalidOperationException>(() =>
                    WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy));
                Assert.Same(repeatedDynamic, ColumnCache.Get(27, 51));
                Assert.Equal(WorldGenProfile.Dynamic, WorldSeed.Profile);
            }
            finally
            {
                WorldSeed.EndWorld();
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        Assert.Equal(WorldGenProfile.Legacy, WorldSeed.Profile);
    }

    private static int SurfaceChunkY()
    {
        var max = 0;
        foreach (var h in ColumnCache.GetHeights(0, 0))
            if (h > max) max = h;
        return max >> Chunk.SizeShift;
    }

    private static ushort[] BlocksOf(Chunk chunk)
    {
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var i = 0;
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
            blocks[i++] = chunk.GetLocalBlock(x, y, z);
        return blocks;
    }
}
