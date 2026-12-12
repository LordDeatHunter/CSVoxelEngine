using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.WorldGen;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// Every kind of cave dressing shows up in generated terrain: under the default seed a scan outward from the origin
/// finds a webbed cave, a hanging vine, a loam cave with a grass floor, a pot hoard and an iced frozen cave. The spots it prints
/// (an eye beside each) are the ones <c>visual-examples/cave-dressing.json</c> films. In the "Worldgen seed"
/// collection because it generates chunks under the shared seed.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CaveDressingSpotTests
{
    private const int MaxGeneratedChunks = 2400;
    private const int Run = 3;
    private readonly ITestOutputHelper _output;

    public CaveDressingSpotTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
    }

    [Fact]
    public void EveryDressingHasASpot()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try
        {
            var found = new Dictionary<string, Vector4>();
            var generated = 0;
            ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;
            ushort web = Id("cobweb"), vine = Id("jungle_vine"), grass = Id("grass"), ice = Id("ice"), pot = Id("clay_pot");

            // Webs, vines, loam and pots: the land round the origin, from its surface down
            foreach (var (cx, cz) in Ring(16, 1))
            {
                if (generated >= MaxGeneratedChunks / 2
                    || (found.ContainsKey("web") && found.ContainsKey("vine") && found.ContainsKey("loam")
                        && found.ContainsKey("pot"))) break;
                var column = ColumnCache.Get(cx, cz);
                if (column.Biomes[(8 << Chunk.SizeShift) | 8] == Biome.Ocean) continue;
                var top = column.MaxHeight >> Chunk.SizeShift;
                for (var cy = top; cy >= top - 6; cy--)
                {
                    generated++;
                    var blocks = Generate(cx, cy, cz);
                    Note(found, "web", blocks, web, cx, cy, cz, column, minDepth: 0);
                    Note(found, "vine", blocks, vine, cx, cy, cz, column, minDepth: 3);
                    // A grass floor well under the ground is a loam cave, never the surface
                    Note(found, "loam", blocks, grass, cx, cy, cz, column, minDepth: 6);
                    Note(found, "pot", blocks, pot, cx, cy, cz, column, minDepth: CaveLifeConfig.PotMinDepth, floor: true);
                }
            }

            // Ice: frozen chunk columns, a few chunks under their ground
            foreach (var (cx, cz) in Ring(120, 4))
            {
                if (generated >= MaxGeneratedChunks || found.ContainsKey("ice")) break;
                if (TerrainGenerator.BiomeAt(cx * Chunk.Size + 8, cz * Chunk.Size + 8) != Biome.Frozen) continue;
                var column = ColumnCache.Get(cx, cz);
                var top = column.MinHeight >> Chunk.SizeShift;
                for (var cy = top - 2; cy >= top - 8; cy--)
                {
                    generated++;
                    Note(found, "ice", Generate(cx, cy, cz), ice, cx, cy, cz, column, minDepth: 12);
                }
            }

            foreach (var (kind, eye) in found)
                _output.WriteLine($"{kind}: eye {eye.X:0.0#},{eye.Y:0.0#},{eye.Z:0.0#} yaw {eye.W:0}");
            _output.WriteLine($"({generated} chunks generated)");
            foreach (var kind in new[] { "web", "vine", "loam", "pot", "ice" })
                Assert.True(found.ContainsKey(kind), $"no {kind} found in generated caves");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static ushort[] Generate(int cx, int cy, int cz)
    {
        var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        return chunk.Storage.ToDense();
    }

    // Records the first cell of the block at least minDepth under its column's top with a clear run of three cells
    // beside it, two high from the cell under it (from the cell itself for a block standing on the floor): the eye of
    // a player hovering at the run's far end, and the yaw (riding in the vector's W) that looks back at the block
    private static void Note(Dictionary<string, Vector4> found, string kind, ushort[] blocks, ushort id, int cx, int cy,
        int cz, ColumnData column, int minDepth, bool floor = false)
    {
        if (found.ContainsKey(kind)) return;
        for (var x = Run; x < Chunk.Size - Run; x++)
        for (var z = Run; z < Chunk.Size - Run; z++)
        for (var y = 1; y < Chunk.Size - 2; y++)
        {
            if (blocks[Chunk.Idx(x, y, z)] != id) continue;
            if (column.Heights[(x << Chunk.SizeShift) | z] - (cy * Chunk.Size + y) < minDepth) continue;
            var low = floor ? y : y - 1;
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var clear = true;
                for (var k = 1; k <= Run && clear; k++)
                    clear = blocks[Chunk.Idx(x + dx * k, low, z + dz * k)] == BlockType.Air
                            && blocks[Chunk.Idx(x + dx * k, low + 1, z + dz * k)] == BlockType.Air;
                if (!clear) continue;
                found[kind] = new Vector4(cx * Chunk.Size + x + dx * Run + 0.5f, cy * Chunk.Size + low + Camera.EyeHeight,
                    cz * Chunk.Size + z + dz * Run + 0.5f, MathF.Atan2(-dz, -dx) * 180f / MathF.PI);
                return;
            }
        }
    }

    /// <summary>The chunk columns of square rings around the origin, <paramref name="step"/> apart, nearest first.</summary>
    private static IEnumerable<(int Cx, int Cz)> Ring(int maxRings, int step)
    {
        yield return (0, 0);
        for (var ring = 1; ring <= maxRings; ring++)
        for (var i = -ring; i < ring; i++)
        {
            yield return (i * step, -ring * step);
            yield return (ring * step, i * step);
            yield return (-i * step, ring * step);
            yield return (-ring * step, -i * step);
        }
    }
}
