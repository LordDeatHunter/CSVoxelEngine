using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Particles;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// Owns the mobs of the Lost Garden's rooms (<see cref="WokenStatue"/>s, <see cref="Thornling"/>s,
/// <see cref="SpitterBloom"/>s, <see cref="MossBoar"/>es and <see cref="DriftSpore"/>s) and the seeds they spit, on the
/// shared realm frame (<see cref="RealmMobManager{TMob}"/>). Nothing spawns on its own: the dungeon raises a room's mobs
/// (<see cref="TrySpawn(string, Vector3)"/>) under this manager's own cap, and they are let go like the volcano's guards
/// once every player is far off. A hidden mob waits without a target until a player comes near, a blow finds it, or its
/// room calls (<see cref="WakeWithin"/>); a thornling that jumps up calls its pack. Main thread only.
/// </summary>
public sealed class GardenMobManager : RealmMobManager<GardenMob>
{
    // One kind: its body height, the check of its content and how it is built at a body center
    private sealed record Kind(float Height, Action<EntityType> Validate,
        Func<EntityType, Vector3, GardenMobState, bool, GardenMob> Build);

    // A kind that hides skips the spawn pop when it starts hidden: a statue that pops up is no statue
    private static readonly Dictionary<string, Kind> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        [WokenStatue.EntityName] = new(GardenMobConfig.StatueHeight, WokenStatue.ValidateContent,
            static (type, at, state, spawnIn) => new WokenStatue(type, at, spawnIn && !state.Dormant)),
        [Thornling.EntityName] = new(GardenMobConfig.ThornlingHeight, Thornling.ValidateContent,
            static (type, at, state, spawnIn) => new Thornling(type, at, spawnIn && !state.Dormant)),
        [SpitterBloom.EntityName] = new(GardenMobConfig.BloomHeight, SpitterBloom.ValidateContent,
            static (type, at, state, spawnIn) => new SpitterBloom(type, at, state.Face, spawnIn)),
        [MossBoar.EntityName] = new(GardenMobConfig.BoarHeight, MossBoar.ValidateContent,
            static (type, at, state, spawnIn) => new MossBoar(type, at, state.Harry, spawnIn)),
        [DriftSpore.EntityName] = new(GardenMobConfig.SporeHeight, DriftSpore.ValidateContent,
            static (type, at, state, spawnIn) => new DriftSpore(type, at, state.HomeHeight, spawnIn)),
    };

    private readonly ChunkManager _chunks;
    private readonly Dictionary<string, EntityType> _types = new(StringComparer.OrdinalIgnoreCase);
    private readonly MobMissiles _seeds = new();
    private readonly MobMissiles _bolts = new();
    private readonly ushort _seedItemId;
    private readonly ushort _boltItemId;

    /// <summary>
    /// Validates every registered kind's content first, so a model missing a part, clip or event fails at startup naming
    /// its file. A kind <paramref name="typeOf"/> has no type for is left out. Joins <paramref name="caps"/> (the world's),
    /// or caps itself alone when none is given (tests).
    /// </summary>
    public GardenMobManager(ChunkManager chunks, Func<string, EntityType?> typeOf, MobCaps? caps = null) : base(caps)
    {
        _chunks = chunks;
        foreach (var (name, kind) in Kinds)
        {
            if (typeOf(name) is not { } type) continue;
            kind.Validate(type);
            _types[name] = type;
        }
        // Without a shooter (a headless test's partial content) its seed is never looked up
        if (_types.ContainsKey(SpitterBloom.EntityName))
            _seedItemId = ContentRegistry.RequireItem(SpitterBloom.SeedItemName).Id;
        if (_types.ContainsKey(DriftSpore.EntityName))
            _boltItemId = ContentRegistry.RequireItem(DriftSpore.SeedItemName).Id;
    }

    /// <summary>The blooms' seeds in flight; drawn and mirrored like the player's own throws.</summary>
    public IReadOnlyList<ThrownProjectile> Seeds => _seeds.Flying;

    /// <summary>The drift spores' bolts in flight.</summary>
    public IReadOnlyList<ThrownProjectile> Bolts => _bolts.Flying;

    /// <summary>The entity file names of the kinds it runs.</summary>
    public static IReadOnlyCollection<string> Names => Kinds.Keys;

    /// <summary>A mob of kind <paramref name="type"/> at a body center in the given <paramref name="state"/>, belonging to no
    /// world (a model viewer's), or null for a kind this manager does not run.</summary>
    public static GardenMob? Build(EntityType type, Vector3 center, GardenMobState state, bool spawnIn) =>
        Kinds.TryGetValue(type.Name, out var kind) ? kind.Build(type, center, state, spawnIn) : null;

    /// <summary>The body height of the named kind (its center stands half of it above the feet), or 0 for a kind this
    /// manager does not run.</summary>
    public static float HeightOf(string kind) => Kinds.TryGetValue(kind, out var known) ? known.Height : 0f;

    /// <summary>
    /// Raises one mob of the named kind for a room, with its feet at <paramref name="feet"/>: a statue or a thornling hidden,
    /// and a bloom on the first face of that cell with a block behind it (floor, ceiling, then walls). False for an
    /// unknown kind, a bloom in open air, or with <see cref="GardenMobConfig.MaxAlive"/> alive.
    /// </summary>
    internal bool TrySpawn(string entityName, Vector3 feet) => TrySpawn(entityName, feet, out _);

    /// <summary><see cref="TrySpawn(string, Vector3)"/>, giving the mob back.</summary>
    internal bool TrySpawn(string entityName, Vector3 feet, [NotNullWhen(true)] out GardenMob? mob)
    {
        mob = null;
        var face = GardenFace.Floor;
        if (string.Equals(entityName, SpitterBloom.EntityName, StringComparison.OrdinalIgnoreCase))
        {
            if (GardenFaces.FindIn(_chunks, feet) is not { } found) return false;
            face = found;
        }
        return TrySpawn(entityName, feet, new GardenMobState(Dormant: true, Face: face), out mob);
    }

    /// <summary><see cref="TrySpawn(string, Vector3)"/> for a fight already on: a mob that hides comes out at once.</summary>
    internal bool TrySpawnAwake(string entityName, Vector3 feet)
    {
        if (!TrySpawn(entityName, feet, out var mob)) return false;
        mob.Wake();
        return true;
    }

    /// <summary>
    /// <see cref="TrySpawn(string, Vector3)"/> with everything asked for: whether it hides, a bloom's face, a boar that
    /// harries, a spore's height (<paramref name="state"/>), and which way it stands (<paramref name="yaw"/> in radians, a
    /// quarter turn at random when null).
    /// </summary>
    internal bool TrySpawn(string entityName, Vector3 feet, GardenMobState state, [NotNullWhen(true)] out GardenMob? mob,
        float? yaw = null)
    {
        mob = null;
        if (LivingCount >= GardenMobConfig.MaxAlive) return false;
        mob = Place(entityName, feet + new Vector3(0f, HeightOf(entityName) * 0.5f, 0f), state, spawnIn: true);
        if (mob == null) return false;
        // A bloom on a wall already looks out of it
        if (mob is not SpitterBloom || yaw != null)
            mob.StandFacing(yaw ?? Random.Shared.Next(4) * MathF.PI * 0.5f);
        return true;
    }

    /// <summary>
    /// Brings in a mob a garden boss calls into its hall, awake: a boar that harries and a bloom where there is floor to
    /// stand on, a spore in open air, thrown out when the call says so. The garrison's own cap does not count for it (the
    /// boss has one of its own, and rooms left unfinished must not run its fight dry). Null when it does not fit there.
    /// </summary>
    internal GardenMob? Summon(GardenCall call)
    {
        var flies = string.Equals(call.Kind, DriftSpore.EntityName, StringComparison.OrdinalIgnoreCase);
        if (!(flies ? IsOpenAir(call.Feet) : GardenLife.IsFreeGround(_chunks, call.Feet))) return null;
        var mob = Place(call.Kind, call.Feet + new Vector3(0f, HeightOf(call.Kind) * 0.5f, 0f),
            new GardenMobState(Harry: true, HomeHeight: call.HomeHeight), spawnIn: true);
        mob?.StandFacing(Random.Shared.Next(4) * MathF.PI * 0.5f);
        if (mob is DriftSpore spore && call.Launch != Vector3.Zero) spore.Throw(call.Launch);
        return mob;
    }

    private bool IsOpenAir(Vector3 point)
    {
        var (x, y, z) = point.BlockCell();
        return _chunks.TryGetCell(x, y, z, out var id, out var state) && !BlockType.IsSolidCell(id, state);
    }

    /// <summary>Adds a mob of the named kind at an exact body center in the given <paramref name="state"/>, under the hard
    /// cap only: a save's restore and a client's mirror. Null for an unknown kind or a full hard cap.</summary>
    internal GardenMob? Place(string entityName, Vector3 center, GardenMobState state, bool spawnIn)
    {
        if (Caps.ForcedRoom <= 0 || !_types.TryGetValue(entityName, out var type)
            || Build(type, center, state, spawnIn) is not { } mob)
            return null;
        // The dungeon's garrison never fills the natural cap, a restored one neither
        mob.IsBoosted = true;
        if (state.Dormant) mob.Hide();
        return Track(mob);
    }

    /// <summary>Calls every hidden mob within <paramref name="radius"/> of <paramref name="center"/> out (a room that
    /// begins its fight); returns how many came.</summary>
    internal int WakeWithin(Vector3 center, float radius) => WakeWithin(center, radius, thornlingsOnly: false);

    private int WakeWithin(Vector3 center, float radius, bool thornlingsOnly)
    {
        var woken = 0;
        foreach (var mob in Mobs)
        {
            if (!mob.IsDormant || mob.IsHeld || (thornlingsOnly && mob is not Thornling)) continue;
            if (Vector3.DistanceSquared(mob.Position, center) > radius * radius) continue;
            mob.Wake();
            woken++;
        }
        return woken;
    }

    /// <inheritdoc />
    protected override GardenMob? Create(string kind, Vector3 position, bool spawnIn) =>
        _types.TryGetValue(kind, out var type) ? Build(type, position, default, spawnIn) : null;

    /// <summary>Ticks every garden mob and seed against <paramref name="targets"/>.</summary>
    public void Update(float deltaTime, DropManager drops, IReadOnlyList<IMobTarget> targets,
        BlockDebrisSystem? debris = null)
    {
        UpdateMobs(deltaTime, _chunks, drops, targets, debris, GardenMobConfig.DespawnRadiusBlocks);
        for (var i = 0; i < Mobs.Count; i++)
            if (Mobs[i] is Thornling thornling && thornling.TakeRoused())
                WakeWithin(thornling.Position, GardenMobConfig.ThornlingPackWakeRadius, thornlingsOnly: true);
        UpdateMissiles(_seeds, SpitterBloom.EntityName, GardenMobConfig.BloomSeedKnockbackSpeed, deltaTime, targets);
        UpdateMissiles(_bolts, DriftSpore.EntityName, GardenMobConfig.SporeShotKnockbackSpeed, deltaTime, targets);
    }

    /// <inheritdoc />
    protected override int PickTarget(GardenMob mob, IReadOnlyList<IMobTarget> targets, float deltaTime,
        ChunkManager chunks)
    {
        if (mob.IsDormant)
        {
            if (SomebodyNear(mob, targets, chunks)) mob.Wake();
            return -1;
        }
        // The shared rule still runs for a harrying boar: it keeps what every mob knows (blindness, idle time)
        var noticed = base.PickTarget(mob, targets, deltaTime, chunks);
        return mob is MossBoar { Harries: true, IsBlinded: false } boar ? boar.HarriedTarget(targets, deltaTime) : noticed;
    }

    // Whether a player who can be hurt stands in the hidden mob's wake radius with nothing between them; a sneaking one gets
    // closer
    private static bool SomebodyNear(GardenMob mob, IReadOnlyList<IMobTarget> targets, ChunkManager chunks)
    {
        if (mob.IsDying || mob.IsHeld) return false;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsDead || target.IsImmune) continue;
            var radius = MobTargets.NoticeRadius(target, mob.WakeRadius);
            if (Vector3.DistanceSquared(target.Eye, mob.Position) <= radius * radius
                && MobTargets.MeleeLineClear(mob.Position, target.Eye, chunks))
                return true;
        }
        return false;
    }

    /// <inheritdoc />
    protected override Vector3? WanderGoalOf(GardenMob mob, IReadOnlyList<IMobTarget> targets, float deltaTime,
        ChunkManager chunks) =>
        mob.Strolls ? base.WanderGoalOf(mob, targets, deltaTime, chunks) : null;

    /// <inheritdoc />
    /// <remarks>A room's garrison waits however long it takes; only distance lets it go.</remarks>
    protected override bool DespawnsWhenIdle(GardenMob mob) => false;

    /// <inheritdoc />
    protected override bool DropsLoot(GardenMob mob) => mob.DropsLoot;

    /// <inheritdoc />
    protected override float ShoveSpeedOf(GardenMob mob) => mob.ShoveSpeed;

    /// <inheritdoc />
    protected override void Attack(GardenMob mob, IReadOnlyList<IMobTarget> targets)
    {
        switch (mob)
        {
            case WokenStatue statue:
                StatueBlow(statue, targets);
                break;
            case Thornling thornling:
                ThornlingBlow(thornling, targets);
                break;
            case SpitterBloom bloom:
                BloomBlow(bloom, targets);
                break;
            case MossBoar boar:
                BoarBlow(boar, targets);
                break;
            case DriftSpore spore when spore.TakeShot(out var origin, out var velocity):
                _bolts.Launch(_boltItemId, origin, velocity, spore.DangerDamage(GardenMobConfig.SporeShotDamage),
                    gravityScale: 0f, GardenMobConfig.SporeShotLifeSeconds);
                break;
        }
    }

    private void StatueBlow(WokenStatue statue, IReadOnlyList<IMobTarget> targets)
    {
        if (!statue.TakeImpact()) return;
        foreach (var target in targets)
        {
            if (!statue.StrikeReaches(target.Eye) || !Exposed(target, statue.Position)) continue;
            if (statue.IsSlam)
                Strike(statue, target, GardenMobConfig.StatueSlamDamage, HitKind.Area,
                    GardenMobConfig.StatueSlamKnockbackSpeed, GardenMobConfig.StatueSlamKnockbackLift);
            else
                Strike(statue, target, GardenMobConfig.StatueMeleeDamage, HitKind.Heavy,
                    GardenMobConfig.StatueKnockbackSpeed, GardenMobConfig.StatueKnockbackLift);
        }
    }

    private void ThornlingBlow(Thornling thornling, IReadOnlyList<IMobTarget> targets)
    {
        var clawed = thornling.TakeImpact();
        if (!clawed && !thornling.IsLeaping) return;
        foreach (var target in targets)
        {
            var leapt = thornling.LeapTouches(target.Eye);
            var reached = leapt || (clawed && MobTargets.InMeleeReach(thornling.Position, target.Eye,
                GardenMobConfig.ThornlingMeleeReach));
            if (!reached || !Exposed(target, thornling.Position)) continue;
            if (leapt) thornling.EndLeap();
            Strike(thornling, target, GardenMobConfig.ThornlingHitDamage, HitKind.Melee,
                GardenMobConfig.ThornlingKnockbackSpeed, GardenMobConfig.ThornlingKnockbackLift);
        }
    }

    // A fan of seeds round the middle one, or a snap at somebody close
    private void BloomBlow(SpitterBloom bloom, IReadOnlyList<IMobTarget> targets)
    {
        if (bloom.TakeVolley(out var origin, out var velocity))
        {
            var damage = bloom.DangerDamage(GardenMobConfig.BloomSeedDamage);
            for (var i = 0; i < GardenMobConfig.BloomSeedCount; i++)
            {
                var turn = MathUtils.ToRadians((i - (GardenMobConfig.BloomSeedCount - 1) * 0.5f)
                                               * GardenMobConfig.BloomFanDegrees);
                _seeds.Launch(_seedItemId, origin, GoblinAim.ScatterVelocity(velocity, turn, 0f, 1f), damage,
                    GardenMobConfig.BloomSeedGravityScale);
            }
        }

        if (!bloom.TakeImpact()) return;
        foreach (var target in targets)
            if (bloom.SnapReaches(target.Eye) && Exposed(target, bloom.HeadPoint))
                Strike(bloom, target, GardenMobConfig.BloomSnapDamage, HitKind.Melee,
                    GardenMobConfig.BloomSnapKnockbackSpeed, GardenMobConfig.BloomSnapKnockbackLift);
    }

    private void BoarBlow(MossBoar boar, IReadOnlyList<IMobTarget> targets)
    {
        var gored = boar.TakeImpact();
        if (!gored && boar.Stance != BoarStance.Charging) return;
        foreach (var target in targets)
        {
            if (gored && boar.GoreReaches(target.Eye) && Exposed(target, boar.Position))
                Strike(boar, target, GardenMobConfig.BoarGoreDamage, HitKind.Heavy,
                    GardenMobConfig.BoarGoreKnockbackSpeed, GardenMobConfig.BoarGoreKnockbackLift);
            if (!target.IsImmune && boar.RunsDown(target))
                Strike(boar, target, GardenMobConfig.BoarChargeDamage, HitKind.Heavy,
                    GardenMobConfig.BoarChargeKnockbackSpeed, GardenMobConfig.BoarChargeKnockbackLift);
        }
    }

    // Whether a blow from the given point can hurt the target: not an immune one, nor one behind a block
    private bool Exposed(IMobTarget target, Vector3 from) =>
        !target.IsImmune && MobTargets.MeleeLineClear(from, target.Eye, _chunks);

    private void UpdateMissiles(MobMissiles missiles, string shooter, float knockback, float deltaTime,
        IReadOnlyList<IMobTarget> targets)
    {
        missiles.Update(deltaTime, _chunks, targets);
        for (var i = 0; i < missiles.Hits.Count; i++)
        {
            var hit = missiles.Hits[i];
            Hit(hit.Target, hit.Damage, HitKind.Projectile, hit.Position, knockback, 0f,
                _types.GetValueOrDefault(shooter)?.DisplayName);
        }
    }
}
