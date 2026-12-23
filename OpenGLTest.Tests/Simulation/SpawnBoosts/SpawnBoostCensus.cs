using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.SpawnBoosts;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Dens;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.Simulation.SpawnBoosts;

/// <summary>
/// An opt-in census for tuning the spawn boosts (<c>VOXEL_SPAWN_CENSUS=1</c>): on the default seed's real terrain it
/// finds a sandy beach, a lake shore, open ocean and a spider den, stands a player at each for some minutes with the
/// boosts off and on, and prints how many fish, crabs and spiders are about, then how soon a cleared crowd refills.
/// It asserts nothing: it is how <see cref="SpawnBoostConfig"/>'s numbers were picked.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SpawnBoostCensus(ITestOutputHelper output)
{
    private const string OptInVariable = "VOXEL_SPAWN_CENSUS";
    private const float Dt = 0.1f;
    private const float Minutes = 4f;

    private static readonly SpawnBoostRule FishRow = SpawnBoostTable.Rules.First(r => r.Boosts(Fish.CodName));
    private static readonly SpawnBoostRule CrabRow = SpawnBoostTable.Rules.First(r => r.Boosts(Crab.EntityName));
    private static readonly SpawnBoostRule SpiderRow = SpawnBoostTable.Rules.First(r => r.Boosts(Spider.EntityName));

    [OptInCensusFact]
    public void CountTheCrowdsAtEachPlace()
    {
        TestContent.EnsureLoaded();
        // The game's own terrain (a new world's profile), so the places found can be filmed with VOXEL_SEED
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try
        {
            Census(new ChunkManager(null!));
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private void Census(ChunkManager world)
    {

        var beach = Find(world, place => place.HasFlag(SpawnPlace.SandyShore));
        var lake = Find(world, place => place.HasFlag(SpawnPlace.Shore) && !place.HasFlag(SpawnPlace.SandyShore)
            && !place.HasFlag(SpawnPlace.Ocean), freshOnly: true);
        var ocean = Find(world, place => place.HasFlag(SpawnPlace.Ocean), swim: true, deep: true);

        foreach (var (name, eye) in new[] { ("beach", beach), ("lake shore", lake), ("open ocean", ocean) })
        {
            if (eye == null)
            {
                output.WriteLine($"{name}: none found");
                continue;
            }
            output.WriteLine($"{name} at {eye.Value}: {SpawnPlaces.Judge(world, eye.Value, null)}");
            foreach (var boosted in new[] { false, true })
                CensusWildlife(world, eye.Value, boosted);
        }

        if (!SpiderDenSites.TryFindNearest(0, 0, 8, out var den))
        {
            output.WriteLine("den: none found");
            return;
        }
        var denEye = DenFloorEye(world, den);
        output.WriteLine($"den at {denEye}: in den {SpiderDenSites.TryFindAt(denEye, out _)}");
        foreach (var boosted in new[] { false, true })
            CensusDen(world, denEye, boosted);
    }

    private void CensusWildlife(ChunkManager world, Vector3 eye, bool boosted)
    {
        var caps = new MobCaps { WorldTime = MobConfig.MinibossGraceSeconds * 2 };
        var manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require), caps);
        if (!boosted) manager.Places = _ => SpawnPlace.None;
        var player = new StubTarget(eye);
        var drops = new DropManager();
        var line = new List<string>();
        for (var t = 0f; t < Minutes * 60f; t += Dt)
        {
            manager.Update(Dt, world, drops, [player], night: 0f);
            if (MathF.Abs(t % 60f - 59.9f) < Dt * 0.5f) line.Add(Count(manager, eye));
        }
        output.WriteLine($"  {(boosted ? "boosted" : "plain  ")}: {string.Join(" | ", line)}; kinds {Kinds(manager, eye)}");

        // Clear the crowd near the player and time the refill to half
        var before = manager.LivingOfRuleWithin(FishRow, eye) + manager.LivingOfRuleWithin(CrabRow, eye);
        foreach (var mob in manager.Mobs.Where(m => FishRow.Boosts(m.Type.Name) || CrabRow.Boosts(m.Type.Name)).ToList())
            manager.Remove(mob);
        var refill = 0f;
        while (refill < 120f && (manager.LivingOfRuleWithin(FishRow, eye) + manager.LivingOfRuleWithin(CrabRow, eye)) * 2 < before)
        {
            manager.Update(Dt, world, drops, [player], night: 0f);
            refill += Dt;
        }
        output.WriteLine($"    cleared {before}, back to half in {refill:0.0} s");
    }

    private void CensusDen(ChunkManager world, Vector3 eye, bool boosted)
    {
        var caps = new MobCaps();
        var caves = new CaveMobManager(EntityRegistry.Require("shardling"), EntityRegistry.Require("sporeling"),
            EntityRegistry.Require("magmaborn"), caps, EntityRegistry.Require(Spider.EntityName))
        {
            InDen = static point => SpiderDenSites.TryFindAt(point, out _),
        };
        if (!boosted) caves.Places = _ => SpawnPlace.None;
        var player = new StubTarget(eye);
        var drops = new DropManager();
        var line = new List<string>();
        for (var t = 0f; t < Minutes * 60f; t += Dt)
        {
            caves.Update(Dt, world, drops, [player], night: 1f);
            if (MathF.Abs(t % 60f - 59.9f) < Dt * 0.5f)
                line.Add($"{caves.LivingOfRuleWithin(SpiderRow, eye)} spiders, {caves.LivingCount} cave mobs");
        }
        output.WriteLine($"  {(boosted ? "boosted" : "plain  ")}: {string.Join(" | ", line)}");
    }

    private static string Count(WildlifeManager manager, Vector3 eye) =>
        $"{manager.LivingOfRuleWithin(FishRow, eye)} fish {manager.LivingOfRuleWithin(CrabRow, eye)} crabs";

    private static string Kinds(WildlifeManager manager, Vector3 eye) =>
        string.Join(", ", manager.Mobs.Where(m => Vector3.Distance(m.Position, eye) < 48f)
            .GroupBy(m => m.Type.Name).Select(g => $"{g.Key} {g.Count()}"));

    // Spirals out over the columns from the origin for an eye whose judged place passes the test, with the chunks round
    // it generated; a swimmer's eye floats at the surface
    private Vector3? Find(ChunkManager world, Func<SpawnPlace, bool> wanted, bool freshOnly = false, bool swim = false,
        bool deep = false)
    {
        for (var ring = 0; ring < 120; ring++)
        for (var step = 0; step < Math.Max(1, ring * 8); step++)
        {
            var angle = step * MathF.Tau / Math.Max(1, ring * 8);
            var x = (int)MathF.Round(MathF.Cos(angle) * ring * 24f);
            var z = (int)MathF.Round(MathF.Sin(angle) * ring * 24f);
            var column = world.WorldSource.GetColumn(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z));
            var i = VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z));
            var height = column.Heights[i];
            var water = column.WaterLevel[i];
            if (swim != height < water) continue;
            if (deep && water - height < 12) continue;
            if (!swim && height > WorldGenerationConfig.SeaLevel + 20) continue;
            if (freshOnly && height < WorldGenerationConfig.SeaLevel + 3) continue;
            var eye = new Vector3(x + 0.5f, (swim ? water : height + 1) + Camera.EyeHeight, z + 0.5f);
            Generate(world, x, swim ? water : height, z, reach: 5);
            if (wanted(SpawnPlaces.Judge(world, eye, null))) return eye;
        }
        return null;
    }

    private static Vector3 DenFloorEye(ChunkManager world, DenSite den)
    {
        Generate(world, den.CenterX, den.CenterY, den.CenterZ, reach: 3, dark: true);
        for (var y = den.CenterY; y > den.CenterY - 24; y--)
        {
            if (!world.TryGetCell(den.CenterX, y, den.CenterZ, out var id, out _) || !BlockType.IsSolid(id)) continue;
            return new Vector3(den.CenterX + 0.5f, y + 1 + Camera.EyeHeight, den.CenterZ + 0.5f);
        }
        return new Vector3(den.CenterX + 0.5f, den.CenterY + Camera.EyeHeight, den.CenterZ + 0.5f);
    }

    // The chunks within reach chunk columns and two chunk layers of (x, y, z); no light pass runs here, so deep ones are
    // published dark (as a cave's are) for the cave spawn search's darkness test
    private static void Generate(ChunkManager world, int x, int y, int z, int reach, bool dark = false)
    {
        var (cx, cy, cz) = (VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(y), VoxelCoords.WorldToChunk(z));
        var darkness = new byte[Chunk.Size * Chunk.Size * Chunk.Size];
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        for (var dy = -2; dy <= 2; dy++)
        {
            var key = new Vector3(cx + dx, cy + dy, cz + dz);
            if (world.Chunks.ContainsKey(key)) continue;
            var chunk = new Chunk(null!, key, generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            chunk.IsBlockDataReady = true;
            if (dark) chunk.PublishLight(darkness);
            world.Chunks[key] = chunk;
        }
    }

    /// <summary>Default discovery skips this minutes-long census.</summary>
    public sealed class OptInCensusFactAttribute : FactAttribute
    {
        public OptInCensusFactAttribute()
        {
            if (Environment.GetEnvironmentVariable(OptInVariable) != "1")
                Skip = $"Set {OptInVariable}=1 to count the boosted crowds on the default seed.";
        }
    }
}
