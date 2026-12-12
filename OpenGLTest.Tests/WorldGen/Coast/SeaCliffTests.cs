using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Coast;

/// <summary>
/// The sea cliffs' rules (<see cref="SeaCliffs"/>, <see cref="SeaCliffSites"/>, <see cref="SeaCliffCarver"/>): the
/// identity off the cliff coast, a sheer face on the ocean biome's line with no dry pit and no beach, sites that are a
/// pure function of cell and seed, a carver whose point twin answers what the stamp hollows, still grotto water, land
/// headlands with an opening under them, a clearing open to the sky behind a passage, and trees kept off the hollows.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SeaCliffTests
{
    private const int Sea = WorldGenerationConfig.SeaLevel;

    [Fact]
    public void ShapeIsTheIdentityInALegacyWorldAndInTheSpawnClearing()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            foreach (var (x, z) in SamplePoints())
                Assert.Equal(17.25f, SeaCliffs.Shape(x, z, 17.25f, 0.3f, 0.3f));

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            Assert.Equal(0f, SeaCliffs.Region(0f, 0f, 0.3f));
            Assert.Equal(4.5f, SeaCliffs.Shape(0f, 0f, 4.5f, 0.3f, 0.3f));
            Assert.Equal(0.5f, SeaCliffs.WithHeadlands(0f, 0f, 0.5f));
            // Far inland (weight 0) and far out at sea the cliff never reaches
            foreach (var (x, z) in SamplePoints())
            {
                Assert.Equal(9f, SeaCliffs.Shape(x, z, 9f, 0f, 0f));
                Assert.Equal(-50f, SeaCliffs.Shape(x, z, -50f, 0.9f, 0.9f));
            }
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void ACliffCoastRisesSheerOnTheOceanLineWithNoDryPitAndNoBeach()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var checkedSites = 0;
            foreach (var site in Sites(SeaCliffSiteKind.SeaCave, SeaCliffSiteKind.CarveIn, SeaCliffSiteKind.Through))
            {
                checkedSites++;
                // Walk the normal through the face beside the site (clear of its own hollows)
                var ox = site.X - site.DirZ * (site.Reach + 4f);
                var oz = site.Z + site.DirX * (site.Reach + 4f);
                var landTop = int.MinValue;
                var seaFloor = int.MaxValue;
                for (var s = -12; s <= 12; s++)
                {
                    var x = (int)MathF.Floor(ox + site.DirX * s);
                    var z = (int)MathF.Floor(oz + site.DirZ * s);
                    // Only where the cliff coast holds fully: its fringe eases back into the plain beach
                    if (RegionAt(x, z) < 0.95f) continue;
                    var height = HeightAt(x, z, out var column, out var li);
                    var biome = TerrainGenerator.BiomeAt(x, z);
                    if (biome == Biome.Ocean)
                    {
                        // Under the sea (the beach band has drowned), holding sea water
                        Assert.True(height < Sea, $"ocean column ({x}, {z}) stands at {height}");
                        Assert.Equal(Sea, column.WaterLevel[li]);
                        if (s >= -4) seaFloor = Math.Min(seaFloor, height);
                    }
                    else
                    {
                        // Land of the cliff is dry ground over the sea, never a pit under it
                        Assert.True(height > Sea, $"land column ({x}, {z}) stands at {height}");
                        if (s <= 4) landTop = Math.Max(landTop, height);
                    }
                }
                if (landTop != int.MinValue && seaFloor != int.MaxValue)
                    Assert.True(landTop - Sea >= SeaCliffConfig.MinTop * 0.5f,
                        $"face beside the site at ({site.X}, {site.Z}) is only {landTop} high");
            }
            Assert.True(checkedSites > 0);
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void SitesAreAPureFunctionOfTheirCellAndTheSeed()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var first = SiteWindow();
            WorldSeed.Apply(WorldSeed.Default + 7, WorldGenProfile.Dynamic);
            var other = SiteWindow();
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            Assert.NotEmpty(first);
            Assert.Equal(first, SiteWindow());
            Assert.NotEqual(first, other);
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void EveryKindHasItsOpeningAndTheStampHollowsWhatThePointTwinSays()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            foreach (var kind in new[] { SeaCliffSiteKind.Arch, SeaCliffSiteKind.SeaCave, SeaCliffSiteKind.CarveIn, SeaCliffSiteKind.Through })
            {
                var site = FirstSite(kind);
                var (x, z) = OpeningColumn(site);
                var height = HeightAt(x, z, out var column, out var li);
                Assert.True(SeaCliffCarver.CarvesAt(x, Sea, z, column, li), $"{kind} at ({site.X}, {site.Z}) has no water opening");
                Assert.True(SeaCliffCarver.CarvesAt(x, Sea + 1, z, column, li), $"{kind} at ({site.X}, {site.Z}) has no air opening");
                if (kind != SeaCliffSiteKind.Through)
                {
                    // A roof stands over the opening: its top cell holds
                    Assert.False(SeaCliffCarver.CarvesAt(x, height, z, column, li));
                    Assert.NotEqual(Biome.Ocean, TerrainGenerator.BiomeAt(x, z));
                }

                var chunk = Generate(x, Sea, z);
                for (var lx = 0; lx < Chunk.Size; lx++)
                for (var lz = 0; lz < Chunk.Size; lz++)
                for (var ly = 0; ly < Chunk.Size; ly++)
                {
                    int wx = ((int)chunk.Position.X << Chunk.SizeShift) + lx, wz = ((int)chunk.Position.Z << Chunk.SizeShift) + lz;
                    var wy = ((int)chunk.Position.Y << Chunk.SizeShift) + ly;
                    var cli = (lx << Chunk.SizeShift) | lz;
                    if (wy > Sea || !SeaCliffCarver.CarvesAt(wx, wy, wz, column, cli)) continue;
                    var id = chunk.Storage.Get(Chunk.Idx(lx, ly, lz));
                    // Sea water, or the cold sea's ice on its surface cell
                    var frozen = wy == Sea && id == ContentRegistry.RequireBlock("ice").Id;
                    Assert.True(id == TerrainGenerator.SeaBlock || frozen, $"{kind}: ({wx}, {wy}, {wz}) holds block {id}");
                    // Still water: no open air beside or under it at load, so nothing flows
                    foreach (var (dx, dy, dz) in Neighbors)
                    {
                        int nx = lx + dx, ny = ly + dy, nz = lz + dz;
                        if ((nx | ny | nz) < 0 || nx >= Chunk.Size || ny >= Chunk.Size || nz >= Chunk.Size) continue;
                        Assert.True(chunk.Storage.Get(Chunk.Idx(nx, ny, nz)) != BlockType.Air,
                            $"{kind}: air at ({wx + dx}, {wy + dy}, {wz + dz}) beside the water at ({wx}, {wy}, {wz})");
                    }
                }
            }
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void TheCaveDressingLeavesTheSeaHollowsBare()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var web = ContentRegistry.RequireBlock("cobweb").Id;
            var pot = ContentRegistry.RequireBlock("clay_pot").Id;
            var urn = ContentRegistry.RequireBlock("clay_urn").Id;
            var open = 0;
            foreach (var kind in new[] { SeaCliffSiteKind.Arch, SeaCliffSiteKind.SeaCave, SeaCliffSiteKind.CarveIn, SeaCliffSiteKind.Through })
            {
                var (x, z) = OpeningColumn(FirstSite(kind));
                for (var cy = 0; cy <= 2; cy++)
                {
                    var chunk = Generate(x, cy << Chunk.SizeShift, z);
                    int x0 = (int)chunk.Position.X << Chunk.SizeShift, z0 = (int)chunk.Position.Z << Chunk.SizeShift;
                    var column = ColumnCache.Get((int)chunk.Position.X, (int)chunk.Position.Z);
                    for (var lx = 0; lx < Chunk.Size; lx++)
                    for (var lz = 0; lz < Chunk.Size; lz++)
                    for (var ly = 0; ly < Chunk.Size; ly++)
                    {
                        var id = chunk.Storage.Get(Chunk.Idx(lx, ly, lz));
                        var li = (lx << Chunk.SizeShift) | lz;
                        var wy = (cy << Chunk.SizeShift) + ly;
                        if (id == BlockType.Air && SeaCliffCarver.CarvesAt(x0 + lx, wy, z0 + lz, column, li)) open++;
                        if (id != web && id != pot && id != urn) continue;
                        Assert.False(SeaCliffCarver.HollowsAtOrBeside(column, x0 + lx, wy, z0 + lz, li),
                            $"{kind}: cave dressing at ({x0 + lx}, {wy}, {z0 + lz}) in the daylight of a sea hollow");
                    }
                }
            }
            Assert.True(open > 0);
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void AGrottoFloorGlowsInPatchesAndOnlyUnderItsWater()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var site = FirstSite(SeaCliffSiteKind.SeaCave);
            var glow = ContentRegistry.RequireBlock("glow_moss").Id;
            int glowing = 0, floor = 0;
            var center = (X: site.X + site.DirX * site.Length, Z: site.Z + site.DirZ * site.Length);
            int cx0 = ((int)MathF.Floor(center.X) >> Chunk.SizeShift) - 1, cz0 = ((int)MathF.Floor(center.Z) >> Chunk.SizeShift) - 1;
            for (var cx = cx0; cx <= cx0 + 2; cx++)
            for (var cz = cz0; cz <= cz0 + 2; cz++)
            {
                var chunk = Generate(cx << Chunk.SizeShift, Sea - 1, cz << Chunk.SizeShift);
                var column = ColumnCache.Get(cx, cz);
                for (var lx = 0; lx < Chunk.Size; lx++)
                for (var lz = 0; lz < Chunk.Size; lz++)
                for (var ly = 0; ly < Chunk.SizeMask; ly++)
                {
                    int wx = (cx << Chunk.SizeShift) + lx, wz = (cz << Chunk.SizeShift) + lz;
                    var wy = ((int)chunk.Position.Y << Chunk.SizeShift) + ly;
                    var li = (lx << Chunk.SizeShift) | lz;
                    // Only the grotto's own reach, clear of the open sea's habitats
                    var t = site.Along(wx, wz);
                    if (t < 0f || t > site.Length + site.Radius) continue;
                    var waterOver = SeaCliffCarver.CarvesAt(wx, wy + 1, wz, column, li);
                    var id = chunk.Storage.Get(Chunk.Idx(lx, ly, lz));
                    if (id == glow)
                    {
                        glowing++;
                        Assert.True(waterOver, $"glow moss at ({wx}, {wy}, {wz}) lies under no grotto water");
                    }
                    else if (waterOver && !SeaCliffCarver.CarvesAt(wx, wy, wz, column, li)) floor++;
                }
            }
            // Patches: some of the floor, never all of it
            Assert.True(glowing > 0, "the grotto floor never glows");
            Assert.True(floor > 0, "the whole grotto floor glows");
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void AClearingOpensToTheSkyBehindItsPassageAndNoTreeRootsOverItsPool()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var site = FirstSite(SeaCliffSiteKind.Through);
            int cx = (int)MathF.Floor(site.ClearingX), cz = (int)MathF.Floor(site.ClearingZ);
            Assert.Equal(Sea + 1, HeightAt(cx, cz, out _, out _));
            Assert.NotEqual(Biome.Ocean, TerrainGenerator.BiomeAt(cx, cz));
            // The plateau stands round the clearing, well over its floor
            var beyondX = (int)MathF.Floor(cx + site.DirX * (site.Radius + SeaCliffConfig.ClearingWall + 6f));
            var beyondZ = (int)MathF.Floor(cz + site.DirZ * (site.Radius + SeaCliffConfig.ClearingWall + 6f));
            Assert.True(HeightAt(beyondX, beyondZ, out _, out _) > Sea + 8);

            var poolT = site.Length + SeaCliffConfig.ClearingPoolRadius - 1f;
            int px = (int)MathF.Floor(site.X + site.DirX * poolT), pz = (int)MathF.Floor(site.Z + site.DirZ * poolT);
            var height = HeightAt(px, pz, out var column, out var li);
            Assert.True(SeaCliffCarver.CarvesAt(px, height, pz, column, li));
            Assert.False(TreeFooting.GroundHolds(TreeSpeciesRegistry.TryGet("oak")!, px, height + 1, pz));
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static List<SeaCliffSite> SiteWindow()
    {
        var sites = new List<SeaCliffSite>();
        for (var gx = -20; gx <= 20; gx++)
        for (var gz = -20; gz <= 20; gz++)
        {
            var site = SeaCliffSites.SiteAt(gx, gz);
            if (site.Exists) sites.Add(site);
        }
        return sites;
    }

    // How strongly the cliff coast holds at a column, read from the weight every consumer reads
    private static float RegionAt(int x, int z) =>
        SeaCliffs.Region(x, z, BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _));

    private static readonly (int, int, int)[] Neighbors = [(1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, -1, 0)];

    // A column inside the kind's opening, at the waterline
    private static (int X, int Z) OpeningColumn(in SeaCliffSite site)
    {
        var t = site.Kind switch
        {
            // Along the headland, seaward, to the opening's middle
            SeaCliffSiteKind.Arch => -(site.Length - SeaCliffConfig.ArchTipRock - site.Span),
            // In the chamber, off the skylight shaft over its middle
            SeaCliffSiteKind.SeaCave => site.Length - site.Radius * 0.5f,
            SeaCliffSiteKind.CarveIn => site.Span * 0.3f,
            _ => site.Length * 0.5f,
        };
        return ((int)MathF.Floor(site.X + site.DirX * t), (int)MathF.Floor(site.Z + site.DirZ * t));
    }

    private static Chunk Generate(int x, int y, int z)
    {
        var chunk = new Chunk(null!, new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift),
            generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        return chunk;
    }

    private static int HeightAt(int x, int z, out ColumnData column, out int index)
    {
        column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        index = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        return column.Heights[index];
    }

    private static SeaCliffSite FirstSite(SeaCliffSiteKind kind)
    {
        foreach (var site in Sites(kind)) return site;
        throw new InvalidOperationException($"no {kind} site near the origin");
    }

    // The sites of the given kinds in a window round the origin, nearest cells first
    private static IEnumerable<SeaCliffSite> Sites(params SeaCliffSiteKind[] kinds)
    {
        for (var r = 0; r <= 40; r++)
        for (var gx = -r; gx <= r; gx++)
        for (var gz = -r; gz <= r; gz++)
        {
            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != r) continue;
            var site = SeaCliffSites.SiteAt(gx, gz);
            if (Array.IndexOf(kinds, site.Kind) >= 0) yield return site;
        }
    }

    private static IEnumerable<(float X, float Z)> SamplePoints()
    {
        for (var k = 0; k < 64; k++) yield return (k * 173.3f - 5000f, k * -311.7f + 7000f);
    }
}
