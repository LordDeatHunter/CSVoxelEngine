using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation.SpawnBoosts;
using VoxelEngine.Status;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// Owns the cave sub-biomes' mobs (<see cref="Shardling"/>s, <see cref="Sporeling"/>s and <see cref="Magmaborn"/>s),
/// the <see cref="Spider"/>s that crawl through every cave, the desert's <see cref="Scorpion"/>s and a volcano
/// dungeon's <see cref="CinderKnight"/>s and <see cref="Ashcaller"/>s (spawned only there, <see cref="VolcanoShaftSpawns"/>,
/// the ashcallers' magma bolts setting a target burning), and the crystal shards the shardlings throw: on the shared
/// realm frame (<see cref="RealmMobManager{TMob}"/>) it launches a shard at each cast release and chills a target a
/// shard touches (damage plus <c>frostburn</c>), fills every target inside a sporeling's burst with spores (damage plus
/// <c>spore</c>), sets a target a magmaborn's blow lands on burning and poisons one a spider bites (<c>venom</c>). It
/// spawns new mobs on dark cave floors (<see cref="MobSpawner.TryFindCaveSpawn"/>) around a target standing
/// underground outside hell: the floor's cave biome and a roll pick the kind (<see cref="CaveSpawnRules.KindFor"/>),
/// its depth the tier (<see cref="CaveDifficulty.TierAt"/>), and the pack mates stay on the leader's biome and tier.
/// At night a spider now and then turns up on the surface too, and scorpions roam the desert's surface (mostly by
/// night). A scorpion's pinch shoves and its sting poisons; out of reach a spider shoots webs that slow
/// (<c>slowness</c>) and a scorpion spits venom, missiles flown like the shards. The broodmother is never spawned here: it is the spider
/// den's miniboss. Every spawn is judged by the global <see cref="MobCaps"/> it shares with the other mob
/// kinds, except a spawn boost's (<see cref="SpawnBoostTable"/>: spiders round a player inside a spider den), which
/// fills its own headroom round that player. Main thread only.
/// </summary>
public sealed class CaveMobManager : RealmMobManager<CaveMob>
{
    private const string ChillEffect = "frostburn";
    private const string SporeEffect = "spore";
    private const string BurningEffect = "burning";
    private const string VenomEffect = "venom";
    private const string SlownessEffect = "slowness";

    private readonly EntityType? _shardlingType;
    private readonly EntityType? _sporelingType;
    private readonly EntityType? _magmabornType;
    private readonly EntityType? _spiderType;
    private readonly EntityType? _broodmotherType;
    private readonly EntityType? _spiderlingType;
    private readonly EntityType? _scorpionType;
    private readonly EntityType? _cinderKnightType;
    private readonly EntityType? _ashcallerType;
    private readonly EntityType? _elementalType;
    private float _surfaceTimer;
    private float _desertTimer;
    private int _surfaceCursor;
    // Each missile carries its launcher's damage: a shard its shardling's and a spit its scorpion's, scaled by the
    // tier, a web a light random sting. A web is drawn as spider silk and a spit as a stinger.
    private readonly MobMissiles _shards = new();
    private readonly MobMissiles _webs = new();
    private readonly MobMissiles _spits = new();
    private readonly MobMissiles _bolts = new();
    // The volcano dungeons' halls: when each one's garrison is raised
    private readonly VolcanoGarrisons _garrisons = new();
    private readonly Func<VolcanoSite, int, bool> _hallGuarded;
    private readonly Func<int, int, int, string, int, bool> _raiseGuard;
    private ChunkManager? _garrisonChunks;
    // The boulders a Magma Elemental's smash shakes loose; null without the elemental
    private readonly VolcanoRockfall? _rockfall;
    private readonly ushort _shardItemId;
    private readonly ushort _boltItemId;
    private readonly ushort _silkItemId;
    private readonly ushort _stingerItemId;

    // The ring search around a target: dark, unlit cave floors whose cave biome holds a cave mob kind
    private static readonly CaveSpawnSearch RingSearch = new(
        MobConfig.CaveMobSpawnMinRadius, MobConfig.CaveMobSpawnMaxRadius, MobConfig.CaveMobSpawnTries,
        MobConfig.CaveMobSearchHalfHeight, MobConfig.CaveMobScanDepth, MobConfig.CaveMobMaxSkyLight,
        MobConfig.CaveMobSpawnBlockLightLimit, CaveSpawnRules.CaveMobMask);

    // A den boost's search round a player in a spider den: dark floors of any cave biome, the den test after
    private static readonly CaveSpawnSearch DenSearch = new(
        SpawnBoostConfig.SpiderSpawnMinRadiusBlocks, SpawnBoostConfig.SpiderSpawnMaxRadiusBlocks,
        SpawnBoostConfig.SpiderSpawnTries, SpawnBoostConfig.SpiderSpawnSearchHalfHeight,
        SpawnBoostConfig.SpiderSpawnScanDepth, MobConfig.CaveMobMaxSkyLight, MobConfig.CaveMobSpawnBlockLightLimit,
        CaveSpawnRules.AllBiomes);

    // The spawn boosts of the kinds it runs (spiders in a den), per player, and the turns of this frame
    private readonly SpawnBoostClock _boosts = new(SpawnBoostTable.RulesFor(static name => Spider.KindOf(name) != null));
    private readonly List<(IMobTarget Target, SpawnBoostRule Rule)> _boostTurns = [];
    private readonly Func<SpawnBoostRule, IMobTarget, int> _boostLiving;
    private readonly Func<IMobTarget, SpawnPlace> _judgePlace;
    private ChunkManager? _boostChunks;

    // A pack mate's search round the leader's floor; its biome mask is narrowed to the leader's biome per spawn
    private static readonly CaveSpawnSearch PackSearch = new(
        1f, MobConfig.CaveMobPackSpawnRadiusBlocks, MobConfig.CaveMobSpawnTries,
        MobConfig.CaveMobPackSearchHalfHeight, MobConfig.CaveMobPackScanDepth, MobConfig.CaveMobMaxSkyLight,
        MobConfig.CaveMobSpawnBlockLightLimit, CaveSpawnRules.CaveMobMask);

    /// <summary>
    /// Validates every kind's content first, so a model missing a part, clip or event fails at startup naming its
    /// file. Any type may be null (unregistered content), which leaves that kind out. Joins <paramref name="caps"/>
    /// (the world's), or caps itself alone when none is given (tests).
    /// </summary>
    public CaveMobManager(EntityType? shardlingType, EntityType? sporelingType, EntityType? magmabornType,
        MobCaps? caps = null, EntityType? spiderType = null, EntityType? broodmotherType = null,
        EntityType? scorpionType = null, EntityType? cinderKnightType = null, EntityType? ashcallerType = null,
        EntityType? elementalType = null, EntityType? spiderlingType = null) : base(caps)
    {
        _boostLiving = (rule, target) => LivingOfRuleWithin(rule, target.Eye);
        _hallGuarded = HallGuarded;
        _raiseGuard = RaiseGuard;
        _judgePlace = target => Places?.Invoke(target) ?? SpawnPlaces.Judge(_boostChunks!, target.Eye, InDen);
        if (spiderlingType != null) Spider.ValidateContent(spiderlingType);
        _spiderlingType = spiderlingType;
        if (elementalType != null) MagmaElemental.ValidateContent(elementalType);
        _elementalType = elementalType;
        if (elementalType != null) _rockfall = new VolcanoRockfall();
        if (cinderKnightType != null) CinderKnight.ValidateContent(cinderKnightType);
        if (ashcallerType != null) Ashcaller.ValidateContent(ashcallerType);
        _cinderKnightType = cinderKnightType;
        _ashcallerType = ashcallerType;
        if (scorpionType != null) Scorpion.ValidateContent(scorpionType);
        _scorpionType = scorpionType;
        if (shardlingType != null) Shardling.ValidateContent(shardlingType);
        if (sporelingType != null) Sporeling.ValidateContent(sporelingType);
        if (magmabornType != null) Magmaborn.ValidateContent(magmabornType);
        if (spiderType != null) Spider.ValidateContent(spiderType);
        if (broodmotherType != null) Spider.ValidateContent(broodmotherType);
        _shardlingType = shardlingType;
        _sporelingType = sporelingType;
        _magmabornType = magmabornType;
        _spiderType = spiderType;
        _broodmotherType = broodmotherType;
        _shardItemId = ContentRegistry.RequireBlock("crystal_block").Id;
        _silkItemId = ContentRegistry.RequireItem("spider_silk").Id;
        _stingerItemId = ContentRegistry.RequireItem("scorpion_stinger").Id;
        _boltItemId = ContentRegistry.RequireItem("ember_shard").Id;
    }

    /// <summary>Crystal shards in flight; drawn like the player's own throws.</summary>
    public IReadOnlyList<ThrownProjectile> Shards => _shards.Flying;

    /// <summary>Spiders' webs in flight; drawn like the player's own throws.</summary>
    public IReadOnlyList<ThrownProjectile> Webs => _webs.Flying;

    /// <summary>Scorpions' spat venom in flight; drawn like the player's own throws.</summary>
    public IReadOnlyList<ThrownProjectile> Spits => _spits.Flying;

    /// <summary>Ashcallers' magma bolts in flight; drawn like the player's own throws.</summary>
    public IReadOnlyList<ThrownProjectile> Bolts => _bolts.Flying;

    /// <summary>Boulders a Magma Elemental's smash shook loose, falling; drawn like the player's own throws.</summary>
    public IReadOnlyList<ThrownProjectile> Boulders => _rockfall?.Flying ?? [];

    /// <summary>Test seam: the cave biome of a spawn floor's standing cell; null reads the world's own
    /// (<see cref="MobSpawner.TryFindCaveSpawn"/>'s default).</summary>
    internal CaveBiomeResolver? Biomes { get; set; }

    /// <summary>Whether a point lies in a spider den (worldgen's <c>SpiderDenSites.TryFindAt</c>, set by an
    /// authoritative world); a spawn floor in one rolls a spider far more often (<see cref="CaveSpawnRules.KindFor"/>).
    /// Null reads no dens.</summary>
    internal Func<Vector3, bool>? InDen { get; set; }

    /// <summary>Test seam: where a player stands for the spawn boosts; null judges the world round them
    /// (<see cref="SpawnPlaces.Judge"/> with <see cref="InDen"/>).</summary>
    internal Func<IMobTarget, SpawnPlace>? Places { get; set; }

    /// <summary>The place a player was last judged in for the spawn boosts.</summary>
    public SpawnPlace BoostPlaceOf(IMobTarget target) => _boosts.PlaceOf(target);

    /// <summary>The body height of the named kind (where a scenario or a ring spawn puts its center above the
    /// feet), or 0 for an unknown kind.</summary>
    public static float HeightOf(string kind) =>
        string.Equals(kind, Shardling.EntityName, StringComparison.OrdinalIgnoreCase) ? MobConfig.CaveShardlingHeight
        : string.Equals(kind, Sporeling.EntityName, StringComparison.OrdinalIgnoreCase) ? MobConfig.CaveSporelingHeight
        : string.Equals(kind, Magmaborn.EntityName, StringComparison.OrdinalIgnoreCase) ? MobConfig.CaveMagmabornHeight
        : string.Equals(kind, Scorpion.EntityName, StringComparison.OrdinalIgnoreCase) ? ScorpionConfig.BodySize
        : string.Equals(kind, CinderKnight.EntityName, StringComparison.OrdinalIgnoreCase) ? MobConfig.CinderKnightHeight
        : string.Equals(kind, Ashcaller.EntityName, StringComparison.OrdinalIgnoreCase) ? MobConfig.AshcallerHeight
        // The elemental starts down in the lava, a puddle
        : string.Equals(kind, MagmaElemental.EntityName, StringComparison.OrdinalIgnoreCase)
            ? MobConfig.MagmaElementalSubmergedHeight
        : Spider.BodySizeOf(kind);

    /// <summary>
    /// Adds a mob of the named kind at an exact body-center position with an explicit depth
    /// <paramref name="tier"/> (clamped): a forced spawn (save restores, a client's mirror, the ring spawner, a
    /// scenario's tier), which may pass the natural cap but never the hard cap. Null for an unknown or unregistered
    /// kind or a full hard cap.
    /// </summary>
    public CaveMob? Spawn(string kind, Vector3 position, int tier, bool spawnIn = true)
    {
        if (Caps.ForcedRoom <= 0) return null;
        var mob = Build(kind, position, tier, spawnIn);
        return mob == null ? null : Track(mob);
    }

    /// <inheritdoc />
    /// <remarks>The tier comes from the spawn point's depth (<see cref="CaveDifficulty.TierAt"/>).</remarks>
    protected override CaveMob? Create(string kind, Vector3 position, bool spawnIn) =>
        Build(kind, position, CaveDifficulty.TierAt(position.Y), spawnIn);

    private CaveMob? Build(string kind, Vector3 position, int tier, bool spawnIn)
    {
        if (_shardlingType != null && string.Equals(kind, Shardling.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Shardling(_shardlingType, position, tier, spawnIn);
        if (_sporelingType != null && string.Equals(kind, Sporeling.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Sporeling(_sporelingType, position, tier, spawnIn);
        if (_magmabornType != null && string.Equals(kind, Magmaborn.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Magmaborn(_magmabornType, position, tier, spawnIn);
        if (Spider.KindOf(kind) is { } spider)
            return SpiderTypeOf(spider) is { } spiderType ? new Spider(spiderType, position, tier, spider, spawnIn) : null;
        if (_scorpionType != null && string.Equals(kind, Scorpion.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Scorpion(_scorpionType, position, tier, spawnIn);
        if (_cinderKnightType != null && string.Equals(kind, CinderKnight.EntityName, StringComparison.OrdinalIgnoreCase))
            return new CinderKnight(_cinderKnightType, position, tier, spawnIn);
        if (_ashcallerType != null && string.Equals(kind, Ashcaller.EntityName, StringComparison.OrdinalIgnoreCase))
            return new Ashcaller(_ashcallerType, position, tier, spawnIn);
        // A boss: never scaled, whatever tier a save or a scenario hands it
        if (_elementalType != null && string.Equals(kind, MagmaElemental.EntityName, StringComparison.OrdinalIgnoreCase))
            return new MagmaElemental(_elementalType, position, 0);
        return null;
    }

    private EntityType? SpiderTypeOf(SpiderKind kind) => kind switch
    {
        SpiderKind.Broodmother => _broodmotherType,
        SpiderKind.Spiderling => _spiderlingType,
        _ => _spiderType,
    };

    /// <summary>Test seam: launches a shard as if a shardling had thrown it, carrying <paramref name="damage"/>.</summary>
    internal ThrownProjectile TestLaunchShard(Vector3 origin, Vector3 velocity, int damage) =>
        _shards.Launch(_shardItemId, origin, velocity, damage);

    /// <summary>Ticks every cave mob and shard against <paramref name="targets"/> (each mob chasing its noticed
    /// target, <see cref="Mob.PickTarget"/>), then the ring spawners; <paramref name="night"/> (0..1, the lighting
    /// clock's) opens the surface to the odd spider.</summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops, IReadOnlyList<IMobTarget> targets,
        BlockDebrisSystem? debris = null, float night = 0f)
    {
        if (chunks == null || targets == null) return;

        UpdateMobs(deltaTime, chunks, drops, targets, debris, MobConfig.CaveMobDespawnRadiusBlocks);
        UpdateMissiles(deltaTime, chunks, targets);
        UpdateSpawning(deltaTime, chunks, targets);
        UpdateBoosts(deltaTime, chunks, targets);
        UpdateSurfaceSpawning(deltaTime, chunks, targets, night);
    }

    // Each boost whose turn came round for a player spawns a group of its kinds on dark floors round that player that
    // lie in a den too, past the local crowd cap (the boost's headroom bounds it) but never past the hard cap
    private void UpdateBoosts(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        _boostChunks = chunks;
        _boosts.Tick(deltaTime, targets, Caps.NaturalSpawns, _judgePlace, _boostLiving, _boostTurns);
        foreach (var (target, rule) in _boostTurns) SpawnInDen(chunks, target, rule);
    }

    private void SpawnInDen(ChunkManager chunks, IMobTarget target, SpawnBoostRule rule)
    {
        if (InDen == null || !MobSpawner.TryFindCaveSpawn(chunks, SpawnOrigin.Of(target), DenSearch, Biomes, out var x,
                out var groundY, out var z, out _))
            return;
        if (!InDen(new Vector3(x + 0.5f, groundY + 1.5f, z + 0.5f))) return;

        var kind = rule.Kinds[Random.Shared.Next(rule.Kinds.Length)];
        var tier = CaveDifficulty.TierAt(groundY + 1);
        if (SpawnBoosted(kind, x, groundY, z, tier) == null) return;

        var group = Random.Shared.Next(rule.GroupMin, rule.GroupMax + 1);
        var leaderEye = new Vector3(x + 0.5f, groundY + 1 + Camera.EyeHeight, z + 0.5f);
        for (var member = 1; member < group; member++)
        {
            if (MobSpawner.TryFindCaveSpawn(chunks, leaderEye, PackSearch with { AllowedBiomes = CaveSpawnRules.AllBiomes },
                    Biomes, out var mx, out var my, out var mz, out _)
                && InDen(new Vector3(mx + 0.5f, my + 1.5f, mz + 0.5f)))
                SpawnBoosted(kind, mx, my, mz, tier);
        }
    }

    // One boosted mob of the kind on floor cell (x, y, z), which may be a champion; null for an unregistered kind or a
    // full hard cap
    private CaveMob? SpawnBoosted(string kind, int x, int y, int z, int tier)
    {
        var mob = Spawn(kind, new Vector3(x + 0.5f, y + 1 + HeightOf(kind) * 0.5f, z + 0.5f), tier);
        if (mob == null) return null;
        mob.IsBoosted = true;
        mob.RollChampion(Random.Shared);
        return mob;
    }

    // A caster's release launches its missile (a shardling's shard, an ashcaller's bolt); a sporeling's burst lands on
    // every non-immune target inside it at the clip's impact, a brute's blow (a magmaborn's, a cinder knight's) on every
    // non-immune target still in reach
    /// <inheritdoc />
    protected override void Attack(CaveMob mob, IReadOnlyList<IMobTarget> targets)
    {
        switch (mob)
        {
            case MagmaElemental elemental:
                if (elemental.TryTakeSpitRelease(out var from, out var aimed))
                    LaunchSpit(from, aimed);
                if (!elemental.TryTakeStrike(out var blow, out var side)) return;
                // A smash shakes boulders loose from the chamber's walls
                if (blow == MagmaElemental.Strike.Smash && elemental.TryGetSite(out var site))
                    _rockfall?.Shake(site, targets, Random.Shared);
                var damage = blow switch
                {
                    MagmaElemental.Strike.Smash => MobConfig.MagmaElementalSmashDamage,
                    MagmaElemental.Strike.Sweep => MobConfig.MagmaElementalSweepDamage,
                    _ => MobConfig.MagmaElementalSlamDamage,
                };
                for (var t = 0; t < targets.Count; t++)
                {
                    var target = targets[t];
                    if (target.IsImmune || !elemental.StrikeCatches(blow, side, target.Eye)) continue;
                    if (!Strike(elemental, target, damage, HitKind.Heavy, MobConfig.MagmaElementalStrikeKnockbackSpeed,
                        MobConfig.MagmaElementalStrikeKnockbackLift)) continue;
                    StatusEffects.Apply(target, BurningEffect, MobConfig.MagmaElementalStrikeBurnScale);
                }
                return;

            case CaveCaster caster:
                if (!caster.TryTakeShotRelease(out var origin, out var velocity)) return;
                if (caster is Ashcaller) _bolts.Launch(_boltItemId, origin, velocity, caster.DangerDamage(caster.ShotDamage));
                else _shards.Launch(_shardItemId, origin, velocity, caster.DangerDamage(caster.ShotDamage));
                return;

            case Sporeling sporeling:
                if (!sporeling.TryTakeBurstImpact()) return;
                for (var t = 0; t < targets.Count; t++)
                {
                    var target = targets[t];
                    if (target.IsImmune || !Sporeling.InBurst(sporeling.Feet, target.Eye)) continue;
                    Strike(sporeling, target, sporeling.BurstDamage, HitKind.Area, MobConfig.CaveSporeKnockbackSpeed,
                        MobConfig.CaveSporeKnockbackLift);
                    StatusEffects.Apply(target, SporeEffect, MobConfig.CaveSporeScale);
                }
                return;

            case MeleeBrute brute:
                if (!brute.TryTakeMeleeImpact()) return;
                var tuning = brute.Tuning;
                for (var t = 0; t < targets.Count; t++)
                {
                    var target = targets[t];
                    if (target.IsImmune || !brute.InMeleeReach(brute.Position, target.Eye)) continue;
                    if (!Strike(brute, target, brute.MeleeDamage, HitKind.Melee, tuning.KnockbackSpeed, tuning.KnockbackLift)) continue;
                    StatusEffects.Apply(target, BurningEffect, tuning.BurnScale);
                }
                return;

            case Spider spider:
                if (!spider.TryTakeImpact(out var web)) return;
                if (web)
                {
                    spider.ReleaseShot(SpiderConfig.WebSpeed, out var webFrom, out var webVelocity);
                    _webs.Launch(_silkItemId, webFrom, webVelocity, spider.DangerDamage(Spider.RollWebDamage()));
                    return;
                }

                for (var t = 0; t < targets.Count; t++)
                {
                    var target = targets[t];
                    if (target.IsImmune || !spider.InBiteReach(spider.Position, target.Eye)) continue;
                    if (!Strike(spider, target, spider.BiteDamage, HitKind.Melee, spider.KnockbackSpeed, spider.KnockbackLift)) continue;
                    StatusEffects.Apply(target, VenomEffect, spider.VenomScale);
                }
                return;

            case Scorpion scorpion:
                if (!scorpion.TryTakeStrike(out var strike)) return;
                if (strike == ScorpionStrike.Spit)
                {
                    scorpion.ReleaseShot(ScorpionConfig.SpitSpeed, out var spitFrom, out var spitVelocity);
                    _spits.Launch(_stingerItemId, spitFrom, spitVelocity, scorpion.DangerDamage(scorpion.SpitDamage));
                    return;
                }

                for (var t = 0; t < targets.Count; t++)
                {
                    var target = targets[t];
                    if (target.IsImmune || !Scorpion.InAttackReach(scorpion.Position, target.Eye)) continue;
                    if (strike == ScorpionStrike.Pinch)
                    {
                        Strike(scorpion, target, scorpion.PinchDamage, HitKind.Melee, ScorpionConfig.PinchKnockbackSpeed,
                            ScorpionConfig.PinchKnockbackLift);
                        continue;
                    }

                    if (!Strike(scorpion, target, scorpion.StingDamage, HitKind.Melee, ScorpionConfig.StingKnockbackSpeed,
                        ScorpionConfig.StingKnockbackLift)) continue;
                    StatusEffects.Apply(target, VenomEffect, ScorpionConfig.StingVenomScale);
                }
                return;
        }
    }

    // An elemental's spit: the aimed bolt and its fan, turned about the vertical round it
    private void LaunchSpit(Vector3 from, Vector3 aimed)
    {
        const int bolts = MobConfig.MagmaElementalSpitBolts;
        for (var i = 0; i < bolts; i++)
        {
            var angle = (i - (bolts - 1) * 0.5f) * MobConfig.MagmaElementalSpitSpreadDegrees * (MathF.PI / 180f);
            var velocity = Vector3.Transform(aimed, Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle));
            _bolts.Launch(_boltItemId, from, velocity, MobConfig.MagmaElementalBoltDamage);
        }
    }

    /// <inheritdoc />
    protected override float ShoveSpeedOf(CaveMob mob) => mob switch
    {
        // Rooted in the lava: nothing shoves it
        MagmaElemental => 0f,
        MeleeBrute brute => brute.Tuning.ShoveSpeed,
        CaveCaster caster => caster.Tuning.ShoveSpeed,
        CrawlerMob crawler => crawler.ShoveSpeed,
        _ => MobConfig.CaveSporelingShoveSpeed,
    };

    // Shards chill, webs slow, spat venom poisons and magma bolts burn; a smash's boulders crush
    private void UpdateMissiles(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        UpdateMissiles(_shards, deltaTime, chunks, targets, MobConfig.CaveShardKnockbackSpeed, ChillEffect,
            MobConfig.CaveShardChillScale, _shardlingType?.DisplayName);
        UpdateMissiles(_webs, deltaTime, chunks, targets, SpiderConfig.WebKnockbackSpeed, SlownessEffect,
            SpiderConfig.WebSlownessScale, _spiderType?.DisplayName);
        UpdateMissiles(_spits, deltaTime, chunks, targets, ScorpionConfig.SpitKnockbackSpeed, VenomEffect,
            ScorpionConfig.SpitVenomScale, _scorpionType?.DisplayName);
        UpdateMissiles(_bolts, deltaTime, chunks, targets, MobConfig.AshcallerBoltKnockbackSpeed, BurningEffect,
            MobConfig.AshcallerBoltBurnScale, _ashcallerType?.DisplayName);
        if (_rockfall == null) return;
        _rockfall.Update(deltaTime, chunks, targets);
        var crushed = _rockfall.Hits;
        for (var i = 0; i < crushed.Count; i++)
            Hit(crushed[i].Target, MobConfig.MagmaElementalRockfallDamage, HitKind.Area, crushed[i].Position,
                MobConfig.MagmaElementalRockfallKnockbackSpeed, MobConfig.MagmaElementalRockfallKnockbackLift,
                _elementalType?.DisplayName);
    }

    // A missile flies under gravity; any target it touches stops it, and the first non-immune one takes its damage
    // and the kind's effect. A missile that strikes a block or outlives its flight is spent.
    private void UpdateMissiles(MobMissiles missiles, float deltaTime, ChunkManager chunks,
        IReadOnlyList<IMobTarget> targets, float knockbackSpeed, string effect, float effectScale, string? source)
    {
        missiles.Update(deltaTime, chunks, targets);

        var hits = missiles.Hits;
        for (var i = 0; i < hits.Count; i++)
        {
            var hit = hits[i];
            Hit(hit.Target, hit.Damage, HitKind.Projectile, hit.Position, knockbackSpeed, 0f, source);
            StatusEffects.Apply(hit.Target, effect, effectScale);
        }
    }

    // The volcano dungeons' halls first (VolcanoGarrisons, their own rule and no ring). Then each turn of the shared
    // timer tries the ring round the next target in turn: nothing round a target in a volcano's dungeon; otherwise only
    // a target standing underground outside hell is searched around, the floor's cave biome picking the kind and its
    // depth the tier.
    private void UpdateSpawning(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        if (Caps.NaturalSpawns && (_cinderKnightType != null || _ashcallerType != null))
        {
            _garrisonChunks = chunks;
            _garrisons.Update(deltaTime, targets, _hallGuarded, _raiseGuard);
        }
        if (_shardlingType == null && _sporelingType == null && _magmabornType == null && _spiderType == null
            && _scorpionType == null && _cinderKnightType == null && _ashcallerType == null) return;
        if (!TryTakeSpawnTurn(deltaTime, targets, MobConfig.CaveMobSpawnIntervalSeconds, out var target)) return;

        var eye = target.Eye;
        if (VolcanoShaftSpawns.TargetInDungeon(eye)) return;
        if (HellGenerator.InHell(MathUtils.FloorToInt(eye.Y - Camera.EyeHeight))) return;
        if (!MobSpawner.TargetUnderground(chunks, eye)) return;

        // Spiders take any cave and scorpions the desert's, so with them the ring accepts every biome's floor
        var spiders = _spiderType != null;
        var scorpions = _scorpionType != null;
        var search = spiders || scorpions ? RingSearch with { AllowedBiomes = CaveSpawnRules.AllBiomes } : RingSearch;
        if (!MobSpawner.TryFindCaveSpawn(chunks, SpawnOrigin.Of(target), search, Biomes, out var x, out var groundY, out var z,
                out var biome))
            return;

        var inDen = InDen?.Invoke(new Vector3(x + 0.5f, groundY + 1.5f, z + 0.5f)) == true;
        var kind = CaveSpawnRules.KindFor(biome, Random.Shared.NextSingle(), spiders, scorpions, inDen);
        if (kind == null) return;

        var tier = CaveDifficulty.TierAt(groundY + 1);
        if (SpawnOnFloor(kind, x, groundY, z, tier) == null) return;

        var packMax = kind == Spider.EntityName ? SpiderConfig.CavePackMaxSize
            : kind == Scorpion.EntityName ? ScorpionConfig.CavePackMaxSize
            : MobConfig.CaveMobPackMaxSize;
        var pack = 1 + Random.Shared.Next(packMax);
        var leaderEye = new Vector3(x + 0.5f, groundY + 1 + Camera.EyeHeight, z + 0.5f);
        var packSearch = PackSearch with { AllowedBiomes = CaveSpawnRules.Bit(biome) };
        for (var member = 1; member < pack && Caps.AllowsNaturalSpawn; member++)
        {
            if (MobSpawner.TryFindCaveSpawn(chunks, leaderEye, packSearch, Biomes, out var mx, out var my, out var mz,
                    out _))
                SpawnOnFloor(kind, mx, my, mz, tier);
        }
    }

    // A volcano dungeon's guard keeps to the halls: it chases nobody who is where no guard follows
    // (VolcanoShaftSpawns.GuardFollows) and strolls to no such place
    /// <inheritdoc />
    protected override int PickTarget(CaveMob mob, IReadOnlyList<IMobTarget> targets, float deltaTime, ChunkManager chunks)
    {
        var chased = base.PickTarget(mob, targets, deltaTime, chunks);
        return chased >= 0 && Refuses(mob, targets[chased].Eye) ? -1 : chased;
    }

    /// <inheritdoc />
    protected override Vector3? WanderGoalOf(CaveMob mob, IReadOnlyList<IMobTarget> targets, float deltaTime,
        ChunkManager chunks)
    {
        var goal = base.WanderGoalOf(mob, targets, deltaTime, chunks);
        return goal is { } point && Refuses(mob, point) ? null : goal;
    }

    private static bool Refuses(CaveMob mob, Vector3 point) =>
        mob is CinderKnight or Ashcaller && !VolcanoShaftSpawns.GuardFollows(mob.Position, point);

    // Whether a volcano dungeon's hall still holds one of its guards
    private bool HallGuarded(VolcanoSite site, int floor)
    {
        foreach (var mob in Mobs)
            if (mob is CinderKnight or Ashcaller && !mob.IsDying && VolcanoShaftSpawns.InHall(site, floor, mob.Position))
                return true;
        return false;
    }

    // One guard of a hall's garrison on its post's floor cell: past the natural caps (a garrison is a fixed handful,
    // not a ring spawn) but never the hard cap, and only once the post's chunk is loaded
    private bool RaiseGuard(int x, int groundY, int z, string kind, int tier)
    {
        if (!_garrisonChunks!.TryGetCell(x, groundY, z, out var id, out _) || !BlockType.IsSolid(id)) return false;
        return Spawn(kind, new Vector3(x + 0.5f, groundY + 1 + HeightOf(kind) * 0.5f, z + 0.5f), tier) != null;
    }

    // The crawlers of the surface, each on its own timer under the shared natural cap: the odd spider at night, and
    // the desert's scorpions, mostly by night
    private void UpdateSurfaceSpawning(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float night)
    {
        if (targets.Count == 0 || !Caps.AllowsNaturalSpawn) return;
        var isNight = night >= 0.5f;

        if (_spiderType != null && isNight)
        {
            _surfaceTimer += deltaTime * Caps.SpawnHaste;
            if (_surfaceTimer >= SpiderConfig.SurfaceSpawnIntervalSeconds)
            {
                _surfaceTimer = 0f;
                if (Random.Shared.NextSingle() < SpiderConfig.SurfaceSpawnChance
                    && TryFindSurface(chunks, targets, SpiderConfig.SurfaceSpawnMinRadius,
                        SpiderConfig.SurfaceSpawnMaxRadius, SpiderConfig.SurfaceSpawnTries, out var x, out var y, out var z))
                    SpawnOnFloor(Spider.EntityName, x, y, z, tier: 0);
            }
        }

        if (_scorpionType == null) return;
        _desertTimer += deltaTime * Caps.SpawnHaste;
        if (_desertTimer < ScorpionConfig.SurfaceSpawnIntervalSeconds) return;
        _desertTimer = 0f;
        if (!CaveSpawnRules.ScorpionSurfaces(isNight, Random.Shared.NextSingle())) return;
        // The desert's own: a column of any other biome spawns none, and neither does a mountain column above it
        if (TryFindSurface(chunks, targets, ScorpionConfig.SurfaceSpawnMinRadius, ScorpionConfig.SurfaceSpawnMaxRadius,
                ScorpionConfig.SurfaceSpawnTries, out var sx, out var sy, out var sz)
            && CaveSpawnRules.ScorpionSurfaceBiome(MobSpawner.SurfaceBiomeAt(chunks, sx, sz))
            && !WildlifeSpawnRules.IsHighland(sy))
            SpawnOnFloor(Scorpion.EntityName, sx, sy, sz, tier: 0);
    }

    // A dry surface column in the ring of the next target in turn, unless that target is underground or in hell
    private bool TryFindSurface(ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float minRadius, float maxRadius,
        int tries, out int x, out int groundY, out int z)
    {
        x = groundY = z = 0;
        var index = _surfaceCursor % targets.Count;
        _surfaceCursor = index + 1;
        var target = targets[index];
        if (HellGenerator.InHell(MathUtils.FloorToInt(target.Eye.Y - Camera.EyeHeight))) return false;
        if (MobSpawner.TargetUnderground(chunks, target.Eye)) return false;
        return MobSpawner.TryFindSurfaceSpawn(chunks, SpawnOrigin.Of(target), minRadius, maxRadius, tries, out x,
            out groundY, out z);
    }

    // One natural mob of the kind standing on floor cell (x, y, z) at the given tier, which may be a champion; null when
    // the kind is not registered, the spot is already crowded (MobCaps.AllowsNaturalSpawnAt) or the hard cap is full
    private CaveMob? SpawnOnFloor(string kind, int x, int y, int z, int tier)
    {
        var at = new Vector3(x + 0.5f, y + 1 + HeightOf(kind) * 0.5f, z + 0.5f);
        if (!Caps.AllowsNaturalSpawnAt(at)) return null;
        var mob = Spawn(kind, at, tier);
        mob?.RollChampion(Random.Shared);
        return mob;
    }
}
