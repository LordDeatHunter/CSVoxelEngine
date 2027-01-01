using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.DesertRocks;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.DesertRocks;

/// <summary>The desert rock formations (<see cref="DesertRockSites"/>, <see cref="DesertRockForms"/>, <see
/// cref="DesertRockColumns"/>, <see cref="DesertRockStrata"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DesertRockTests : IDisposable
{
    private const int Seed = 1337;
    // The square of formation cells the survey reads, round the origin
    private const int SurveyCells = 40;

    private readonly ITestOutputHelper _output;
    private readonly int _previousSeed;
    private readonly WorldGenProfile _previousProfile;

    public DesertRockTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        _previousSeed = WorldSeed.Value;
        _previousProfile = WorldSeed.Profile;
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    [Fact]
    public void TheSameSeedGivesTheSameFormationsAndAnotherSeedOthers()
    {
        var survey = Survey.Get();
        var picks = survey.Sites.Take(6)
            .Select(s => ((int)MathF.Floor(s.CenterX / Chunk.Size), (int)MathF.Floor(s.CenterZ / Chunk.Size))).ToList();
        var first = picks.Select(p => TerrainGenerator.Compute(p.Item1, p.Item2)).ToList();
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
        for (var k = 0; k < picks.Count; k++)
        {
            var again = TerrainGenerator.Compute(picks[k].Item1, picks[k].Item2);
            Assert.Equal(first[k].Heights, again.Heights);
            Assert.Equal(first[k].Funky?.Solid, again.Funky?.Solid);
            Assert.Equal(first[k].Funky?.Cover, again.Funky?.Cover);
        }
        WorldSeed.Apply(Seed + 1, WorldGenProfile.Dynamic);
        var differs = survey.Cells.Any(c => DesertRockSites.SiteAt(c.X, c.Z)?.Kind != survey.SiteAt(c)?.Kind);
        Assert.True(differs, "another seed placed the same formations");
    }

    /// <summary>The accepted sites of the survey square round the origin; built once per test run (the seed is fixed).</summary>
    private sealed class Survey
    {
        private static Survey? _instance;

        internal readonly List<DesertRockSite> Sites = new();
        internal readonly List<(int X, int Z)> Cells = new();
        internal readonly double VerdictMs;
        private readonly Dictionary<(int, int), DesertRockSite?> _byCell = new();

        private Survey()
        {
            var watch = Stopwatch.StartNew();
            for (var gx = -SurveyCells; gx <= SurveyCells; gx++)
            for (var gz = -SurveyCells; gz <= SurveyCells; gz++)
            {
                var site = DesertRockSites.SiteAt(gx, gz);
                _byCell[(gx, gz)] = site;
                Cells.Add((gx, gz));
                if (site is not null) Sites.Add(site);
            }
            VerdictMs = watch.Elapsed.TotalMilliseconds / Cells.Count;
        }

        internal DesertRockSite? SiteAt((int X, int Z) cell) => _byCell[cell];

        internal static Survey Get()
        {
            if (_instance is { } survey && WorldSeed.Value == Seed) return survey;
            return _instance = new Survey();
        }
    }
}
