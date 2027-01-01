using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>The great-lake site verdicts (<see cref="GreatLakes.BuildSite"/>) and the per-column sample (<see
/// cref="GreatLakes.Sample"/>).</summary>
public sealed class GreatLakeSiteTests
{
    private readonly ITestOutputHelper _output;

    public GreatLakeSiteTests(ITestOutputHelper output)
    {
        TestContent.EnsureLoaded();
        _output = output;
    }

    private const int ScanHalfExtent = 16000;

    private const float Guard = WorldGenerationConfig.GreatLakeRavineGuardBlocks;

    // The farthest a lake can reach from its cell's rolled center, guard included: cells this far past
    // the scan box still reach into it
    private const float CellMargin = WorldGenerationConfig.GreatLakeMaxRadius * GreatLakes.ReachFactor + Guard;

    internal readonly record struct Site((int X, int Z) Cell, GreatLakeSite Value);

    private static readonly Lazy<(Site[] Sites, int Rolled)> Scan = new(BuildSites);

    /// <summary>Every accepted great lake reaching into the ±16000 scan box, shared with
    /// <see cref="GreatLakeTests"/> so the box is scanned once per run.</summary>
    internal static Site[] AcceptedSites => Scan.Value.Sites;

    private static (Site[] Sites, int Rolled) BuildSites()
    {
        const int cellBlocks = WorldGenerationConfig.GreatLakeCellBlocks;
        var min = MathUtils.FloorToInt((-ScanHalfExtent - CellMargin) / cellBlocks);
        var max = MathUtils.FloorToInt((ScanHalfExtent + CellMargin) / cellBlocks);
        var sites = new List<Site>();
        var rolled = 0;
        for (var gx = min; gx <= max; gx++)
        for (var gz = min; gz <= max; gz++)
        {
            // Replays the cell roll ("GLAK" salt) only to count the candidates, for the log
            if (TerrainSites.TryRoll(gx, gz, cellBlocks, 0x474C414B, WorldGenerationConfig.GreatLakeChance,
                    WorldGenerationConfig.GreatLakeRadiusSkew, out _, out _, out _, out _))
                rolled++;

            var site = GreatLakes.SiteAt(gx, gz);
            if (site.Exists) sites.Add(new Site((gx, gz), site));
        }

        return (sites.ToArray(), rolled);
    }

    private Site[] Sites
    {
        get
        {
            var (sites, rolled) = Scan.Value;
            _output.WriteLine($"{sites.Length} great lakes accepted of {rolled} rolled candidates, "
                              + $"{sites.Count(s => s.Value.RiverFed)} river-fed, "
                              + $"{sites.Count(s => s.Value.RampLength > 0f)} with a river ramp, "
                              + $"{sites.Count(s => s.Value.HasOutflow)} with an outflow, "
                              + $"{sites.Count(s => s.Value.Island.Radius > 0f)} with an island");
            Assert.NotEmpty(sites);
            return sites;
        }
    }

    private static IEnumerable<GreatLakeLobe> Lobes(GreatLakeSite site)
    {
        for (var k = 0; k < site.LobeCount; k++)
            yield return site.Lobe(k);
    }

    private static float Distance(float x, float z, float centerX, float centerZ)
    {
        var dx = x - centerX;
        var dz = z - centerZ;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    [Fact]
    public void AcceptedSitesNeverOverlap()
    {
        var sites = Sites;
        Assert.True(sites.Length >= 2, "fewer than two great lakes to compare");
        for (var i = 0; i < sites.Length; i++)
        for (var j = i + 1; j < sites.Length; j++)
        foreach (var a in Lobes(sites[i].Value))
        foreach (var b in Lobes(sites[j].Value))
            Assert.True(Distance(a.X, a.Z, b.X, b.Z) >= a.Radius + b.Radius + 2f * Guard,
                $"the great lakes in cells {sites[i].Cell} and {sites[j].Cell} overlap");
    }
}
