using System;
using VoxelEngine.Content.Blocks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Volcanoes;

/// <summary>Opt-in, first-hit metadata locator over one frozen Dynamic volcano-cell grid.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class VolcanoSiteLocatorDiagnostic
{
    private const string OptInVariable = "VOXEL_S5A_SITE_LOCATOR";
    private const int FirstCell = -8;
    private const int LastCell = 7;

    [OptInLocatorFact]
    public void ReportsFirstRealSiteInFrozenGrid()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        var attempts = 0;
        var accepted = 0;
        var rejected = 0;
        var found = false;
        var completed = false;

        try
        {
            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            for (var gx = FirstCell; gx <= LastCell && !found; gx++)
            for (var gz = FirstCell; gz <= LastCell; gz++)
            {
                attempts++;
                var site = VolcanoSites.SiteAt(gx, gz);
                if (!site.Exists)
                {
                    rejected++;
                    continue;
                }

                accepted++;
                found = true;
                Console.Error.WriteLine($"S5A_SITE source=VolcanoSites.SiteAt seed=1337 profile=Dynamic " +
                    $"gx={gx} gz={gz} x={site.X:R} z={site.Z:R} radius={site.Radius:R} " +
                    $"crater={site.CraterRadius:R} floor={site.Floor} rise={site.Rise:R}");
                // The dungeon's landmarks, for scenario coordinates: the waystone, each mini-dungeon's entrance and exit
                // (where the ramp stops and goes on: the ramp cell a third of the way out, its feet level) and every
                // chest (the cell it stands in).
                Console.Error.WriteLine($"S5A_WAYSTONE cell={VolcanoShaft.WaystoneCell(site)} throatTop={VolcanoShaft.ThroatTop(site)}");
                for (var index = 1; index <= VolcanoDungeons.Count(site); index++)
                {
                    var (entrance, exit) = VolcanoDungeons.Ends(site, index);
                    Console.Error.WriteLine($"S5A_DUNGEON index={index} entrance={RampCell(site, entrance)} exit={RampCell(site, exit)}");
                }
                Console.Error.WriteLine($"S5A_ARENA opening={VolcanoArena.OpeningCell(site)} chest={VolcanoArena.ChestCellOf(site)} " +
                    $"landing={RampCell(site, VolcanoArena.LandingU(site))}");
                foreach (var (cx, cy, cz, facing) in VolcanoDungeons.Chests(site))
                    Console.Error.WriteLine($"S5A_CHEST chest=({cx},{cy},{cz}) facing={facing} " +
                        $"tier={ChestProfile.TierOf(VolcanoShaft.ChestStateAt(site, cx, cy, cz))}");
                break;
            }

            completed = true;
        }
        finally
        {
            try
            {
                Console.Error.WriteLine($"S5A_SITE_SUMMARY seed=1337 profile=Dynamic " +
                    $"entries={attempts} accepted={accepted} rejected={rejected} " +
                    $"incomplete={attempts - accepted - rejected} " +
                    $"outcome={(completed ? found ? "hit" : "miss" : "error")}");
            }
            finally
            {
                WorldSeed.Apply(previousSeed, previousProfile);
            }
        }

        Assert.True(found, "No accepted VolcanoSites.SiteAt verdict in the frozen 256-cell grid.");
    }

    /// <summary>Default test discovery skips the expensive natural-site observation.</summary>
    // The ramp cell a body stands in at ramp distance u, a third of the way across the band: the step's middle angle
    private static (int X, int FeetY, int Z) RampCell(VolcanoSite site, int u)
    {
        var angle = (u % VolcanoShaft.Steps + 0.5) * 2 * Math.PI / VolcanoShaft.Steps;
        const double r = 18;
        return (site.Deep.AxisX + (int)Math.Round(r * Math.Cos(angle)), (VolcanoDungeons.Surface2(site, u) + 1) >> 1,
            site.Deep.AxisZ + (int)Math.Round(r * Math.Sin(angle)));
    }

    public sealed class OptInLocatorFactAttribute : FactAttribute
    {
        public OptInLocatorFactAttribute()
        {
            if (Environment.GetEnvironmentVariable(OptInVariable) != "1")
                Skip = $"Set {OptInVariable}=1 for the frozen real-site locator.";
        }
    }
}
