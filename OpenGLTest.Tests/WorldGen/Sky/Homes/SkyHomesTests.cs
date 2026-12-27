using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Structures;
using VoxelEngine.Simulation.SkyFauna;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Sky.Homes;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Structures.Citadels;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky.Homes;

/// <summary>
/// Where the sky people's homes stand (<see cref="SkyHomes"/>): most cells of the sky hold one, a hamlet has homes enough,
/// a gate and at most one powered set, every building stands on land and every path is walked without a jump of more than
/// a stair, nothing grows in a home and no home meets a lake, an orchard, a citadel, a garden or a ruin, the stamp equals
/// the point query across chunk seams, and a Legacy world has none.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyHomesTests
{
    private const int Cells = 2;

    public SkyHomesTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    private static List<SkyHomeSite> Homes()
    {
        var sites = new List<SkyHomeSite>();
        for (var cx = -Cells; cx < Cells; cx++)
        for (var cz = -Cells; cz < Cells; cz++)
            if (SkyHomes.HomeOf(cx, cz) is { } site) sites.Add(site);
        return sites;
    }

    private static List<SkyHomeSite> Hamlets()
    {
        var sites = new List<SkyHomeSite>();
        for (var cx = -1; cx < 1; cx++)
        for (var cz = -1; cz < 1; cz++)
            if (SkyHomes.HamletOf(cx, cz) is { } site) sites.Add(site);
        return sites;
    }

    private static List<SkyHomeSite> Sites() => [.. Homes(), .. Hamlets()];

    private static bool IsLand(int x, int y, int z)
    {
        Span<(int Bottom, int Top)> spans = stackalloc (int Bottom, int Top)[SkyIslandGenerator.MaxSpans];
        foreach (var (bottom, top) in spans[..SkyIslandGenerator.CollectSpans(x, z, spans, y, y)])
            if (y >= bottom && y <= top) return true;
        return false;
    }

    [Fact]
    public void MostOfTheSkyHasAHomeNearAndAHamletFartherOff()
    {
        Assert.True(Homes().Count >= 3 * Cells * Cells, "a cell in four or more holds nobody's home");
        Assert.True(Hamlets().Count >= 2, "hardly a cell holds a hamlet");
        // All of them only depend on the seed and the cell
        var before = Sites().Select(s => (s.Kind, s.X, s.Y, s.Z, s.Buildings.Count)).ToArray();
        SkyHomes.ResetCache();
        Assert.Equal(before, Sites().Select(s => (s.Kind, s.X, s.Y, s.Z, s.Buildings.Count)));
    }

    [Fact]
    public void AHamletHasHomesAGateAndAtMostOnePoweredSet()
    {
        var spinning = Enumerable.Range(0, BlockType.ById.Length).Where(id => BlockType.ById[id]?.Name == "windmill").Select(id => (ushort)id).ToHashSet();
        foreach (var hamlet in Hamlets())
        {
            var homes = hamlet.Buildings.Count(b => Cells3(b).Any(c => BlockType.ById[StructureCell.BlockOf(c.Cell)]?.Chest is { HasLoot: true })
                                                    && b.Template != SkyHomeTemplates.Pavilion);
            Assert.True(homes >= SkyHomeConfig.HamletMinHomes);
            Assert.Contains(hamlet.Buildings, b => b.Template == SkyHomeTemplates.Gate);
            Assert.InRange(hamlet.Buildings.Count(b => Cells3(b).Any(c => spinning.Contains(StructureCell.BlockOf(c.Cell)))), 0, 1);
        }
    }

    [Fact]
    public void EveryLoneHomeHoldsALootChest()
    {
        foreach (var home in Homes().Where(h => h.Kind == SkyHomeSiteKind.Home))
            Assert.Contains(Cells3(home.Buildings[0]), c => BlockType.ById[StructureCell.BlockOf(c.Cell)]?.Chest is { HasLoot: true });
    }

    private static IEnumerable<(int X, int Y, int Z, int Cell)> Cells3(PlacedStructure b)
    {
        for (var y = 0; y < b.Template.Height; y++)
        for (var x = 0; x < b.Template.Size; x++)
        for (var z = 0; z < b.Template.Size; z++)
            if (b.Template.CellAt(b.Turns, x, y, z) is > 0 and var cell) yield return (b.MinX + x, b.OriginY + y, b.MinZ + z, cell);
    }

    [Fact]
    public void ABuildingStandsOnTheLandOrOnAFootDownToIt()
    {
        foreach (var site in Sites())
        foreach (var b in site.Buildings)
        {
            var foot = b.OriginY + b.Template.Home!.FootLayer;
            var stood = 0;
            for (var lx = 0; lx < b.Template.Size; lx++)
            for (var lz = 0; lz < b.Template.Size; lz++)
            {
                if (!SkyHomeSite.IsFooted(b.Template, b.Turns, lx, lz)) continue;
                int x = b.MinX + lx, z = b.MinZ + lz, y = foot;
                // Down through what the site itself puts there to the island
                while (y > foot - 16 && !IsLand(x, y, z) && site.CellAt(x, y, z) > 0) y--;
                if (IsLand(x, y, z)) stood++;
                else Assert.True(b.Template == SkyHomeTemplates.CliffHouse, $"{b.Template.Name} hangs in the air at ({x}, {y}, {z})");
            }
            Assert.True(stood > 0, $"{b.Template.Name} touches no land");
        }
    }

    // The heights a column of path is stood on at its edge toward (dx, dz): a stair is a block high where it rises to, half
    // a block at its foot and both along its sides
    private static float[] TopsAt(SkyHomePath path, int dx, int dz)
    {
        if (path.Step == StructureCell.None) return [path.Y + 1f];
        var (upX, upZ) = StructureCell.StateOf(path.Step) switch { 0 => (0, -1), 1 => (0, 1), 2 => (-1, 0), _ => (1, 0) };
        return (upX * dx + upZ * dz) switch { > 0 => [path.Y + 2f], < 0 => [path.Y + 1.5f], _ => [path.Y + 1.5f, path.Y + 2f] };
    }

    [Fact]
    public void APathIsWalkedStairByStair()
    {
        var paths = 0;
        foreach (var site in Sites())
        {
            var walked = new Dictionary<(int X, int Z), SkyHomePath>();
            for (var x = site.MinX; x <= site.MaxX; x++)
            for (var z = site.MinZ; z <= site.MaxZ; z++)
                if (site.PathAt(x, z) is { } path)
                    walked[(x, z)] = path;
            if (walked.Count == 0) continue;
            paths++;
            // From where one arrives, by steps of half a block, to the front of every building that has a front
            var open = new Queue<(int X, int Z)>([(site.X, site.Z)]);
            // A gate stands across its path: in at the front is out at the back
            var gates = site.Buildings.Where(b => b.Template == SkyHomeTemplates.Gate)
                .Select(b => (Front: SkyHomeBuilder.EntranceOf(b), Back: SkyHomeBuilder.EntranceOf(b, back: true))).ToArray();
            var seen = new HashSet<(int, int)>();
            while (open.TryDequeue(out var at))
            {
                if (!seen.Add(at)) continue;
                foreach (var (front, back) in gates)
                    if (at == front) open.Enqueue(back);
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    var next = (at.X + dx, at.Z + dz);
                    if (walked.TryGetValue(at, out var here) && walked.TryGetValue(next, out var there)
                                                             && TopsAt(here, dx, dz).Any(a => TopsAt(there, -dx, -dz).Any(b => MathF.Abs(a - b) <= 0.5f)))
                        open.Enqueue(next);
                }
            }
            foreach (var b in site.Buildings.Where(b => b.Template.Home!.Entrance(0) != null && site.Kind != SkyHomeSiteKind.Home))
                Assert.True(seen.Contains(SkyHomeBuilder.EntranceOf(b)), $"no path to {b.Template.Name} in the {site.Kind} at ({site.X}, {site.Y}, {site.Z})");
        }
        Assert.True(paths > 0);
    }

    [Fact]
    public void AHomeKeepsClearOfLakesOrchardsCitadelsGardensRuinsAndOtherHomes()
    {
        var sites = Sites();
        foreach (var site in sites)
        {
            Assert.False(SkyCitadels.Meets(site.MinX, site.MinY, site.MinZ, site.MaxX, site.MaxY, site.MaxZ));
            Assert.False(GardenPlacement.Meets(site.MinX, site.MinY, site.MinZ, site.MaxX, site.MaxY, site.MaxZ));
            Assert.DoesNotContain(sites, other => other != site && other.Meets(site.MinX, site.MinY, site.MinZ, site.MaxX, site.MaxY, site.MaxZ));
            var islands = new List<SkyIsland>();
            SkyIslands.CollectIslands(site.MinX, site.MinZ, site.MaxX, site.MaxZ, islands, site.MinY, site.MaxY);
            foreach (var island in islands)
            {
                if (RuinPlacement.TryFindSkySite(island, out var ruin, out var turns, out var rx, out var rz, out var top))
                {
                    var placed = new PlacedStructure(ruin, turns, rx, top + 1 - ruin.GroundLayer, rz);
                    Assert.False(site.Meets(placed.MinX, placed.OriginY, placed.MinZ, placed.MaxX, placed.OriginY + ruin.Height, placed.MaxZ));
                }
                // The island under the home is none with a lake or an orchard
                if (island.Plan is { } plan && plan.Body.TryTop(site.Buildings[0].X, site.Buildings[0].Z, out var span)
                                            && span.Top >= site.MinY && span.Top <= site.MaxY)
                    Assert.Equal(SkyIslandFeature.None, plan.Body.Feature);
            }
        }
    }

    [Fact]
    public void NothingGrowsInAHome()
    {
        var planted = 0;
        var site = Sites().OrderByDescending(s => s.Buildings.Count).First();
        for (var x = site.MinX; x <= site.MaxX; x++)
        for (var z = site.MinZ; z <= site.MaxZ; z++)
        for (var y = site.MinY; y <= site.MaxY; y++)
        {
            var block = SkyIslandGenerator.BlockAt(x, y, z);
            var grows = block != BlockType.Air && !IsLand(x, y, z);
            if (site.Covers(x, y, z)) Assert.False(grows, $"a plant or vine at ({x}, {y}, {z}) in the {site.Kind}");
            else if (grows) planted++;
        }
        Assert.True(planted > 0, "no plant anywhere about: the check proves nothing");

        // And no tree puts a log, a branch or a leaf there
        var x0 = VoxelCoords.WorldToChunk(site.MinX);
        for (var cx = x0; cx <= VoxelCoords.WorldToChunk(site.MaxX); cx++)
        for (var cz = VoxelCoords.WorldToChunk(site.MinZ); cz <= VoxelCoords.WorldToChunk(site.MaxZ); cz++)
        for (var cy = VoxelCoords.WorldToChunk(site.MinY); cy <= VoxelCoords.WorldToChunk(site.MaxY); cy++)
        {
            var blocks = new ushort[Chunk.BlockCount];
            byte[]? state = null;
            SkyTrees.Stamp(blocks, ref state, cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
                if (blocks[Chunk.Idx(x, y, z)] != BlockType.Air)
                    Assert.False(site.Covers(cx * Chunk.Size + x, cy * Chunk.Size + y, cz * Chunk.Size + z), "a tree in a home");
        }
    }

    [Fact]
    public void TheStampEqualsThePointQueryAcrossChunkSeams()
    {
        const ushort sentinel = 1;
        var blocks = new ushort[Chunk.BlockCount];
        foreach (var site in new[] { Hamlets()[0], Homes()[0] })
        {
            var wrote = 0;
            for (var x0 = (site.MinX & ~Chunk.SizeMask) - Chunk.Size; x0 <= site.MaxX + Chunk.Size; x0 += Chunk.Size)
            for (var z0 = (site.MinZ & ~Chunk.SizeMask) - Chunk.Size; z0 <= site.MaxZ + Chunk.Size; z0 += Chunk.Size)
            for (var y0 = (site.MinY & ~Chunk.SizeMask) - Chunk.Size; y0 <= site.MaxY + Chunk.Size; y0 += Chunk.Size)
            {
                Array.Fill(blocks, sentinel);
                byte[]? state = null;
                SkyHomes.Stamp(blocks, ref state, x0, y0, z0);
                for (var x = 0; x < Chunk.Size; x++)
                for (var y = 0; y < Chunk.Size; y++)
                for (var z = 0; z < Chunk.Size; z++)
                {
                    var i = Chunk.Idx(x, y, z);
                    var cell = SkyHomes.CellAt(x0 + x, y0 + y, z0 + z);
                    if (cell >= 0) wrote++;
                    Assert.Equal(cell >= 0 ? StructureCell.BlockOf(cell) : sentinel, blocks[i]);
                    Assert.Equal(cell >= 0 ? StructureCell.StateOf(cell) : 0, state?[i] ?? 0);
                }
            }
            Assert.True(wrote > 0);
        }
    }

    [Fact]
    public void TheLocatorFindsTheNearestOfEachKind()
    {
        foreach (var kind in new[] { SkyHomeSiteKind.Home, SkyHomeSiteKind.Hamlet })
        {
            var rings = kind == SkyHomeSiteKind.Hamlet ? 1 : 2;
            Assert.True(StructureLocator.TryFindSkyHome(kind, 30, -40, rings, out var found));
            Assert.All(Sites().Where(s => s.Kind == kind),
                s => Assert.True(found.Distance <= Math.Sqrt(Math.Pow(s.X - 30, 2) + Math.Pow(s.Z + 40, 2)) + 1e-6));
            // One lands on something to stand on
            Assert.True(SkyHomes.CellAt(found.LandX, found.LandFeetY - 1, found.LandZ) > 0 || IsLand(found.LandX, found.LandFeetY - 1, found.LandZ));
        }
    }

    [Fact]
    public void AFoxIsDrawnToABellOrGateNearbyAndNotToOneFarOff()
    {
        foreach (var site in Sites())
        foreach (var shrine in site.Buildings.Where(b => b.Template == SkyHomeTemplates.Pavilion || b.Template == SkyHomeTemplates.Gate))
        {
            var beside = new Vector3(shrine.X + 10.5f, shrine.GroundY + 2f, shrine.Z + 0.5f);
            Assert.True(FoxPlace.TryAtShrine(new StubTarget(beside), out var place));
            // This one, or another nearer still
            Assert.True(Vector3.Distance(place.Origin.Eye, beside) <= 11f);
            Assert.False(FoxPlace.TryAtShrine(new StubTarget(beside with { Y = beside.Y - 1000f }), out _));
        }
    }

    [Fact]
    public void AGeneratedChunkSealsTheHomesChest()
    {
        var home = Homes().First(h => h.Kind == SkyHomeSiteKind.Home);
        var (x, y, z, _) = Cells3(home.Buildings[0]).First(c => BlockType.ById[StructureCell.BlockOf(c.Cell)]?.Chest is { HasLoot: true });
        var manager = new ChunkManager(null!);
        manager.QueueChunk(new Vector3(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(y), VoxelCoords.WorldToChunk(z)));
        Assert.True(manager.TryGetCell(x, y, z, out var id, out var state));
        Assert.True(BlockType.ById[id]!.Chest is { HasLoot: true });
        Assert.NotEqual(0, state & VoxelEngine.Content.Blocks.ChestProfile.SealedBit);
    }

    [Fact]
    public void ALegacyWorldHasNone()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        try
        {
            Assert.Empty(Sites());
            Assert.False(StructureLocator.TryFindSkyHome(SkyHomeSiteKind.Home, 0, 0, 2, out _));
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        }
    }
}
