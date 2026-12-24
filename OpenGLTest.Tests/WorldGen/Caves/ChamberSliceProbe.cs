using System;
using System.IO;
using System.Linq;
using VoxelEngine.Graphics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Chambers;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// A DRAWING HARNESS, not a regression guard: renders the largest chambers round the origin of the default Dynamic seed
/// from the chamber field alone (<see cref="ChamberCaves.CellAt"/>, so no noise cave or worm is drawn) as a cut-away
/// plan (the roof sliced off at half the dome's height: cut rock dark, landform rock orange, the open floor shaded by its
/// depth under the cut) and a vertical cross-section through the main dome (rock gray, open black, landforms orange).
/// PNGs go to the folder in <c>CHAMBER_SLICE_DIR</c>, or a temp folder; the path is printed. Run it with
/// <c>--filter FullyQualifiedName~ChamberSliceProbe --logger "console;verbosity=detailed"</c>.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Category", "Probe")]
[Trait("Isolation", "Seed")]
public sealed class ChamberSliceProbe
{
    private const int Scale = 3;
    private const int Chambers = 6;

    private readonly ITestOutputHelper _output;

    public ChamberSliceProbe(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
    }

    [Fact]
    public void DrawPlansAndSections()
    {
        var dir = Environment.GetEnvironmentVariable("CHAMBER_SLICE_DIR") ?? Path.Combine(Path.GetTempPath(), "chamber-slices");
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try
        {
            var sites = Enumerable.Range(-3, 7)
                .SelectMany(cx => Enumerable.Range(-8, 9).SelectMany(cy => Enumerable.Range(-3, 7).Select(cz => (cx, cy, cz))))
                .Select(c => ChamberSites.TryGetSite(c.cx, c.cy, c.cz, out var s) ? s : null)
                .Where(s => s is not null).Select(s => s!)
                .OrderByDescending(s => s.Main.Radius).Take(Chambers).ToList();
            Assert.NotEmpty(sites);
            foreach (var site in sites)
            {
                var name = $"{site.Cell.X}_{site.Cell.Y}_{site.Cell.Z}";
                Plan(site, Path.Combine(dir, $"plan_{name}.png"));
                Section(site, Path.Combine(dir, $"section_{name}.png"));
                _output.WriteLine($"{name}: r {site.Main.Radius:F1} h {site.Main.Height:F1} themes {string.Join(",", site.Themes)}");
            }
            _output.WriteLine($"written to {dir}");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static ChamberCell At(int x, int y, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        return ChamberCaves.CellAt(x, y, z, column, ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));
    }

    private static void Plan(ChamberSite site, string path)
    {
        var m = site.Main;
        var reach = (int)(m.Radius * 2.2f) + 12;
        int x0 = (int)m.X - reach, z0 = (int)m.Z - reach, size = 2 * reach;
        var cut = (int)(m.FloorY + m.Height * 0.5f);
        var bottom = (int)m.FloorY - 30;
        var depth = new int[size * size];
        var cell = new ChamberCell[size * size];
        for (var i = 0; i < size; i++)
        for (var k = 0; k < size; k++)
        {
            var c = At(x0 + i, cut, z0 + k);
            cell[i * size + k] = c;
            var y = cut;
            if (c == ChamberCell.Open)
                while (y > bottom && At(x0 + i, y - 1, z0 + k) == ChamberCell.Open) y--;
            depth[i * size + k] = cut - y;
        }

        var w = size * Scale;
        var pixels = new byte[w * w * 4];
        for (var i = 0; i < size; i++)
        for (var k = 0; k < size; k++)
        {
            var c = cell[i * size + k];
            byte r, g, b;
            if (c == ChamberCell.Kept) (r, g, b) = ((byte)230, (byte)140, (byte)40);
            else if (c == ChamberCell.Rock) (r, g, b) = ((byte)45, (byte)40, (byte)38);
            else
            {
                var d = depth[i * size + k];
                var east = i + 1 < size ? depth[(i + 1) * size + k] : d;
                var south = k + 1 < size ? depth[i * size + k + 1] : d;
                var shade = Math.Clamp(1f - d / 40f, 0.15f, 1f) * Math.Clamp(1f + 0.08f * (east - d + south - d), 0.6f, 1.3f);
                var v = (byte)Math.Clamp(200f * shade, 0f, 255f);
                (r, g, b) = (v, v, (byte)Math.Min(255, v + 20));
            }
            for (var px = 0; px < Scale; px++)
            for (var pz = 0; pz < Scale; pz++)
            {
                var o = ((k * Scale + pz) * w + i * Scale + px) * 4;
                pixels[o] = r;
                pixels[o + 1] = g;
                pixels[o + 2] = b;
                pixels[o + 3] = 255;
            }
        }
        PngFile.WriteBottomFirst(pixels, w, w, path);
    }

    private static void Section(ChamberSite site, string path)
    {
        var m = site.Main;
        var reach = (int)(m.Radius * 2.2f) + 12;
        int x0 = (int)m.X - reach, width = 2 * reach;
        int y0 = (int)m.FloorY - 30, height = (int)m.Height + 45;
        var z = (int)m.Z;
        var w = width * Scale;
        var h = height * Scale;
        var pixels = new byte[w * h * 4];
        for (var i = 0; i < width; i++)
        for (var j = 0; j < height; j++)
        {
            var (r, g, b) = At(x0 + i, y0 + j, z) switch
            {
                ChamberCell.Kept => ((byte)230, (byte)140, (byte)40),
                ChamberCell.Open => ((byte)12, (byte)12, (byte)16),
                _ => ((byte)120, (byte)115, (byte)110),
            };
            for (var px = 0; px < Scale; px++)
            for (var py = 0; py < Scale; py++)
            {
                var o = ((j * Scale + py) * w + i * Scale + px) * 4;
                pixels[o] = r;
                pixels[o + 1] = g;
                pixels[o + 2] = b;
                pixels[o + 3] = 255;
            }
        }
        PngFile.WriteBottomFirst(pixels, w, h, path);
    }
}
