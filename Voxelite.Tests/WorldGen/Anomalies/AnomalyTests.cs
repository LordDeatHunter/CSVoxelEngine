using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Shapes;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Anomalies;

/// <summary>The worldgen anomalies (<see cref="AnomalySites"/>, <see cref="AnomalyForms"/>, <see
/// cref="AnomalyColumns"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class AnomalyTests : IDisposable
{
    private const int Seed = 1337;
    // The square of anomaly cells the survey reads, round the origin
    private const int SurveyCells = 26;

    private readonly ITestOutputHelper _output;
    private readonly int _previousSeed;
    private readonly WorldGenProfile _previousProfile;

    public AnomalyTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        _previousSeed = WorldSeed.Value;
        _previousProfile = WorldSeed.Profile;
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    [Fact]
    public void FormsMeetAcrossChunkSidesWithoutASeam()
    {
        // The cleanup never drops a mass touching a chunk column's side, so on a side every cell of every form over its
        // column's band base is solid, whichever chunk column holds it
        var survey = Survey.Get();
        var columns = new Columns();
        var checkedCells = 0;
        foreach (var site in survey.Sites.Where(s => s.HasForms).Take(40))
        foreach (var shape in Shapes(site))
        {
            var b = shape.Bounds;
            for (var x = b.MinX; x <= b.MaxX; x++)
            for (var z = b.MinZ; z <= b.MaxZ; z++)
            {
                if ((x & Chunk.SizeMask) is not (0 or Chunk.SizeMask) && (z & Chunk.SizeMask) is not (0 or Chunk.SizeMask))
                    continue;
                var (column, i) = columns.At(x, z);
                var bandBase = column.Funky is { } f && f.Solid[i] != UInt128.Zero ? f.Base[i] : column.Heights[i];
                for (var y = Math.Max(b.MinY, bandBase + 1); y <= Math.Min(b.MaxY, bandBase + 127); y++)
                {
                    if (!shape.Contains(x, y, z)) continue;
                    checkedCells++;
                    Assert.True(column.IsFilledSolid(i, y), $"{site.Kind} cell ({x},{y},{z}) is missing at a chunk side");
                }
            }
        }
        Assert.True(checkedCells > 0, "no form crosses a chunk side in the survey");
    }

    [Fact]
    public void TheSameSeedGivesTheSameAnomaliesAndAnotherSeedOthers()
    {
        var survey = Survey.Get();
        var picks = survey.Sites.Take(8).Select(s => ((int)MathF.Floor(s.CenterX / Chunk.Size), (int)MathF.Floor(s.CenterZ / Chunk.Size)))
            .ToList();
        var first = picks.Select(p => TerrainGenerator.Compute(p.Item1, p.Item2)).ToList();
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
        for (var k = 0; k < picks.Count; k++)
        {
            var again = TerrainGenerator.Compute(picks[k].Item1, picks[k].Item2);
            Assert.Equal(first[k].Heights, again.Heights);
            Assert.Equal(first[k].Funky?.Solid, again.Funky?.Solid);
            Assert.Equal(first[k].Funky?.Cover, again.Funky?.Cover);
        }
        var siteCells = survey.Cells;
        WorldSeed.Apply(Seed + 1, WorldGenProfile.Dynamic);
        var differs = siteCells.Any(c => AnomalySites.SiteAt(c.X, c.Z)?.Kind != survey.SiteAt(c)?.Kind);
        Assert.True(differs, "another seed placed the same anomalies");
    }

    private static IEnumerable<ISolidShape> Shapes(AnomalySite site) =>
        site.Stems.Cast<ISolidShape>().Concat(site.Rocks.Cast<ISolidShape>()).Concat(site.Slabs.Cast<ISolidShape>())
            .Concat(site.Dome is { } dome ? [dome] : []);

    /// <summary>Computed chunk columns of the current seed on demand.</summary>
    private sealed class Columns
    {
        private readonly Dictionary<(int, int), ColumnData> _byChunk = new();

        internal (ColumnData Column, int Index) At(int x, int z)
        {
            var key = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!_byChunk.TryGetValue(key, out var column)) _byChunk[key] = column = TerrainGenerator.Compute(key.Item1, key.Item2);
            return (column, ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));
        }
    }

    /// <summary>The accepted sites of the survey square round the origin; built once per test run (the seed is fixed).</summary>
    private sealed class Survey
    {
        private static Survey? _instance;

        internal readonly List<AnomalySite> Sites = new();
        internal readonly List<(int X, int Z)> Cells = new();
        internal readonly double VerdictMs;
        private readonly Dictionary<(int, int), AnomalySite?> _byCell = new();

        private Survey()
        {
            var watch = Stopwatch.StartNew();
            for (var gx = -SurveyCells; gx <= SurveyCells; gx++)
            for (var gz = -SurveyCells; gz <= SurveyCells; gz++)
            {
                var site = AnomalySites.SiteAt(gx, gz);
                _byCell[(gx, gz)] = site;
                Cells.Add((gx, gz));
                if (site is not null) Sites.Add(site);
            }
            VerdictMs = watch.Elapsed.TotalMilliseconds / Cells.Count;
        }

        internal AnomalySite? SiteAt((int X, int Z) cell) => _byCell[cell];

        internal static Survey Get()
        {
            if (_instance is { } survey && WorldSeed.Value == Seed) return survey;
            return _instance = new Survey();
        }
    }
}
