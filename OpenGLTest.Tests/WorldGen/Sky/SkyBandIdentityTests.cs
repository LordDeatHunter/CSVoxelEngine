using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>
/// Frozen samples of the sky's first band (<see cref="WorldGenerationConfig.SkyIslandBottomY"/>..
/// <see cref="SkyIslandConfig.FirstStoreyTopY"/>) taken before the sky grew storeys above it: every island, landmass,
/// plant, tree and ruin a world held there before must stay exactly where and what it was, so an explored world shows
/// no cut island where its old chunks meet newly generated ones. The digests cover the band's cells only; the storeys
/// above write nothing in it. A Lost Garden brings its own land, so the columns one reaches are left out: every other
/// column must still be what it was, garden or not on the same landmass. The fixture names its own chunk columns (picked once where the band held land).
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyBandIdentityTests
{
    public SkyBandIdentityTests() => TestContent.EnsureLoaded();

    private const string Fixture = "VoxelEngine.Tests.WorldGen.Sky.SkyBandIdentity.csv";

    private static readonly int FirstChunkY = WorldGenerationConfig.SkyIslandBottomY >> Chunk.SizeShift;
    private static readonly int LastChunkY = SkyIslandConfig.FirstStoreyTopY >> Chunk.SizeShift;

    private static string Digest(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true)) write(writer);
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }

    // The band's cells of a chunk, by block name (ids move with content) and state byte
    private static string ChunkDigest(Chunk chunk, int cy) => Digest(writer =>
    {
        var blocks = chunk.Storage.ToDense();
        var state = chunk.StateArray;
        for (var y = 0; y < Chunk.Size; y++)
        {
            if (cy * Chunk.Size + y > SkyIslandConfig.FirstStoreyTopY) break;
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var i = Chunk.Idx(x, y, z);
                var block = blocks[i];
                writer.Write(block == BlockType.Air ? "air" : BlockType.ById[block]?.Name ?? "?");
                writer.Write(state?[i] ?? 0);
            }
        }
    });

    // The first band's islands reaching the chunk column, in the collected order, written as the island record printed
    // itself before it had a storey
    private static string IslandDigest(int cx, int cz) => Digest(writer =>
    {
        var islands = new List<SkyIsland>();
        SkyIslands.CollectIslands(cx * Chunk.Size, cz * Chunk.Size, cx * Chunk.Size + Chunk.Size - 1,
            cz * Chunk.Size + Chunk.Size - 1, islands);
        foreach (var i in islands)
            if (i.Storey == 0)
                writer.Write($"SkyIsland {{ CenterX = {i.CenterX}, CenterZ = {i.CenterZ}, Radius = {i.Radius}, BaseY = {i.BaseY}, "
                             + $"Dome = {i.Dome}, Depth = {i.Depth}, Aspect = {i.Aspect}, Angle = {i.Angle}, "
                             + $"PlateBlocks = {i.PlateBlocks}, Shape = {i.Shape}, Variant = {i.Variant}, "
                             + $"Floor = {i.Floor}, Ceiling = {i.Ceiling}, IsLandmass = {i.IsLandmass} }}");
    });

    // The rows of one chunk column: its islands, then its band's chunks bottom up
    private static IEnumerable<string> SampleColumn(int seed, int cx, int cz)
    {
        yield return $"islands,{seed},{cx},{cz},{IslandDigest(cx, cz)}";
        for (var cy = FirstChunkY; cy <= LastChunkY; cy++)
        {
            var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            yield return $"chunk,{seed},{cx},{cy},{cz},{ChunkDigest(chunk, cy)}";
        }
    }

    // How far past its own land a garden can move something: an island it does not leave room for, with its trees
    private const int GardenMargin = 256;

    private static bool IsNearGarden(int cx, int cz) =>
        GardenPlacement.SitesNear(cx * Chunk.Size, cz * Chunk.Size, GardenShape.Reach + GardenMargin).Any();

    [Fact]
    public void TheFirstBandIsWhatItWasBeforeTheStoreys()
    {
        Assert.False(WorldSeed.WorldIsLive);
        try
        {
            using var resource = typeof(SkyBandIdentityTests).Assembly.GetManifestResourceStream(Fixture);
            Assert.NotNull(resource);
            using var reader = new StreamReader(resource);
            var expected = new List<string>();
            while (reader.ReadLine() is { } row)
                if (row.Length > 0) expected.Add(row);

            var actual = new List<string>();
            var kept = new List<string>();
            int? applied = null;
            foreach (var row in expected.Where(r => r.StartsWith("islands,", StringComparison.Ordinal)))
            {
                var parts = row.Split(',');
                var seed = int.Parse(parts[1]);
                if (applied != seed) WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                applied = seed;
                int cx = int.Parse(parts[2]), cz = int.Parse(parts[3]);
                if (IsNearGarden(cx, cz)) continue;
                kept.Add(row);
                kept.AddRange(expected.Where(r => r.StartsWith($"chunk,{seed},{cx},", StringComparison.Ordinal)
                                                  && r.Split(',')[4] == parts[3]));
                actual.AddRange(SampleColumn(seed, cx, cz));
            }

            Assert.True(kept.Count(r => r.StartsWith("chunk,", StringComparison.Ordinal)) > 100);
            Assert.Equal(kept, actual);
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }
}
