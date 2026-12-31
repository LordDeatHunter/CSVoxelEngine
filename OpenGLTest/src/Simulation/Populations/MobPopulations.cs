using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Hazards;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Magic;
using VoxelEngine.Particles;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Ents;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Tower;

namespace VoxelEngine.Simulation.Populations;

/// <summary>
/// Every mob manager of a world, built from the entity types its content holds, and the live mobs of each kind (the entity
/// and shadow passes, the server's entity list). On a client they hold the server's mobs as mirrors. The managers' frame
/// is <see cref="MobDirector"/>'s. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class MobPopulations
{
    private readonly bool _clientMode;

    /// <summary>The natural and hard mob caps every manager spawns under, counted over all of them.</summary>
    internal MobCaps Caps { get; } = new();

    /// <summary>The slimes, or null without their content.</summary>
    internal SlimeManager? SlimeManager { get; }

    /// <summary>The goblins, or null without their content.</summary>
    internal GoblinManager? GoblinManager { get; }

    /// <summary>The hell brutes and Cinderwitches, or null without their content.</summary>
    internal HellMobManager? HellMobManager { get; }

    /// <summary>The sky mobs, or null without their content.</summary>
    internal SkyMobManager? SkyMobManager { get; }

    /// <summary>The animals of the wild, or null without their content.</summary>
    internal WildlifeManager? WildlifeManager { get; }

    /// <summary>The cave, volcano and pyramid mobs, or null without their content.</summary>
    internal CaveMobManager? CaveMobManager { get; }

    /// <summary>The tower skeletons, or null without their content.</summary>
    internal SkeletonManager? SkeletonManager { get; }

    /// <summary>The Skeleton Kings, or null without their content.</summary>
    internal SkeletonKingManager? SkeletonKingManager { get; }

    /// <summary>The sandworms, or null without their content.</summary>
    internal SandwormManager? SandwormManager { get; }

    /// <summary>The Lost Garden's bosses, or null without their content.</summary>
    internal GardenBossManager? GardenBossManager { get; }

    /// <summary>The Lost Garden's room mobs: the dungeon raises them through it, a client mirrors them in it.</summary>
    internal GardenMobManager GardenMobs { get; }

    /// <summary>The forest ents' manager, or null without their content.</summary>
    internal ForestEntManager? ForestEntManager { get; }

    /// <summary>Builds the managers whose content is registered. <paramref name="mobs"/> is the world's list of every live
    /// mob, and <paramref name="showEffect"/> shows a spell visual to whoever is near.</summary>
    internal MobPopulations(ChunkManager chunks, List<Mob> mobs, Action<SpellFx> showEffect, bool serverMode, bool clientMode)
    {
        _clientMode = clientMode;
        if (EntityRegistry.TryGet("slime") is { } slimeType)
            SlimeManager = new SlimeManager(slimeType, Caps);
        if (EntityRegistry.TryGet("goblin") is { } goblinType)
            GoblinManager = new GoblinManager(goblinType, Caps);
        var bruteType = EntityRegistry.TryGet(Hellbrute.EntityName);
        var casterType = EntityRegistry.TryGet(Cinderwitch.EntityName);
        if (bruteType != null || casterType != null)
            HellMobManager = new HellMobManager(bruteType, casterType, Caps);
        var flyerType = EntityRegistry.TryGet(Galeraptor.EntityName);
        var golemType = EntityRegistry.TryGet(Cloudgolem.EntityName);
        if (flyerType != null || golemType != null)
            SkyMobManager = new SkyMobManager(flyerType, golemType, Caps);
        var animalTypes = new List<EntityType>();
        foreach (var name in WildlifeSpecies.Names)
            if (EntityRegistry.TryGet(name) is { } animalType) animalTypes.Add(animalType);
        if (animalTypes.Count > 0)
            WildlifeManager = new WildlifeManager(animalTypes, Caps, mobs) { ShowEffect = showEffect };
        var shardlingType = EntityRegistry.TryGet(Shardling.EntityName);
        var sporelingType = EntityRegistry.TryGet(Sporeling.EntityName);
        var magmabornType = EntityRegistry.TryGet(Magmaborn.EntityName);
        var spiderType = EntityRegistry.TryGet(Spider.EntityName);
        var broodmotherType = EntityRegistry.TryGet(Spider.BroodmotherEntityName);
        var spiderlingType = EntityRegistry.TryGet(Spider.SpiderlingEntityName);
        var scorpionType = EntityRegistry.TryGet(Scorpion.EntityName);
        var cinderKnightType = EntityRegistry.TryGet(CinderKnight.EntityName);
        var ashcallerType = EntityRegistry.TryGet(Ashcaller.EntityName);
        var elementalType = EntityRegistry.TryGet(MagmaElemental.EntityName);
        var mummyType = EntityRegistry.TryGet(Mummy.EntityName);
        var pharaohType = EntityRegistry.TryGet(Pharaoh.EntityName);
        if (shardlingType != null || sporelingType != null || magmabornType != null || spiderType != null
            || broodmotherType != null || scorpionType != null || cinderKnightType != null || ashcallerType != null
            || elementalType != null || spiderlingType != null || mummyType != null || pharaohType != null)
            CaveMobManager = new CaveMobManager(shardlingType, sporelingType, magmabornType, Caps, spiderType,
                broodmotherType, scorpionType, cinderKnightType, ashcallerType, elementalType, spiderlingType,
                mummyType, pharaohType);
        GardenMobs = new GardenMobManager(chunks, EntityRegistry.TryGet, Caps);
        if (EntityRegistry.TryGet(Skeleton.EntityName) is { } skeletonType)
            SkeletonManager = new SkeletonManager(skeletonType, Caps, EntityRegistry.TryGet(Skeleton.WarriorEntityName));
        if (EntityRegistry.TryGet(SkeletonKing.EntityName) is { } kingType)
            SkeletonKingManager = new SkeletonKingManager(kingType, Caps);
        if (EntityRegistry.TryGet(Sandworm.EntityName) is { } wormType)
            SandwormManager = new SandwormManager(wormType, Caps)
            {
                ServesClients = serverMode, SummonScarab = at => WildlifeManager?.SummonScarab(at),
            };
        var bloomType = EntityRegistry.TryGet(OldBloom.EntityName);
        var stagType = EntityRegistry.TryGet(AntleredOne.EntityName);
        if (bloomType != null || stagType != null)
            GardenBossManager = new GardenBossManager(bloomType, stagType, Caps);
        if (EntityRegistry.TryGet(ForestEnt.EntityName) is { } entType)
            ForestEntManager = new ForestEntManager(entType, Caps);
    }

    /// <summary>Live slimes, feeding the entity and shadow passes.</summary>
    public IReadOnlyList<Slime> Slimes => SlimeManager?.Slimes ?? [];

    /// <summary>Live goblins, feeding the entity, shadow and mirror passes.</summary>
    public IReadOnlyList<Goblin> Goblins => GoblinManager?.Goblins ?? [];

    /// <summary>Live hell mobs (brutes and casters), feeding the entity and shadow passes.</summary>
    public IReadOnlyList<HellMob> HellMobs => HellMobManager?.Mobs ?? [];

    /// <summary>Live sky mobs (galeraptors and cloud golems), feeding the entity and shadow passes.</summary>
    public IReadOnlyList<SkyMob> SkyMobs => SkyMobManager?.Mobs ?? [];

    /// <summary>Live animals of the wild (deer and boars), feeding the entity and shadow passes.</summary>
    public IReadOnlyList<Animal> Wildlife => WildlifeManager?.Mobs ?? [];

    /// <summary>The venom spitters' puddles on the ground (authoritative worlds), for their looks.</summary>
    internal IReadOnlyList<(Vector3 Center, float Left, float Pulse)> VenomPuddles => WildlifeManager?.Puddles ?? [];

    /// <summary>Live cave mobs (shardlings, sporelings and magmaborn), feeding the entity and shadow passes.</summary>
    public IReadOnlyList<CaveMob> CaveMobs => CaveMobManager?.Mobs ?? [];

    /// <summary>Live tower skeletons, feeding the entity and shadow passes.</summary>
    public IReadOnlyList<Skeleton> Skeletons => SkeletonManager?.Mobs ?? [];

    /// <summary>Live Skeleton Kings (the battle towers' bosses), feeding the entity and shadow passes.</summary>
    public IReadOnlyList<SkeletonKing> SkeletonKings => SkeletonKingManager?.Mobs ?? [];

    /// <summary>The Lost Garden's live bosses, feeding the entity and shadow passes.</summary>
    public IReadOnlyList<GardenBoss> GardenBosses => GardenBossManager?.Mobs ?? [];

    /// <summary>The forest ents near anybody, asleep as trees or fighting, feeding the entity and shadow passes.</summary>
    public IReadOnlyList<ForestEnt> ForestEnts => ForestEntManager?.Mobs ?? [];

    /// <summary>The live sandworm boss, if any (plus one playing its death), feeding the entity and shadow passes.</summary>
    public IReadOnlyList<Sandworm> Sandworms => SandwormManager?.Worms ?? [];

    /// <summary>The pools of quicksand the sandworm left.</summary>
    internal IReadOnlyList<QuicksandPool> Quicksand => SandwormManager?.Quicksand ?? [];

    /// <summary>A noise that carries <paramref name="radius"/> blocks, for the animals that listen
    /// (<see cref="WildlifeManager.Hear"/>). Authoritative side.</summary>
    internal void MakeNoise(Vector3 at, float radius)
    {
        if (!_clientMode) WildlifeManager?.Hear(at, radius);
    }

    /// <summary>A client's frame of its mirrored mobs: they glide and animate on between the server's snapshots.</summary>
    internal void AnimateMirrors(float deltaTime, BlockDebrisSystem debris, ChunkManager chunks, float night)
    {
        SlimeManager?.AnimateMirrors(deltaTime, debris);
        GoblinManager?.AnimateMirrors(deltaTime, debris, chunks, night);
        HellMobManager?.AnimateMirrors(deltaTime, debris);
        SkyMobManager?.AnimateMirrors(deltaTime, debris);
        WildlifeManager?.AnimateMirrors(deltaTime, debris);
        CaveMobManager?.AnimateMirrors(deltaTime, debris);
        GardenMobs.AnimateMirrors(deltaTime, debris);
        SkeletonManager?.AnimateMirrors(deltaTime, debris);
        SkeletonKingManager?.AnimateMirrors(deltaTime, debris);
        GardenBossManager?.AnimateMirrors(deltaTime, debris);
        ForestEntManager?.AnimateMirrors(deltaTime, debris);
        SandwormManager?.AnimateMirrors(deltaTime, chunks);
    }
}
