using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>
/// Frozen samples of a Legacy world's sky, taken before the Dynamic worlds' islands got a generator of their own: every
/// island, landmass, plant, tree and ruin of an old world must stay exactly where and what it was, so an explored world
/// shows no cut island where its old chunks meet newly generated ones. The fixture names its own chunk columns (picked once
/// where the sky held land), one digest per column over the whole sky band.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class LegacySkyIdentityTests
{
    public LegacySkyIdentityTests() => TestContent.EnsureLoaded();

    private const string Fixture = "VoxelEngine.Tests.WorldGen.Sky.LegacySkyIdentity.csv";

    // Every sky chunk of the column bottom up, by block name (ids move with content) and state byte
    private static string ColumnDigest(int cx, int cz)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
            for (var cy = WorldGenerationConfig.SkyIslandBottomY >> Chunk.SizeShift; cy <= WorldGenerationConfig.SkyIslandTopY >> Chunk.SizeShift; cy++)
            {
                var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                var blocks = chunk.Storage.ToDense();
                for (var i = 0; i < blocks.Length; i++)
                {
                    writer.Write(blocks[i] == BlockType.Air ? "air" : BlockType.ById[blocks[i]]?.Name ?? "?");
                    writer.Write(chunk.StateArray?[i] ?? 0);
                }
            }

        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }

    [Fact]
    public void ALegacyWorldsSkyIsWhatItWas()
    {
        Assert.False(WorldSeed.WorldIsLive);
        try
        {
            using var resource = typeof(LegacySkyIdentityTests).Assembly.GetManifestResourceStream(Fixture);
            Assert.NotNull(resource);
            using var reader = new StreamReader(resource);
            var expected = new List<string>();
            var actual = new List<string>();
            int? applied = null;
            while (reader.ReadLine() is { Length: > 0 } row)
            {
                var parts = row.Split(',');
                int seed = int.Parse(parts[0]), cx = int.Parse(parts[1]), cz = int.Parse(parts[2]);
                if (applied != seed) WorldSeed.Apply(seed, WorldGenProfile.Legacy);
                applied = seed;
                expected.Add(row);
                actual.Add($"{seed},{cx},{cz},{ColumnDigest(cx, cz)}");
            }

            Assert.NotEmpty(expected);
            Assert.Equal(expected, actual);
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }
}
