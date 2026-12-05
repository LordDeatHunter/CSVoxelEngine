using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Ocean;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ocean;

/// <summary>Explicit-input ocean habitat rules; no content, seed, column or engine initialization.</summary>
public sealed class OceanHabitatTests
{
    private const int Sea = WorldGenerationConfig.SeaLevel;

    [Fact]
    public void SharedCornerAndZeroAdmissionProtectTheDominantFloor()
    {
        var west = new OceanHabitatField(0.1f, 0.8f, 0.3f, 0.7f);
        var east = new OceanHabitatField(0.8f, 0.2f, 0.7f, 0.4f);
        Assert.Equal(west.Sample(Chunk.Size, 5f), east.Sample(0f, 5f));
        Assert.Equal(west.Sample(Chunk.Size, Chunk.Size), east.Sample(0f, Chunk.Size));
        var reefFloor = Sea - WorldFeatureConfig.OceanReefMaxDepth;
        Assert.Equal(OceanHabitat.None, west.Classify(false, true, Sea, reefFloor, 8f, 8f));
        Assert.Equal(OceanHabitat.None, west.Classify(true, false, Sea, reefFloor, 8f, 8f));
        Assert.Equal(OceanHabitat.None, west.Classify(true, true, Sea - 1, reefFloor, 8f, 8f));
        Assert.Equal(OceanHabitat.None,
            west.Classify(true, true, Sea, Sea - WorldFeatureConfig.OceanHabitatMinDepth + 1, 8f, 8f));
        Assert.Equal(OceanFloorMaterial.None,
            OceanFloorMaterials.Select(OceanHabitat.None, west.Sample(8f, 8f), Sea - reefFloor));
        // The east field's corner (0, 0) is warm enough for reef
        Assert.Equal(OceanFloorMaterial.Coral,
            OceanFloorMaterials.Select(east.Classify(true, true, Sea, reefFloor, 0f, 0f), 0.8f, Sea - reefFloor));
    }

    [Fact]
    public void WarmthAndDepthOrderTheHabitats()
    {
        static OceanHabitat At(float warmth, int depth) =>
            new OceanHabitatField(warmth, warmth, warmth, warmth).Classify(true, true, Sea, Sea - depth, 8f, 8f);

        var cold = WorldFeatureConfig.OceanColdShelfMaxWarmth;
        var warm = WorldFeatureConfig.OceanReefMinWarmth;
        var mild = (cold + warm) * 0.5f;
        var reefDepth = WorldFeatureConfig.OceanReefMaxDepth;
        var meadowDepth = WorldFeatureConfig.OceanMeadowMaxDepth;
        var deep = Math.Max(reefDepth, meadowDepth) + 1;
        Assert.True(cold < warm);

        // Cold water is bare shelf at every depth
        Assert.Equal(OceanHabitat.ColdShelf, At(cold, WorldFeatureConfig.OceanHabitatMinDepth));
        Assert.Equal(OceanHabitat.ColdShelf, At(cold, deep));
        // Warm water is reef down to its depth, the deep plain below it
        Assert.Equal(OceanHabitat.Reef, At(warm, reefDepth));
        Assert.Equal(OceanHabitat.DeepPlain, At(warm, reefDepth + 1));
        // Milder water is meadow down to its depth, the deep plain below it
        Assert.Equal(OceanHabitat.MeadowFloor, At(mild, meadowDepth));
        Assert.Equal(OceanHabitat.DeepPlain, At(mild, meadowDepth + 1));
    }

    [Fact]
    public void CoralAndMossPreflightTheWholeOwnedSite()
    {
        const ushort host = 11, water = 22, rose = 33, moss = 44, lava = 55, ore = 66;
        const int x = 6, z = 7, floorY = -20, chunkY0 = -32;
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var states = new byte[blocks.Length];
        var heights = new int[Chunk.Size * Chunk.Size];
        var expectedBlocks = new ushort[blocks.Length];
        var expectedStates = new byte[states.Length];
        var ly = floorY - chunkY0;
        var floor = Chunk.Idx(x, ly, z);
        var farTarget = Chunk.Idx(x, ly + 3, z);
        var firstTarget = Chunk.Idx(x, ly + 1, z);
        var sideSupport = Chunk.Idx(x + 1, ly, z);
        // The independent intended shape is one horizontal cross plus two cells above its center.
        int[] moundTargets =
        [
            firstTarget,
            Chunk.Idx(x - 1, ly + 1, z), Chunk.Idx(x + 1, ly + 1, z),
            Chunk.Idx(x, ly + 1, z - 1), Chunk.Idx(x, ly + 1, z + 1),
            Chunk.Idx(x, ly + 2, z), farTarget,
        ];

        void Prepare()
        {
            System.Array.Clear(blocks);
            System.Array.Clear(states);
            System.Array.Fill(heights, floorY);
            blocks[0] = ore;
            states[0] = 3;
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
            {
                if (System.Math.Abs(dx) + System.Math.Abs(dz) > 1) continue;
                blocks[Chunk.Idx(x + dx, ly, z + dz)] = host;
                blocks[Chunk.Idx(x + dx, ly + 1, z + dz)] = water;
                states[Chunk.Idx(x + dx, ly, z + dz)] = 0;
                states[Chunk.Idx(x + dx, ly + 1, z + dz)] = 0;
            }
            blocks[Chunk.Idx(x, ly + 2, z)] = water;
            blocks[Chunk.Idx(x, ly + 3, z)] = water;
            states[Chunk.Idx(x, ly + 2, z)] = 0;
            states[Chunk.Idx(x, ly + 3, z)] = 0;
        }
        void Snapshot()
        {
            blocks.CopyTo(expectedBlocks, 0);
            states.CopyTo(expectedStates, 0);
        }
        void AssertWholeBuffers() // Each failed site leaves every own-chunk cell untouched.
        {
            Assert.Equal<ushort>(expectedBlocks, blocks);
            Assert.Equal<byte>(expectedStates, states);
        }
        void RejectMound(int candidateX = x, int candidateZ = z, int candidateWorldY0 = chunkY0,
            int[]? candidateHeights = null)
        {
            Snapshot();
            Assert.False(OceanHabitats.TryWriteCoralMound(blocks, states,
                candidateHeights ?? heights, candidateX, candidateZ, floorY,
                candidateWorldY0, host, water, rose));
            AssertWholeBuffers();
        }
        void RejectFloor()
        {
            Snapshot();
            Assert.False(OceanHabitats.TryDressFloor(blocks, states, x, z,
                floorY, chunkY0, host, water, moss));
            AssertWholeBuffers();
        }

        Prepare(); blocks[farTarget] = lava; RejectMound();
        Prepare(); blocks[farTarget] = 0; RejectMound();
        Prepare(); blocks[farTarget] = ore; RejectMound();
        Prepare(); states[farTarget] = 1; RejectMound();
        Prepare(); blocks[sideSupport] = ore; RejectMound();
        Prepare(); states[sideSupport] = 1; RejectMound();
        Prepare(); RejectMound(candidateX: 0);
        Prepare(); RejectMound(candidateZ: 0);
        Prepare(); RejectMound(candidateWorldY0: floorY - (Chunk.Size - 3));
        Prepare(); RejectMound(candidateWorldY0: floorY + 1);

        Prepare(); Snapshot();
        Assert.True(OceanHabitats.TryWriteCoralMound(blocks, states,
            heights, x, z, floorY, chunkY0, host, water, rose));
        foreach (var target in moundTargets)
        {
            expectedBlocks[target] = rose;
            Assert.Equal((byte)0, states[target]);
        }
        AssertWholeBuffers(); // Includes every support and every outside cell.

        Prepare(); Snapshot();
        Assert.True(OceanHabitats.TryWriteCoralMound(blocks, null,
            heights, x, z, floorY, chunkY0, host, water, rose));
        foreach (var target in moundTargets) expectedBlocks[target] = rose;
        AssertWholeBuffers();

        // The east floor rises one cell; its target rises with it and joins center step 2.
        var eastHeightIndex = ((x + 1) << Chunk.SizeShift) | z;
        var raisedSupport = Chunk.Idx(x + 1, ly + 1, z);
        var raisedTarget = Chunk.Idx(x + 1, ly + 2, z);
        void PrepareStep()
        {
            Prepare();
            heights[eastHeightIndex] = floorY + 1;
            blocks[sideSupport] = ore;
            blocks[raisedSupport] = host;
            blocks[raisedTarget] = water;
        }
        PrepareStep(); Snapshot();
        Assert.True(OceanHabitats.TryWriteCoralMound(blocks, states,
            heights, x, z, floorY, chunkY0, host, water, rose));
        foreach (var target in moundTargets)
            if (target != Chunk.Idx(x + 1, ly + 1, z)) expectedBlocks[target] = rose;
        expectedBlocks[raisedTarget] = rose;
        AssertWholeBuffers();
        Assert.Equal(host, blocks[raisedSupport]);
        Assert.Equal(rose, blocks[Chunk.Idx(x, ly + 2, z)]);

        PrepareStep(); Snapshot();
        Assert.True(OceanHabitats.TryWriteCoralMound(blocks, null,
            heights, x, z, floorY, chunkY0, host, water, rose));
        foreach (var target in moundTargets)
            if (target != Chunk.Idx(x + 1, ly + 1, z)) expectedBlocks[target] = rose;
        expectedBlocks[raisedTarget] = rose;
        AssertWholeBuffers();

        PrepareStep(); heights[eastHeightIndex] = floorY - 1; RejectMound();
        PrepareStep(); heights[eastHeightIndex] = floorY + 2; RejectMound();
        PrepareStep(); heights[(x << Chunk.SizeShift) | z] = floorY + 1; RejectMound();
        PrepareStep(); RejectMound(candidateHeights: new int[1]);
        PrepareStep(); blocks[raisedSupport] = ore; RejectMound();
        PrepareStep(); states[raisedSupport] = 1; RejectMound();
        PrepareStep(); blocks[raisedTarget] = lava; RejectMound();
        PrepareStep(); states[raisedTarget] = 1; RejectMound();

        Prepare(); blocks[firstTarget] = lava; RejectFloor();
        Prepare(); states[firstTarget] = 1; RejectFloor();
        Prepare(); blocks[floor] = ore; RejectFloor();
        Prepare(); states[floor] = 1; RejectFloor();

        Prepare(); Snapshot();
        Assert.True(OceanHabitats.TryDressFloor(blocks, states,
            x, z, floorY, chunkY0, host, water, moss));
        expectedBlocks[floor] = moss;
        Assert.Equal((byte)0, states[floor]);
        AssertWholeBuffers();

        Prepare(); Snapshot();
        Assert.True(OceanHabitats.TryDressFloor(blocks, null,
            x, z, floorY, chunkY0, host, water, moss));
        expectedBlocks[floor] = moss;
        AssertWholeBuffers();
    }

    [Fact]
    public void DominantHabitatsMapToTheirFloorMaterials()
    {
        var glowWarmth = WorldFeatureConfig.OceanGlowMossMinWarmth;
        var glowDepth = WorldFeatureConfig.OceanGlowMossMinDepth;
        Assert.Equal(OceanFloorMaterial.Coral,
            OceanFloorMaterials.Select(OceanHabitat.Reef, glowWarmth, WorldFeatureConfig.OceanReefMaxDepth));
        Assert.Equal(OceanFloorMaterial.SeaMoss,
            OceanFloorMaterials.Select(OceanHabitat.MeadowFloor, glowWarmth, WorldFeatureConfig.OceanMeadowMaxDepth));
        Assert.Equal(OceanFloorMaterial.None,
            OceanFloorMaterials.Select(OceanHabitat.ColdShelf, glowWarmth, glowDepth));
        // The deep plain glows only where it is both warm and deep enough
        Assert.Equal(OceanFloorMaterial.GlowMoss,
            OceanFloorMaterials.Select(OceanHabitat.DeepPlain, glowWarmth, glowDepth));
        Assert.Equal(OceanFloorMaterial.None,
            OceanFloorMaterials.Select(OceanHabitat.DeepPlain, glowWarmth - 0.01f, glowDepth));
        Assert.Equal(OceanFloorMaterial.None,
            OceanFloorMaterials.Select(OceanHabitat.DeepPlain, glowWarmth, glowDepth - 1));
    }
}
