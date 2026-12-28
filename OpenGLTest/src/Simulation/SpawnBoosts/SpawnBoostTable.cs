using System;
using System.Linq;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Simulation.SpawnBoosts;

/// <summary>
/// The one table of spawn boosts (<see cref="SpawnBoostRule"/>): which kinds a place brings out around a player. A new
/// boost is one row here; each manager takes the rows of the kinds it runs (<see cref="RulesFor"/>) and runs them on a
/// <see cref="SpawnBoostClock"/>. GL-free; the numbers live in <see cref="SpawnBoostConfig"/>.
/// </summary>
public static class SpawnBoostTable
{
    /// <summary>Every boost.</summary>
    public static readonly SpawnBoostRule[] Rules =
    [
        // Fish clearly in the water at a shore (the sea's, a lake's, a river's) and around a player at sea
        new(SpawnPlace.Shore | SpawnPlace.Ocean,
            [Fish.CodName, Fish.SalmonName, Fish.TunaName, Fish.TroutName, Fish.CatfishName],
            SpawnBoostConfig.FishIntervalSeconds, SpawnBoostConfig.FishHeadroom, SpawnBoostConfig.FishRadiusBlocks,
            SpawnBoostConfig.FishSpawnMinRadiusBlocks, SpawnBoostConfig.FishSpawnMaxRadiusBlocks,
            SpawnBoostConfig.FishSpawnTries),
        // A sandy shore is a crab beach; now and then its king turns up (a miniboss, under the miniboss rules)
        new(SpawnPlace.SandyShore, [Crab.EntityName, KingCrab.EntityName],
            SpawnBoostConfig.CrabIntervalSeconds, SpawnBoostConfig.CrabHeadroom, SpawnBoostConfig.CrabRadiusBlocks,
            SpawnBoostConfig.CrabSpawnMinRadiusBlocks, SpawnBoostConfig.CrabSpawnMaxRadiusBlocks,
            SpawnBoostConfig.CrabSpawnTries, SpawnBoostConfig.CrabGroupMin, SpawnBoostConfig.CrabGroupMax),
        // A spider den crawls with spiders
        new(SpawnPlace.SpiderDen, [Spider.EntityName],
            SpawnBoostConfig.SpiderIntervalSeconds, SpawnBoostConfig.SpiderHeadroom, SpawnBoostConfig.SpiderRadiusBlocks,
            SpawnBoostConfig.SpiderSpawnMinRadiusBlocks, SpawnBoostConfig.SpiderSpawnMaxRadiusBlocks,
            SpawnBoostConfig.SpiderSpawnTries, SpawnBoostConfig.SpiderGroupMin, SpawnBoostConfig.SpiderGroupMax),
        // A bamboo forest is small, so an ordinary turn seldom lands in it: its pandas come by its own
        new(SpawnPlace.BambooForest, [Deer.PandaName],
            SpawnBoostConfig.PandaIntervalSeconds, SpawnBoostConfig.PandaHeadroom, SpawnBoostConfig.PandaRadiusBlocks,
            SpawnBoostConfig.PandaSpawnMinRadiusBlocks, SpawnBoostConfig.PandaSpawnMaxRadiusBlocks,
            SpawnBoostConfig.PandaSpawnTries, PandaConfig.GroupMin, PandaConfig.GroupMax),
    ];

    /// <summary>The rows whose kinds all belong to a manager that <paramref name="runs"/> them (by entity name).</summary>
    public static SpawnBoostRule[] RulesFor(Func<string, bool> runs) =>
        Rules.Where(rule => rule.Kinds.All(runs)).ToArray();
}
