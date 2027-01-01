using System;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.Chunks.Meshing;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// A MEASUREMENT HARNESS for the chunk mesh build, not a regression guard. It prints the mean
/// cost of one greedy <see cref="Chunk.GenerateMeshData(ChunkManager)"/> over a fixed
/// random soup of cubes and lamps, so a change to the light propagation or the mesher (the
/// colored block light of SH-26) can report its before/after cost on the same scene.
///
/// Nothing here asserts a TIMING: this is a shared dev machine with no CI, so a timing
/// assertion would be a flake generator. The numbers go through <see cref="ITestOutputHelper"/>
/// and are read by a human. The only assertion is anti-vacuity: the build must emit geometry,
/// so a silently-empty build cannot be mistaken for a fast one. The probe is single-threaded
/// and warm, so it reads one builder's cost with nothing competing for the cores; quote it as a
/// relative before/after figure, never as an in-game rate.
///
/// Case A is the default-color scene (every lamp on the warm palette slot). Case B swaps
/// every second lamp for <c>blue_lamp</c> and only runs once that block exists. Cases C1 and C2 measure the battle
/// tower's sky cover (BT-10): C1 raises the cover flag with no covering cell in the volume (every column scanned, none
/// covered), C2 lays a brick roof over the volume's top.
///
/// <see cref="GeneratedTerrainMeshCost"/> meshes real worldgen output instead (the surface at the origin and the cave
/// band under it), the mix a streaming game actually builds, where most slices hold few faces.
/// </summary>
[Trait("Category", "Probe")]
public sealed class MeshBuildCostProbe
{
    private readonly ITestOutputHelper _output;

    public MeshBuildCostProbe(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
    }

    private const int WarmBuilds = 20;
    private const int TimedBuilds = 300;
    private const int Seed = 26;

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    [Fact]
    public void GreedyMeshBuildCost()
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        var lamp = Block("lamp");
        ushort[] solids = [Block("stone"), Block("dirt"), Block("oak_leaves"), Block("glass")];

        // Fill in a fixed order: the dictionary's enumeration order changes per process
        var chunks = manager.Chunks.Values
            .OrderBy(c => c.Position.X).ThenBy(c => c.Position.Y).ThenBy(c => c.Position.Z)
            .ToArray();
        var rng = new Random(Seed);
        foreach (var chunk in chunks)
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var r = rng.NextDouble();
                var id = r < 0.55 ? BlockType.Air
                    : r < 0.565 ? lamp
                    : solids[rng.Next(solids.Length)];
                chunk.SetBlockRaw(x, y, z, id, 0);
            }

        Measure("A (default-color lamps)", manager, center);

        ushort blueLamp;
        try
        {
            blueLamp = Block("blue_lamp");
        }
        catch (Exception)
        {
            _output.WriteLine("case B skipped: no blue_lamp block");
            return;
        }

        var nth = 0;
        foreach (var chunk in chunks)
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
                if (chunk.GetLocalBlock(x, y, z) == lamp && nth++ % 2 == 1)
                    chunk.SetBlockRaw(x, y, z, blueLamp, 0);

        Measure("B (every second lamp blue)", manager, center);

        // C1: an opaque block outside the light volume must not affect this build's light.
        var brick = Block("tower_bricks");
        var west = manager.Chunks[center.Position + new System.Numerics.Vector3(-1, 0, 0)];
        west.SetBlockRaw(0, 0, 0, brick, 0);
        Measure("C1 (one brick outside the volume)", manager, center);

        // C2: a full brick roof at the top of the volume (local y 14 of the chunk above), so each column's scan stops
        // at its first cell and everything under the roof gets no sun: the tower chunk's rebuild cost
        var above = manager.Chunks[center.Position + new System.Numerics.Vector3(0, 1, 0)];
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            above.SetBlockRaw(x, 14, z, brick, 0);
        Measure("C2 (brick roof over the volume)", manager, center);
    }

    [Fact]
    public void GeneratedTerrainMeshCost()
    {
        var surfaceChunkY = VoxelCoords.WorldToChunk(ColumnCache.GetHeights(0, 0)[0]);
        MeasureGenerated("surface", surfaceChunkY);
        MeasureGenerated("caves (y -219)", VoxelCoords.WorldToChunk(-219));
        MeasureGenerated("hell (y -650)", VoxelCoords.WorldToChunk(-650));
    }

    // Generates a 5x3x5 block of chunks and times greedy builds of the 3x1x3 core, every one of which has its face
    // neighbors and its 3x3 columns ready. Each build's lists go back to the pool as the game's upload returns them,
    // so the probe times the build, not a fresh list allocation per build
    private void MeasureGenerated(string label, int centerY)
    {
        var manager = new ChunkManager(null!);
        for (var x = -2; x <= 2; x++)
        for (var y = centerY - 1; y <= centerY + 1; y++)
        for (var z = -2; z <= 2; z++)
        {
            var chunk = new Chunk(null!, new Vector3(x, y, z), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            chunk.IsBlockDataReady = true;
            manager.Chunks[chunk.Position] = chunk;
        }

        var core = new Chunk[9];
        var n = 0;
        for (var x = -1; x <= 1; x++)
        for (var z = -1; z <= 1; z++)
            core[n++] = manager.Chunks[new Vector3(x, centerY, z)];

        foreach (var chunk in core)
            if (chunk.GenerateMeshData(manager, greedy: true) is { } warm)
                manager.MeshBuffers.Return(warm);

        const int rounds = 60;
        var vertices = 0;
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < rounds; i++)
            foreach (var chunk in core)
            {
                if (chunk.GenerateMeshData(manager, greedy: true) is not { } mesh) continue;
                vertices += mesh.Vertices.Count;
                manager.MeshBuffers.Return(mesh);
            }
        sw.Stop();

        Assert.True(vertices > 0, $"{label}: the core chunks emitted no geometry");
        _output.WriteLine($"generated {label}: mean {sw.Elapsed.TotalMilliseconds * 1000.0 / (rounds * core.Length):F1} " +
                          $"us/build over {rounds * core.Length} builds, {vertices / rounds} vertices per round");

        // The shadow cascades' share of the same meshes: the caster range (ShadowCasterMesh) against the visible one
        long visibleIndices = 0, casterIndices = 0;
        var casterSw = Stopwatch.StartNew();
        for (var i = 0; i < rounds; i++)
            foreach (var chunk in core)
            {
                if (chunk.GenerateMeshData(manager, greedy: true, shadowCasters: true) is not { } mesh) continue;
                visibleIndices += mesh.Indices.Count - mesh.CasterIndexCount;
                casterIndices += mesh.Indices.Count - mesh.CasterIndexStart;
                manager.MeshBuffers.Return(mesh);
            }
        casterSw.Stop();
        _output.WriteLine($"  with shadow casters: mean {casterSw.Elapsed.TotalMilliseconds * 1000.0 / (rounds * core.Length):F1} " +
                          $"us/build; shadow indices {casterIndices / rounds} vs visible {visibleIndices / rounds} per round " +
                          $"({100.0 * casterIndices / Math.Max(1, visibleIndices):F0}%)");
    }

    private void Measure(string label, ChunkManager manager, Chunk center)
    {
        for (var i = 0; i < WarmBuilds; i++)
            Assert.NotNull(center.GenerateMeshData(manager, greedy: true));

        ChunkMeshData? mesh = null;
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < TimedBuilds; i++)
            mesh = center.GenerateMeshData(manager, greedy: true);
        sw.Stop();

        Assert.NotNull(mesh);
        Assert.True(mesh!.Vertices.Count > 0);
        var meanUs = sw.Elapsed.TotalMilliseconds * 1000.0 / TimedBuilds;
        _output.WriteLine(
            $"case {label}: mean {meanUs:F1} us/build over {TimedBuilds} builds, " +
            $"{mesh.Vertices.Count} opaque + {mesh.TranslucentVertices.Count} translucent vertices");
    }
}
