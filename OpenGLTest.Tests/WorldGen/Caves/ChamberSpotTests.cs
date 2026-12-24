using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Chambers;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// Chambers reach every depth band: under the default Dynamic seed, the site cells round the origin hold chambers in
/// the shallow, middle and deep bands. It prints each one found (its floor center, size, themes, links and an open eye
/// over its floor), which is where <c>visual-examples/cave-shapes.json</c> films. In the "Worldgen seed" collection
/// because it reseeds.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ChamberSpotTests
{
    private static readonly (int Top, int Bottom)[] Bands = [(-40, -150), (-150, -300), (-300, -500)];
    private const int CellReach = 4;

    private readonly ITestOutputHelper _output;

    public ChamberSpotTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
    }

    [Fact]
    public void EveryDepthBandHoldsChambers()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try
        {
            var sites = new List<ChamberSite>();
            for (var cx = -CellReach; cx <= CellReach; cx++)
            for (var cz = -CellReach; cz <= CellReach; cz++)
            for (var cy = -8; cy <= 1; cy++)
                if (ChamberSites.TryGetSite(cx, cy, cz, out var site)) sites.Add(site);

            foreach (var site in sites.OrderByDescending(s => s.Main.Radius))
            {
                var m = site.Main;
                var eye = Eye(site);
                var kinds = string.Join(",", site.Passages.Select(p => p.Kind));
                _output.WriteLine(
                    $"cell {site.Cell}  floor ({m.X:F0}, {m.FloorY:F0}, {m.Z:F0})  r {m.Radius:F1} h {m.Height:F1}  " +
                    $"domes {site.Domes.Length} forms {site.Forms.Length}  themes {string.Join(",", site.Themes)}  " +
                    $"links {site.Links} owns [{kinds}]  eye {eye}");
            }

            foreach (var (top, bottom) in Bands)
                Assert.Contains(sites, s => s.Main.FloorY <= top && s.Main.FloorY > bottom);
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    // The first open cell over the floor near the main dome's center with two more open over it: a player's eye
    private static string Eye(ChamberSite site)
    {
        var m = site.Main;
        for (var ring = 0; ring <= (int)(m.Radius * 0.6f); ring += 2)
        for (var a = 0; a < 8; a++)
        {
            var x = (int)MathF.Floor(m.X + MathF.Cos(a * MathF.PI / 4f) * ring);
            var z = (int)MathF.Floor(m.Z + MathF.Sin(a * MathF.PI / 4f) * ring);
            var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            var li = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
            for (var y = (int)m.FloorY - 3; y < (int)m.FloorY + 10; y++)
                if (ChamberCaves.CellAt(x, y, z, column, li) == ChamberCell.Open
                    && ChamberCaves.CellAt(x, y + 1, z, column, li) == ChamberCell.Open
                    && ChamberCaves.CellAt(x, y + 2, z, column, li) == ChamberCell.Open)
                    return $"({x + 0.5f}, {y + 1.62f}, {z + 0.5f})";
        }
        return "none";
    }
}
