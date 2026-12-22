using System;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>Real-fill follow-up for two fixed public Taiga fern admissions.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TaigaFernFrozenFillTests(ITestOutputHelper output)
{
    // Seed 1337 Dynamic witnesses on either side of the X seam at -24000, checked by both fill paths. Re-frozen when the
    // stacked hills re-laid the old pair at the -15968 seam (one rose onto a chunk's bottom cell, which no stamp writes).
    private static readonly (int X, int Z, int Cx, int Cz, int Lx, int Lz)[] Sites =
    [
        (-24001, -6946, -1501, -435, 15, 14),
        (-24000, -6948, -1500, -435, 0, 12),
    ];

    [Fact]
    public void FrozenWarmEdgeTaigaFernsReachNormalAndPlannerProbeSurface()
    {
        TestContent.EnsureLoaded();
        var grass = ContentRegistry.RequireBlock("grass").Id;
        var fern = ContentRegistry.RequireBlock("fern").Id;
        var columnAttempts = 0;
        var normalAttempts = 0;
        var probeAttempts = 0;
        var blockReads = 0;
        var stateReads = 0;
        var siteMembers = 0;
        var applied = false;
        try
        {
            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            applied = true;
            foreach (var site in Sites)
            {
                Assert.Equal(site.Cx, MathUtils.FloorDiv(site.X, Chunk.Size));
                Assert.Equal(site.Cz, MathUtils.FloorDiv(site.Z, Chunk.Size));
                Assert.Equal(site.Lx, site.X - site.Cx * Chunk.Size);
                Assert.Equal(site.Lz, site.Z - site.Cz * Chunk.Size);
                columnAttempts++;
                var column = ColumnCache.Get(site.Cx, site.Cz);
                var ci = (site.Lx << Chunk.SizeShift) | site.Lz;
                siteMembers++;
                var observedHeight = column.Heights[ci];
                // The witness keeps its plant, not its height: the terrain shape over it may be re-laid
                var height = observedHeight;
                var worldY = height + 1;
                siteMembers++;
                var stored = column.Biomes[ci];
                siteMembers++;
                var dirtDepth = column.DirtDepth[ci];
                siteMembers++;
                var waterLevel = column.WaterLevel[ci];
                siteMembers++;
                var oasis = column.Oasis[ci];
                Assert.Equal(height, observedHeight);
                Assert.Equal(Biome.Taiga, stored);
                Assert.True(dirtDepth > 0);
                Assert.Equal(TerrainGenerator.NoWater, waterLevel);
                Assert.False(oasis);
                Assert.Equal(Biome.Taiga, TerrainGenerator.FloraBiomeAt(site.X, site.Z));
                Assert.Equal(0, SnowGenerator.DepthAt(site.X, site.Z, height));
                Assert.False(TerrainGenerator.IsWaterColumn(site.X, site.Z, height));
                Assert.True(SurfaceClearance.Allows(height, 1));
                Assert.True(FoliageGenerator.TryGetGrassTuft(site.X, site.Z));
                Assert.Equal(fern, DynamicGroundCover.CandidateAt(site.X, site.Z, stored));
                Assert.True(FoliageGenerator.WriteBand(column).Contains(worldY));

                // The ground, the plant and the cell over it, each read from the chunk that holds it (normal fill) and
                // from a planner-probe fill of the same chunk
                normalAttempts++;
                probeAttempts++;
                var actual = Read(site.Cx, site.Cz, site.Lx, worldY, site.Lz, probe: false);
                var planned = Read(site.Cx, site.Cz, site.Lx, worldY, site.Lz, probe: true);
                output.WriteLine($"S4a Taiga fixedsite x={site.X} z={site.Z} chunk=({site.Cx},{site.Cz}) local=({site.Lx},{worldY},{site.Lz}) stored={stored} height={observedHeight} normalGround={actual.Ground} normalBase={actual.Base} normalAbove={actual.Above} normalGroundState={actual.GroundState} normalBaseState={actual.BaseState} normalAboveState={actual.AboveState} probeGround={planned.Ground} probeBase={planned.Base} probeAbove={planned.Above} probeGroundState={planned.GroundState} probeBaseState={planned.BaseState} probeAboveState={planned.AboveState}");
                Assert.Equal(grass, actual.Ground);
                Assert.Equal(fern, actual.Base);
                Assert.Equal((byte)0, actual.BaseState);
                Assert.Equal(actual.Ground, planned.Ground);
                Assert.Equal(actual.Base, planned.Base);
                Assert.Equal(actual.GroundState, planned.GroundState);
                Assert.Equal(actual.BaseState, planned.BaseState);
            }
        }
        finally
        {
            output.WriteLine($"S4a Taiga partial ledger columnAttempts={columnAttempts}/2 normalAttempts={normalAttempts}/2 plannerProbeAttempts={probeAttempts}/2 siteMembers={siteMembers}/10 blockReads={blockReads}/12 stateReads={stateReads}/12");
            if (applied) WorldSeed.Apply(WorldSeed.Default);
        }

        (ushort Ground, ushort Base, ushort Above, byte GroundState, byte BaseState, byte AboveState)
            Read(int cx, int cz, int x, int worldY, int z, bool probe)
        {
            blockReads += 3;
            stateReads += 3;
            var below = Cell(cx, cz, x, worldY - 1, z, probe);
            var at = Cell(cx, cz, x, worldY, z, probe);
            var above = Cell(cx, cz, x, worldY + 1, z, probe);
            return (below.Id, at.Id, above.Id, below.State, at.State, above.State);
        }

        static (ushort Id, byte State) Cell(int cx, int cz, int x, int worldY, int z, bool probe)
        {
            var cy = MathUtils.FloorDiv(worldY, Chunk.Size);
            var key = new Vector3(cx, cy, cz);
            Chunk chunk;
            if (probe)
            {
                chunk = new Chunk(null!, key, generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk, generateLakes: false);
            }
            else chunk = new Chunk(null!, key, generateBlockData: true);
            Assert.True(chunk.IsBlockDataReady);
            var ly = worldY - cy * Chunk.Size;
            return (chunk.GetLocalBlock(x, ly, z), chunk.GetLocalState(x, ly, z));
        }
    }
}
