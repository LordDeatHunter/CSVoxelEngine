using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Lod;
using Xunit;

namespace VoxelEngine.Tests.Lod;

/// <summary>
/// Which chunk-sized groups of a far-LOD region draw (<see cref="LodCoverPass"/>, plans/LOD.md): exactly one of the
/// real chunks and the LOD levels shows per chunk volume, so nothing of the LOD draws next to the camera however
/// little has loaded, a chunk that shows in full hides the group in its place, and a finer region hides the coarse
/// quadrant under it once it has faded in.
/// </summary>
public sealed class LodCoverPassTests
{
    private const int QuadIndices = 6;

    // A region whose every column has one group of one quad at chunk y 0, in the mesher's Z order
    private static LodRegion Region(int level, int x, int z)
    {
        var span = LodRegion.Levels[level].RegionBlocks / Chunk.Size;
        var groups = new List<LodGroup>();
        for (var m = 0; m < span * span; m++)
        {
            var (ci, cj) = LodVoxelMesher.ColumnOfZOrder(m);
            groups.Add(new LodGroup((byte)ci, (byte)cj, 0, 4, 1));
        }

        return new LodRegion(null, new LodMeshData(level, x, z, [], [], [], [], 0f, 16f, groups.ToArray()));
    }

    // The groups (ci, cj) whose indices the region's opaque runs cover
    private static HashSet<(int, int)> Drawn(LodRegion region)
    {
        var drawn = new HashSet<(int, int)>();
        for (var i = 0; i < region.Groups.Length; i++)
            for (var r = 0; r < region.OpaqueRuns.Count; r++)
                if (i * QuadIndices >= region.OpaqueRuns.First(r) &&
                    i * QuadIndices < region.OpaqueRuns.First(r) + region.OpaqueRuns.Length(r))
                    drawn.Add((region.Groups[i].Ci, region.Groups[i].Cj));
        return drawn;
    }

    private static (LodRegionSet Set, LodCoverPass Pass) Pass()
    {
        var set = new LodRegionSet(new ConcurrentDictionary<(int, int, int), LodRegion>(), []);
        return (set, new LodCoverPass(set));
    }

    private static void Add(LodRegionSet set, LodRegion region) =>
        set.AddRegion((region.Level, region.X, region.Z), region);

    private static Vector3 Column(int cx, int cz) => new(cx, 4, cz);

    [Fact]
    public void NothingOfTheLodDrawsNextToTheCameraEvenWithNoChunkLoaded()
    {
        var (set, pass) = Pass();
        var region = Region(0, 0, 0);
        Add(set, region);
        var chunks = new ChunkManager(null!);

        pass.UpdateCoverFlags(chunks, Column(1, 1));
        Assert.Empty(Drawn(region));

        // Far away, every group draws, and as one run
        pass.UpdateCoverFlags(chunks, Column(1000, 1000));
        Assert.Equal(region.Groups.Length, Drawn(region).Count);
        Assert.Equal(1, region.OpaqueRuns.Count);
    }

    [Fact]
    public void LandHighOverTheCameraDrawsAndHidesAsTheCameraClimbsToIt()
    {
        var (set, pass) = Pass();
        var region = Region(0, 0, 0);
        Add(set, region);
        var chunks = new ChunkManager(null!);

        // The real chunks end in a sphere, so this far under the land nothing else would show it
        pass.UpdateCoverFlags(chunks, new Vector3(1, -StreamingConfig.ChunkRadius - 1, 1));
        Assert.Equal(region.Groups.Length, Drawn(region).Count);

        pass.UpdateCoverFlags(chunks, new Vector3(1, 0, 1));
        Assert.Empty(Drawn(region));
    }

    [Fact]
    public void AChunkThatShowsInFullHidesTheGroupInItsPlace()
    {
        var (set, pass) = Pass();
        var region = Region(0, 0, 0);
        Add(set, region);
        var chunks = new ChunkManager(null!);
        // Beyond the near rule, within the chunks' reach
        var camera = Column(LodConfig.NearHideChunks + 4, 0);

        pass.UpdateCoverFlags(chunks, camera);
        Assert.Contains((0, 0), Drawn(region));

        var chunk = new Chunk(null!, Vector3.Zero, false) { IsBlockDataReady = true };
        chunks.Chunks[Vector3.Zero] = chunk;
        pass.UpdateCoverFlags(chunks, camera);
        Assert.Contains((0, 0), Drawn(region)); // loaded but not meshed: the LOD still stands in

        chunk.UpdateMesh(new ChunkMeshData([], [], [], [], false), null, null);
        pass.UpdateCoverFlags(chunks, camera);
        Assert.DoesNotContain((0, 0), Drawn(region));
        Assert.Contains((1, 0), Drawn(region));
    }

    [Fact]
    public void AFinerRegionHidesTheCoarseQuadrantUnderItOnceItHasFadedIn()
    {
        var (set, pass) = Pass();
        var coarse = Region(1, 0, 0);
        Add(set, coarse);
        var chunks = new ChunkManager(null!);
        var camera = Column(5000, 5000);

        var finer = Region(0, 0, 0); // the coarse region's first quadrant
        Add(set, finer);
        pass.UpdateCoverFlags(chunks, camera);
        Assert.Equal(coarse.Groups.Length, Drawn(coarse).Count); // still fading in: no hole under it

        set.AdvanceFades(LodRegion.MAX_LIFETIME);
        pass.UpdateCoverFlags(chunks, camera);
        var finerSpan = LodRegion.Levels[0].RegionBlocks / Chunk.Size;
        var drawn = Drawn(coarse);
        Assert.All(coarse.Groups, g =>
            Assert.Equal(g.Ci >= finerSpan || g.Cj >= finerSpan, drawn.Contains((g.Ci, g.Cj))));
    }

    /// <summary>The pass decides only the regions a change reaches, so after any mix of changes every region must draw
    /// exactly what the three rules say of it from scratch.</summary>
    [Fact]
    public void EveryRegionDrawsWhatTheRulesSayAfterAnyMixOfChanges()
    {
        var rng = new Random(3);
        var (set, pass) = Pass();
        var chunks = new ChunkManager(null!);
        var (camX, camY, camZ) = (0, 0, 0);
        var empty = new ChunkMeshData([], [], [], [], false);

        void ToggleRegion()
        {
            var level = rng.Next(3);
            var reach = 8 >> level;
            var key = (level, rng.Next(-reach, reach), rng.Next(-reach, reach));
            if (set.Regions.TryRemove(key, out var gone)) set.RemoveRegion(gone);
            else Add(set, Region(key.level, key.Item2, key.Item3));
        }

        void ToggleChunk()
        {
            var at = new Vector3(camX + rng.Next(-20, 21), 0, camZ + rng.Next(-20, 21));
            if (chunks.Chunks.TryRemove(at, out _)) return;
            var chunk = new Chunk(null!, at, false) { IsBlockDataReady = true };
            chunks.Chunks[at] = chunk;
            if (rng.Next(4) != 0) chunk.UpdateMesh(empty, null, null);
        }

        bool Draws(LodRegion region, LodGroup g)
        {
            var span = LodRegion.Levels[region.Level].RegionBlocks / Chunk.Size;
            var finer = (region.Level - 1, region.X * 2 + g.Ci * 2 / span, region.Z * 2 + g.Cj * 2 / span);
            if (set.Regions.TryGetValue(finer, out var child) && child.IsFadedIn) return false;
            var (cx, cz) = (region.X * span + g.Ci, region.Z * span + g.Cj);
            var distSq = (cx - camX) * (cx - camX) + (cz - camZ) * (cz - camZ);
            var up = g.Cy - camY;
            if (distSq + up * up <= LodConfig.NearHideChunks * LodConfig.NearHideChunks) return false;
            const int reach = StreamingConfig.ChunkRadius + 1;
            return distSq > reach * reach
                   || !(chunks.Chunks.TryGetValue(new Vector3(cx, g.Cy, cz), out var chunk) && chunk.IsShownInFull);
        }

        for (var i = 0; i < 150; i++) ToggleRegion();
        for (var i = 0; i < 400; i++) ToggleChunk();
        for (var step = 0; step < 400; step++)
        {
            switch (rng.Next(6))
            {
                case 0: ToggleRegion(); break;
                case 1: set.AdvanceFades(LodRegion.MAX_LIFETIME * rng.NextDouble()); break;
                case 2: (camX, camZ) = (camX + rng.Next(-1, 2), camZ + rng.Next(-1, 2)); break;
                case 3: ToggleChunk(); break;
                case 4: camY += rng.Next(-3, 4); break;
                default:
                    for (var i = 0; i < 8; i++) ToggleChunk();
                    break;
            }

            pass.UpdateCoverFlags(chunks, new Vector3(camX, camY, camZ));
            foreach (var region in set.RegionList)
            {
                var drawn = Drawn(region);
                Assert.All(region.Groups, g => Assert.Equal(Draws(region, g), drawn.Contains((g.Ci, g.Cj))));
            }
        }
    }

    [Fact]
    public void AdjacentRangesMergeIntoOneRun()
    {
        var runs = new LodDrawRuns();
        runs.Append(0, 6);
        runs.Append(6, 12);
        runs.Append(30, 6);
        runs.Append(36, 0);
        Assert.Equal(2, runs.Count);
        Assert.Equal((0, 18), (runs.First(0), runs.Length(0)));
        Assert.Equal((30, 6), (runs.First(1), runs.Length(1)));
    }
}
