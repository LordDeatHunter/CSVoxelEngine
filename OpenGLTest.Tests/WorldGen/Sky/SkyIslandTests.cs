using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>
/// The sky islands and the cloud sea (L-12): blocks only inside their bands, islands
/// everywhere and denser inside zones, so a flying player always has several in view, big zones rarer
/// than small ones, islands that keep their gap or hang clear over one another, an island list that never
/// overflows its shared buffer, a domed top over a tapering underside, several shapes among the larger
/// islands, each inside the band, generated chunks that equal the point query across chunk seams, two
/// neighboring stamps that equal one union stamp, and a layout that follows the world seed, a repeated island box
/// included.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyIslandTests
{
    private const int Volume = Chunk.Size * Chunk.Size * Chunk.Size;

    public SkyIslandTests() => TestContent.EnsureLoaded();

    /// <summary>The first islands a ring scan of island cells finds around the origin.</summary>
    private static List<SkyIsland> IslandsNearOrigin(int count)
    {
        var found = new List<SkyIsland>();
        for (var ring = 0; ring < 200 && found.Count < count; ring++)
        for (var gx = -ring; gx <= ring; gx++)
        for (var gz = -ring; gz <= ring; gz++)
        {
            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != ring) continue;
            if (LegacySkyIslands.TryGetIsland(gx, gz, out var island)) found.Add(island);
        }

        Assert.NotEmpty(found);
        return found;
    }

    private static SkyIsland BiggestNearOrigin()
    {
        var best = default(SkyIsland);
        foreach (var island in IslandsNearOrigin(12))
            if (island.Radius > best.Radius) best = island;
        return best;
    }

    /// <summary>The biggest island of <paramref name="shape"/> among the first few hundred around the origin.</summary>
    private static SkyIsland BiggestOfShape(SkyIslandShape shape)
    {
        var best = default(SkyIsland);
        foreach (var island in IslandsNearOrigin(400))
            if (island.Shape == shape && island.Radius > best.Radius) best = island;
        Assert.True(best.Radius > 0f, $"no {shape} island near the origin");
        return best;
    }

    private static Chunk Generate(int cx, int cy, int cz)
    {
        var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        return chunk;
    }

    /// <summary>What the sky holds at a cell far above every column's ground: a sky tree's cell, island (with
    /// its flora), cloud sea, cloud patch or air, from the tree shapes and the three point queries.</summary>
    private static ushort ExpectedSky(int x, int y, int z)
    {
        var tree = SkyTreeCell(x, y, z);
        var island = SkyIslandGenerator.BlockAt(x, y, z);
        // A tree grows over the flora, never into the island
        if (tree != BlockType.Air && !BlockType.IsSolid(island)) return tree;
        if (island != BlockType.Air) return island;
        if (CloudSeaGenerator.IsCloud(x, y, z) || CloudPatchGenerator.IsCloud(x, y, z)) return CloudPatchGenerator.CloudBlock;
        return BlockType.Air;
    }

    /// <summary>The block of the sky tree rooted in the cell's tree cell at (x, y, z), or air.</summary>
    private static ushort SkyTreeCell(int x, int y, int z)
    {
        var tree = SkyTrees.TreeOf(SkyTrees.CellOf(x), SkyTrees.CellOf(z));
        if (tree == null || y < tree.MinY || y > tree.MaxY) return BlockType.Air;
        foreach (var cell in tree.Cells)
            if (cell.X == x && cell.Y == y && cell.Z == z)
                return cell.Block;
        return BlockType.Air;
    }

    [Fact]
    public void EveryIslandAndCloudSeaColumnLiesInsideItsBand()
    {
        var islandColumns = 0;
        var seaColumns = 0;
        var holes = 0;
        foreach (var island in IslandsNearOrigin(8))
        {
            var r = (int)MathF.Ceiling(island.Radius);
            for (var x = (int)island.CenterX - r; x <= (int)island.CenterX + r; x++)
            for (var z = (int)island.CenterZ - r; z <= (int)island.CenterZ + r; z++)
            {
                if (!SkyIslandGenerator.TryGetColumn(x, z, out var bottom, out var top)) continue;
                islandColumns++;
                Assert.True(bottom < top, $"column ({x}, {z}) has its top {top} at or under its bottom {bottom}");
                Assert.InRange(bottom, WorldGenerationConfig.SkyIslandBottomY, WorldGenerationConfig.SkyIslandTopY);
                Assert.InRange(top, WorldGenerationConfig.SkyIslandBottomY, WorldGenerationConfig.SkyIslandTopY);
            }
        }

        for (var x = -512; x < 512; x += 4)
        for (var z = -512; z < 512; z += 4)
        {
            if (!CloudSeaGenerator.TryGetColumn(x, z, out var bottom, out var top))
            {
                holes++;
                continue;
            }

            seaColumns++;
            Assert.InRange(bottom, SkyIslandConfig.CloudSeaBottomY, top);
            Assert.InRange(top, bottom, SkyIslandConfig.CloudSeaTopY);
        }

        // A sea, not patches: most columns hold it, yet it has holes down to the world below
        Assert.True(islandColumns > 0, "no island column found");
        Assert.True(seaColumns > holes && holes > 0, $"{seaColumns} sea columns and {holes} holes");
    }

    [Fact]
    public void NothingIsGeneratedInTheSkyOutsideTheBands()
    {
        var island = IslandsNearOrigin(1)[0];
        var cx = (int)MathF.Floor(island.CenterX) >> Chunk.SizeShift;
        var cz = (int)MathF.Floor(island.CenterZ) >> Chunk.SizeShift;
        var gaps = new[]
        {
            (WorldGenerationConfig.CloudSlabTopY + 1, SkyIslandConfig.CloudSeaBottomY - 1),
            (SkyIslandConfig.CloudSeaTopY + 1, WorldGenerationConfig.SkyIslandBottomY - 1),
            (WorldGenerationConfig.SkyIslandTopY + 1, WorldGenerationConfig.SkyIslandTopY + 3 * Chunk.Size),
        };

        foreach (var (low, high) in gaps)
        for (var cy = (low + Chunk.Size - 1) >> Chunk.SizeShift; (cy + 1) * Chunk.Size - 1 <= high; cy++)
        {
            var chunk = Generate(cx, cy, cz);
            Assert.Equal(0, chunk.SolidCount);
        }
    }

    [Fact]
    public void IslandsStandEverywhereAndCrowdTogetherInsideZones()
    {
        var islandColumns = 0;
        var openColumns = 0;
        for (var x = -2048; x < 2048; x += 16)
        for (var z = -2048; z < 2048; z += 16)
        {
            if (SkyIslandGenerator.TryGetColumn(x, z, out _, out _)) islandColumns++;
            else openColumns++;
        }

        // Islands are small, so open sky still outnumbers them
        Assert.True(islandColumns > 0 && openColumns > islandColumns,
            $"{islandColumns} island columns, {openColumns} columns of open sky");

        // Islands stand outside every zone too, yet a zone core holds them more often than open sky does
        var cells = 3000 / SkyIslandConfig.IslandCellBlocks;
        int outside = 0, coreCells = 0, coreIslands = 0, openCells = 0, openIslands = 0;
        for (var gx = -cells; gx <= cells; gx++)
        for (var gz = -cells; gz <= cells; gz++)
        {
            var accepted = LegacySkyIslands.TryGetIsland(gx, gz, out var island);
            if (accepted && !SkyIslands.ZoneAt(island.CenterX, island.CenterZ).InZone) outside++;

            var zone = SkyIslands.ZoneAt((gx + 0.5f) * SkyIslandConfig.IslandCellBlocks,
                (gz + 0.5f) * SkyIslandConfig.IslandCellBlocks);
            if (zone.Weight >= 1f)
            {
                coreCells++;
                if (accepted) coreIslands++;
            }
            else if (!zone.InZone)
            {
                openCells++;
                if (accepted) openIslands++;
            }
        }

        Assert.True(outside > 0, "no island stands outside every zone");
        Assert.True(coreCells > 0 && openCells > 0, $"{coreCells} zone core cells, {openCells} open cells");
        Assert.True((float)coreIslands / coreCells > (float)openIslands / openCells,
            $"zone cores hold {coreIslands}/{coreCells} islands, open sky {openIslands}/{openCells}");

        // Two surviving zones keep the gap between their outlines
        var zones = new List<(float X, float Z, float R)>();
        for (var gx = -8; gx <= 8; gx++)
        for (var gz = -8; gz <= 8; gz++)
            if (SkyIslands.TryGetZone(gx, gz, out var x, out var z, out var r, out _))
                zones.Add((x, z, r));
        Assert.True(zones.Count > 1);
        for (var i = 0; i < zones.Count; i++)
        for (var j = i + 1; j < zones.Count; j++)
        {
            var d = Vector2.Distance(new Vector2(zones[i].X, zones[i].Z), new Vector2(zones[j].X, zones[j].Z));
            Assert.True(d >= zones[i].R + zones[j].R + SkyIslandConfig.ZoneGapBlocks, $"zones {i} and {j} crowd");
        }
    }

    [Fact]
    public void AFlyingPlayerAlwaysHasSeveralIslandsInView()
    {
        // The design requirement: anywhere in the band, a flying player sees several islands inside the
        // full-detail load radius (the far LOD draws none), or stands over island land
        var view = StreamingConfig.ChunkRadius * Chunk.Size;
        const int Several = 3;
        const float ServedShare = 0.85f;

        Span<SkyIsland> into = new SkyIsland[256];
        int points = 0, served = 0;
        for (var x = -3000; x <= 3000; x += SkyIslandConfig.IslandCellBlocks)
        for (var z = -3000; z <= 3000; z += SkyIslandConfig.IslandCellBlocks)
        {
            points++;
            if (SkyIslandGenerator.TryGetColumn(x, z, out _, out _))
            {
                served++;
                continue;
            }

            var count = SkyIslands.CollectIslands(x - view, z - view, x + view, z + view, into);
            var inView = 0;
            for (var k = 0; k < count; k++)
            {
                if (into[k].IsLandmass) continue;
                var dx = into[k].CenterX - x;
                var dz = into[k].CenterZ - z;
                if (dx * dx + dz * dz <= view * view) inView++;
            }
            if (inView >= Several) served++;
        }

        var share = (float)served / points;
        Assert.True(share >= ServedShare, $"only {share:P1} of {points} sky points have {Several} islands in view");
    }

    [Fact]
    public void CollectIslandsNeverOverflowsTheSharedBuffer()
    {
        // A chunk box and the sky ruin's grown box, over the origin's sky and a continent's
        var ruinMargin = StructureRegistry.MaxSize / 2 + 1;
        var origins = new List<(int X, int Z)> { (0, 0) };
        var nearest = float.MaxValue;
        var landmassCenter = (X: 0, Z: 0);
        for (var gx = -3; gx <= 3; gx++)
        for (var gz = -3; gz <= 3; gz++)
        {
            if (!SkyLandmasses.TryGetLandmass(gx, gz, out var landmass)) continue;
            var d = landmass.CenterX * landmass.CenterX + landmass.CenterZ * landmass.CenterZ;
            if (d >= nearest) continue;
            nearest = d;
            landmassCenter = ((int)landmass.CenterX, (int)landmass.CenterZ);
        }
        Assert.True(nearest < float.MaxValue, "no landmass near the origin");
        origins.Add(landmassCenter);

        Span<SkyIsland> into = new SkyIsland[4 * SkyIslands.MaxIslandsPerBox];
        var most = 0;
        foreach (var (ox, oz) in origins)
        for (var x0 = ox - 1024; x0 < ox + 1024; x0 += 2 * Chunk.Size)
        for (var z0 = oz - 1024; z0 < oz + 1024; z0 += 2 * Chunk.Size)
        {
            var chunk = SkyIslands.CollectIslands(x0, z0, x0 + Chunk.Size - 1, z0 + Chunk.Size - 1, into);
            var ruin = SkyIslands.CollectIslands(x0 - ruinMargin, z0 - ruinMargin, x0 + Chunk.Size - 1 + ruinMargin,
                z0 + Chunk.Size - 1 + ruinMargin, into);
            most = Math.Max(most, Math.Max(chunk, ruin));
        }

        Assert.True(most <= SkyIslands.MaxIslandsPerBox, $"{most} islands reach one box");
        Assert.True(most > 0);
    }

    [Fact]
    public void BiggerZonesAreRarerThanSmallerOnes()
    {
        var byTier = new int[SkyZone.BigTier + 1];
        for (var gx = -40; gx <= 40; gx++)
        for (var gz = -40; gz <= 40; gz++)
            if (SkyIslands.TryGetZone(gx, gz, out _, out _, out _, out var tier))
                byTier[tier]++;

        Assert.True(byTier[0] > byTier[1] && byTier[1] > byTier[2] && byTier[2] > 0,
            $"zones by tier: {string.Join(", ", byTier)}");
    }

    [Fact]
    public void ZoneAtIsAPureQueryWhoseCenterIsItsCore()
    {
        for (var gx = -6; gx <= 6; gx++)
        for (var gz = -6; gz <= 6; gz++)
        {
            if (!SkyIslands.TryGetZone(gx, gz, out var x, out var z, out var r, out var tier)) continue;

            var zone = SkyIslands.ZoneAt(x, z);
            Assert.Equal(zone, SkyIslands.ZoneAt(x, z));
            Assert.Equal(1f, zone.Weight);
            Assert.Equal(tier, zone.Tier);
            Assert.Equal(r, zone.Radius);

            // Just past the nominal radius is open sky: the gap keeps every other zone far away
            if (SkyLandmasses.TryFindInfluence(x + r + 1f, z, out _, out _)) continue; // a landmass and its fringe are a zone too
            Assert.False(SkyIslands.ZoneAt(x + r + 1f, z).InZone);
        }
    }

    [Fact]
    public void IslandsKeepTheirGapOrHangClearOfOneAnother()
    {
        var islands = IslandsNearOrigin(300);
        var stacked = 0;
        for (var i = 0; i < islands.Count; i++)
        for (var j = i + 1; j < islands.Count; j++)
        {
            var d = Vector2.Distance(new Vector2(islands[i].CenterX, islands[i].CenterZ),
                new Vector2(islands[j].CenterX, islands[j].CenterZ));
            if (d >= islands[i].Radius + islands[j].Radius + SkyIslandConfig.IslandGapBlocks) continue;

            // Crowding in plan: one hangs clear of the other, its vines and the other's flora headroom included
            stacked++;
            Assert.True(islands[i].Floor > islands[j].Ceiling || islands[j].Floor > islands[i].Ceiling,
                $"islands {islands[i]} and {islands[j]} crowd");
        }

        Assert.True(stacked > 0, "no two islands stack");
    }

    [Fact]
    public void LargerIslandsTakeSeveralShapesAndEveryShapeStaysInTheBand()
    {
        var shapes = new HashSet<SkyIslandShape>();
        foreach (var island in IslandsNearOrigin(400))
        {
            if (island.Radius < SkyIslandConfig.IslandShapeMinRadius) Assert.Equal(SkyIslandShape.Dome, island.Shape);
            shapes.Add(island.Shape);
        }

        Assert.Equal(Enum.GetValues<SkyIslandShape>().Length, shapes.Count);

        foreach (var shape in shapes)
        {
            var island = BiggestOfShape(shape);
            var r = (int)MathF.Ceiling(island.Radius);
            var held = 0;
            for (var x = (int)island.CenterX - r; x <= (int)island.CenterX + r; x++)
            for (var z = (int)island.CenterZ - r; z <= (int)island.CenterZ + r; z++)
            {
                if (!SkyIslandGenerator.TryGetColumn(island, x, z, out var bottom, out var top)) continue;

                held++;
                Assert.True(top >= island.BaseY && bottom < island.BaseY, $"{shape} ({x}, {z}) {bottom}..{top} about {island.BaseY}");
                Assert.True(bottom - SkyIslandConfig.SkyVineMaxLength >= island.Floor && island.Floor >= WorldGenerationConfig.SkyIslandBottomY,
                    $"{shape}: the vines under {bottom} leave its reach or the band");
                Assert.True(top + SkyIslandConfig.IslandFloraHeadroom <= island.Ceiling && island.Ceiling <= WorldGenerationConfig.SkyIslandTopY,
                    $"{shape}: the flora over {top} leaves its reach or the band");
            }

            Assert.True(held > 0, $"the {shape} island holds no column");
        }
    }

    [Fact]
    public void ALakeIslandHoldsItsWaterInsideItsRimAndRootsNoTreeInIt()
    {
        var island = BiggestOfShape(SkyIslandShape.Lake);
        var r = (int)MathF.Ceiling(island.Radius);
        var water = 0;
        for (var x = (int)island.CenterX - r; x <= (int)island.CenterX + r; x++)
        for (var z = (int)island.CenterZ - r; z <= (int)island.CenterZ + r; z++)
        {
            if (!SkyIslandGenerator.TryGetColumn(island, x, z, out _, out var top, out var level) || level == top) continue;
            for (var y = top + 1; y <= level; y++)
            {
                water++;
                // Every side of a lake cell but its top is more of the lake or the island itself, so it never flows
                foreach (var (nx, nz) in new[] { (x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1) })
                {
                    Assert.True(SkyIslandGenerator.TryGetColumn(island, nx, nz, out var nBottom, out var nTop, out var nLevel),
                        $"lake cell ({x}, {y}, {z}) opens onto the sky at ({nx}, {nz})");
                    Assert.True(nBottom <= y && (nTop >= y || nLevel >= y), $"lake cell ({x}, {y}, {z}) spills into ({nx}, {nz})");
                }
            }

            // No sky tree roots under the water
            var tree = SkyTrees.TreeOf(SkyTrees.CellOf(x), SkyTrees.CellOf(z));
            Assert.False(tree != null && tree.X == x && tree.Z == z, $"a sky tree roots in the lake at ({x}, {z})");
        }

        Assert.True(water > 0, $"the lake island {island} holds no water");
    }

    [Fact]
    public void TheOpenSkyHoldsLargeIslandsAndTheCrumbsDriftOnlyRoundALandmass()
    {
        int openSky = 0, crumbs = 0;
        for (var gx = -40; gx <= 40; gx++)
        for (var gz = -40; gz <= 40; gz++)
        for (var layer = 0; layer < LegacySkyIslands.Layers; layer++)
        {
            if (!LegacySkyIslands.TryGetIsland(gx, gz, out var island, layer)) continue;

            var small = island.Radius < SkyIslandConfig.IslandShapeMinRadius;
            if (!SkyLandmasses.TryFindInfluence(island.CenterX, island.CenterZ, out _, out var weight))
            {
                openSky++;
                Assert.False(small, $"a crumb {island} drifts in the open sky");
                continue;
            }

            if (small) crumbs++;
            else Assert.True(weight < 1f, $"a large island {island} stands inside a landmass's disc");
        }

        Assert.True(openSky > 0, "no island in the open sky");
        Assert.True(crumbs > 0, "no crumb round any landmass");
    }

    [Fact]
    public void ADomeIslandDomesOverAnUndersideThatTapersFromItsCoreToItsRim()
    {
        var island = BiggestOfShape(SkyIslandShape.Dome);
        float coreThickness = 0, rimThickness = 0, coreTop = 0, rimTop = 0;
        int core = 0, rim = 0;
        for (var a = 0; a < 32; a++)
        {
            var angle = a * MathF.Tau / 32;
            foreach (var (share, isCore) in new[] { (0.1f, true), (0.6f, false) })
            {
                var x = (int)MathF.Round(island.CenterX + MathF.Cos(angle) * island.Radius * share);
                var z = (int)MathF.Round(island.CenterZ + MathF.Sin(angle) * island.Radius * share);
                if (!SkyIslandGenerator.TryGetColumn(island, x, z, out var bottom, out var top)) continue;

                Assert.True(top >= island.BaseY && bottom < island.BaseY, $"({x}, {z}) {bottom}..{top} about {island.BaseY}");
                if (isCore)
                {
                    core++;
                    coreThickness += top - bottom;
                    coreTop += top;
                }
                else
                {
                    rim++;
                    rimThickness += top - bottom;
                    rimTop += top;
                }
            }
        }

        Assert.True(core > 0 && rim > 0);
        Assert.True(coreThickness / core > rimThickness / rim, "the underside does not taper");
        Assert.True(coreTop / core >= rimTop / rim, "the top does not dome");
    }

    [Fact]
    public void GeneratedSkyChunksEqualThePointQueryAcrossSeams()
    {
        var island = BiggestNearOrigin();
        var cx = (int)MathF.Floor(island.CenterX) >> Chunk.SizeShift;
        var cz = (int)MathF.Floor(island.CenterZ) >> Chunk.SizeShift;
        var islandBlocks = 0;
        var seaBlocks = 0;
        var layers = new List<int> { SkyIslandConfig.CloudSeaBottomY >> Chunk.SizeShift };
        for (var cy = (island.BaseY - (int)island.Depth - 14) >> Chunk.SizeShift;
             cy <= (island.BaseY + SkyIslandConfig.IslandFloraHeadroom + 8) >> Chunk.SizeShift; cy++)
            layers.Add(cy);

        for (var dcx = -1; dcx <= 0; dcx++)
        for (var dcz = -1; dcz <= 0; dcz++)
        foreach (var cy in layers)
        {
            var chunk = Generate(cx + dcx, cy, cz + dcz);
            Assert.True(chunk.IsBlockDataReady);
            var solid = 0;
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var wx = (cx + dcx) * Chunk.Size + x;
                var wy = cy * Chunk.Size + y;
                var wz = (cz + dcz) * Chunk.Size + z;
                var block = chunk.GetLocalBlock(x, y, z);
                // A ruin on the island owns its footprint cells; the point query knows nothing of it
                if (!RuinPlacement.SkyRuinOwns(wx, wy, wz)) Assert.Equal(ExpectedSky(wx, wy, wz), block);
                if (block == BlockType.Air) continue;
                solid++;
                if (block == CloudPatchGenerator.CloudBlock) seaBlocks++;
                else islandBlocks++;
            }

            // A chunk holding island or sea counts it, so it meshes like any other non-empty chunk
            Assert.Equal(solid, chunk.SolidCount);
        }

        Assert.True(islandBlocks > 0 && seaBlocks > 0, $"{islandBlocks} island and {seaBlocks} sea cells");
    }

    [Fact]
    public void TwoNeighboringChunkStampsEqualOneUnionStamp()
    {
        var island = BiggestNearOrigin();
        var x0 = ((int)MathF.Floor(island.CenterX) >> Chunk.SizeShift) * Chunk.Size;
        var z0 = ((int)MathF.Floor(island.CenterZ) >> Chunk.SizeShift) * Chunk.Size;
        var y0 = (island.BaseY >> Chunk.SizeShift) * Chunk.Size;

        // The union: every island reaching the 32-wide box, each column asked once over that list
        Span<SkyIsland> union = new SkyIsland[SkyIslands.MaxIslandsPerBox];
        var count = SkyIslands.CollectIslands(x0 - Chunk.Size, z0, x0 + Chunk.Size - 1, z0 + Chunk.Size - 1, union);
        Assert.True(count > 0);

        var written = 0;
        for (var half = -1; half <= 0; half++)
        {
            var blocks = new ushort[Volume];
            var chunkX0 = x0 + half * Chunk.Size;
            SkyIslandGenerator.Stamp(blocks, chunkX0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                for (var y = 0; y < Chunk.Size; y++)
                {
                    // The first island of the union to put a block in the cell keeps it
                    var expected = BlockType.Air;
                    foreach (var candidate in union[..count])
                    {
                        if (!SkyIslandGenerator.TryGetColumn(candidate, chunkX0 + x, z0 + z, out var bottom, out var top)) continue;
                        var palette = SkyBiomes.PaletteOfColumn(candidate, chunkX0 + x, z0 + z);
                        expected = SkyFlora.BlockAt(palette, chunkX0 + x, y0 + y, z0 + z, bottom, top);
                        if (expected != BlockType.Air) break;
                    }

                    Assert.Equal(expected, blocks[Chunk.Idx(x, y, z)]);
                    if (expected != BlockType.Air) written++;
                }
            }
        }

        Assert.True(written > 0);
    }

    [Fact]
    public void TheStampWritesOnlyAir()
    {
        var island = BiggestNearOrigin();
        var x0 = ((int)MathF.Floor(island.CenterX) >> Chunk.SizeShift) * Chunk.Size;
        var z0 = ((int)MathF.Floor(island.CenterZ) >> Chunk.SizeShift) * Chunk.Size;
        var y0 = (island.BaseY >> Chunk.SizeShift) * Chunk.Size;
        var marker = ContentRegistry.RequireBlock("glass").Id;
        var blocks = new ushort[Volume];
        Array.Fill(blocks, marker);
        SkyIslandGenerator.Stamp(blocks, x0, y0, z0);
        CloudSeaGenerator.Stamp(blocks, x0, SkyIslandConfig.CloudSeaBottomY, z0);
        // A sky tree writes over air and flora only, never over anything solid
        byte[]? state = null;
        for (var cy = y0; cy <= y0 + 2 * Chunk.Size; cy += Chunk.Size)
            SkyTrees.Stamp(blocks, ref state, x0, cy, z0);
        Assert.All(blocks, b => Assert.Equal(marker, b));
        Assert.Null(state);
    }

    [Fact]
    public void TheSkyFollowsTheWorldSeed()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
            var first = SkyCells();
            WorldSeed.Apply(WorldSeed.Default + 7);
            Assert.False(first.SetEquals(SkyCells()));
            WorldSeed.Apply(WorldSeed.Default);
            Assert.True(first.SetEquals(SkyCells()));
            Assert.NotEmpty(first);
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void ARepeatedBoxAnswersForTheCurrentSeedOnly()
    {
        // CollectIslands remembers a thread's recent boxes: asking one again must give what a fresh walk gives, and a
        // reseed must never be answered from the previous seed's islands
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
            var box = FirstBoxHoldingIslands();
            var first = Collect(box);
            Assert.Equal(first, Collect(box));

            WorldSeed.Apply(WorldSeed.Default + 7);
            var reseeded = Collect(box);
            Assert.NotEqual(first, reseeded);
            Assert.Equal(reseeded, Collect(box));

            WorldSeed.Apply(WorldSeed.Default);
            Assert.Equal(first, Collect(box));
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void AnIslandStampDoesNotDependOnWhatTheThreadStampedBefore()
    {
        // The stamp keeps a thread's island column shapes from one chunk of a column to the next (SkyColumnShapes): the
        // band must come out the same in any order, after another column, and after a reseed and back
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
            var (x0, z0) = FirstBoxHoldingIslands();
            var fresh = BandStamps(x0, z0, ascending: true, otherColumnBetween: true);
            Assert.Contains(fresh, b => b != BlockType.Air);
            Assert.Equal(fresh, BandStamps(x0, z0, ascending: true, otherColumnBetween: false));
            Assert.Equal(fresh, BandStamps(x0, z0, ascending: false, otherColumnBetween: false));

            WorldSeed.Apply(WorldSeed.Default + 7);
            var reseeded = BandStamps(x0, z0, ascending: true, otherColumnBetween: true);
            Assert.Equal(reseeded, BandStamps(x0, z0, ascending: true, otherColumnBetween: false));

            WorldSeed.Apply(WorldSeed.Default);
            Assert.Equal(fresh, BandStamps(x0, z0, ascending: true, otherColumnBetween: false));
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    // The island stamps of every chunk of column (x0, z0)'s island band, in band order whatever the stamping order
    private static ushort[] BandStamps(int x0, int z0, bool ascending, bool otherColumnBetween)
    {
        var lo = WorldGenerationConfig.SkyIslandBottomY >> Chunk.SizeShift;
        var hi = WorldGenerationConfig.SkyIslandTopY >> Chunk.SizeShift;
        var band = new ushort[(hi - lo + 1) * Volume];
        var scratch = new ushort[Volume];
        for (var i = 0; i <= hi - lo; i++)
        {
            var cy = ascending ? lo + i : hi - i;
            if (otherColumnBetween) SkyIslandGenerator.Stamp(new ushort[Volume], x0 + 4096, cy * Chunk.Size, z0);
            Array.Clear(scratch);
            SkyIslandGenerator.Stamp(scratch, x0, cy * Chunk.Size, z0);
            scratch.CopyTo(band, (cy - lo) * Volume);
        }

        return band;
    }

    private static (int X, int Z) FirstBoxHoldingIslands()
    {
        for (var x = 0; x < 4096; x += Chunk.Size)
            if (Collect((x, 0)).Length > 0) return (x, 0);
        throw new InvalidOperationException("no sky island reaches the first 4096 blocks of the x axis");
    }

    private static SkyIsland[] Collect((int X, int Z) box)
    {
        Span<SkyIsland> islands = new SkyIsland[SkyIslands.MaxIslandsPerBox];
        var count = SkyIslands.CollectIslands(box.X, box.Z, box.X + Chunk.Size - 1, box.Z + Chunk.Size - 1, islands);
        return islands[..count].ToArray();
    }

    /// <summary>The island centers and the cloud sea columns over a fixed patch of the sky.</summary>
    private static HashSet<(int, int, int)> SkyCells()
    {
        var set = new HashSet<(int, int, int)>();
        for (var gx = -20; gx <= 20; gx++)
        for (var gz = -20; gz <= 20; gz++)
            if (LegacySkyIslands.TryGetIsland(gx, gz, out var island))
                set.Add(((int)island.CenterX, island.BaseY, (int)island.CenterZ));
        for (var x = 0; x < 256; x += 8)
        for (var z = 0; z < 256; z += 8)
            if (CloudSeaGenerator.TryGetColumn(x, z, out var bottom, out var top))
                set.Add((x, bottom - top, z));
        return set;
    }
}
