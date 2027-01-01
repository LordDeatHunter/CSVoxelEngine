using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Guarding;
using VoxelEngine.Entities.Hazards;
using VoxelEngine.Interaction;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Quests;
using VoxelEngine.Status;

namespace VoxelEngine.Entities;

/// <summary>
/// A living hostile entity: the state every mob kind shares (its <see cref="EntityType"/>,
/// body center, health, facing and hit flash) plus the body dimensions the targeting, projectile
/// and healthbar code reads, so those paths serve every mob kind through one list instead of one
/// code path per kind. Main thread only.
/// </summary>
public abstract class Mob
{
    /// <summary>Hit flash amount, snapped to 1 by <see cref="TakeDamage"/>; each subclass fades it.</summary>
    protected float _hitFlash;

    /// <summary>How long a killed mob stays on screen playing its death before it is removed.</summary>
    public const float DefaultDeathSeconds = 0.5f;

    /// <summary>How long a fresh mob takes to pop in.</summary>
    public const float SpawnInSeconds = 0.35f;

    private float _deathTime;
    private float _spawnTime;
    private Spring _kick = new(3.5f, 0.3f);

    protected Mob(EntityType type, Vector3 position)
    {
        if (type.MaxHealth < 1)
            throw new InvalidOperationException($"Entity '{type.Name}' has no hp; a mob needs a health pool.");
        Type = type;
        Position = position;
        Health = type.MaxHealth;
        // The kind's own immunities, and whatever stands fire to burning
        Effects.ImmunityCheck = effect => type.Immune.Contains(effect)
                                          || (IsFireProof && effect == RegionDanger.BurningEffect);
        _hazards = new MobHazards(this);
    }

    public EntityType Type { get; }

    /// <summary>
    /// Whether fire does nothing to this mob: a kind of hell or made of fire (the entity file's <c>fireProof</c>), or a
    /// champion with the fireproof trait. The one question every source of fire asks: lava, block fires and campfires
    /// (<see cref="Harm"/>), the burning effect whoever applies it (<see cref="Effects"/>), and the spells and missiles
    /// made of it (<see cref="ShrugsOff"/>).
    /// </summary>
    public bool IsFireProof => Type.FireProof || Trait == ChampionTrait.Fireproof;

    /// <summary>What of the world hurts this mob: what its hazards bill (<see cref="UpdateHazards"/>) and what it keeps
    /// out of when it moves by itself.</summary>
    public MobHarm Harm => new(
        Lava: !IsFireProof && !Type.LavaProof,
        Fire: !IsFireProof && !Type.Immune.Contains(RegionDanger.BurningEffect),
        Water: Type.WeakTo.Contains(MobWater.SoakedEffect),
        Thorns: !IsAmbient && !Type.ThornProof,
        Mire: SinksInMire);

    /// <summary>Whether quicksand and deep mud take this body in (<see cref="Mires.MireRules"/>). False by default: a body
    /// with a motion of its own (a slime, a worm) stands on them as on any ground.</summary>
    protected virtual bool SinksInMire => false;

    /// <summary>The status effect of deep cold: what frost spells, frost bites and rimesteel leave.</summary>
    public const string FrostEffect = "frostburn";

    /// <summary>Whether frost bites this kind harder (its <c>weakTo</c> names <see cref="FrostEffect"/>): the effect's
    /// ticks, a frost spell's own hit and the blow of a weapon that leaves it.</summary>
    public bool IsWeakToFrost => Type.WeakTo.Contains(FrostEffect);

    /// <summary>Whether this mob flies (<see cref="RiggedMob.Fly"/>): no gravity, no fall damage, no ledge
    /// caution, a 3D wander goal and a 3D knock. Fixed by its kind, so nothing about it rides the wire.</summary>
    public virtual bool Flies => false;

    /// <summary>Body center.</summary>
    public Vector3 Position { get; protected set; }

    public int Health { get; protected set; }

    /// <summary>This mob's full health: its kind's pool (<see cref="EntityType.MaxHealth"/>), or a
    /// subclass's own (a slime scales it by its size). A subclass that overrides it sets
    /// <see cref="Health"/> to it in its constructor, since the base constructor cannot.</summary>
    public int MaxHealth => RegionDanger.ChampionScaled(BaseMaxHealth, IsChampion, MobConfig.ChampionHealthFactor);

    /// <summary>The pool before a champion's boost: its kind's scaled to its danger tier, or a subclass's own (a slime's
    /// by its size, a layer mob's by its layer).</summary>
    protected virtual int BaseMaxHealth => RegionDanger.Scale(Type.MaxHealth, DangerTier);

    /// <summary>The regional danger tier this mob spawned at (<see cref="RegionDanger"/>; 0 for any mob the ladder never
    /// touched).</summary>
    public int DangerTier { get; private set; }

    /// <summary>Whether it spawned a champion (<see cref="RegionDanger.RollChampion"/>): bigger (<see cref="BodyScale"/>),
    /// tougher and harder-hitting.</summary>
    public bool IsChampion { get; private set; }

    /// <summary>A champion's extra trait, or <see cref="ChampionTrait.None"/>.</summary>
    public ChampionTrait Trait { get; private set; }

    /// <summary>How much larger than its model the body is drawn and collides: its kind's <see cref="EntityType.Scale"/>,
    /// grown by <see cref="MobConfig.ChampionScale"/> for a champion.</summary>
    public float BodyScale => Type.Scale * (IsChampion ? MobConfig.ChampionScale : 1f);

    /// <summary>The name a label shows: its kind's, with "Champion" in front for a champion.</summary>
    public string LabelName => IsChampion ? "Champion " + Type.DisplayName : Type.DisplayName;

    /// <summary>Takes the danger of where it spawned (<see cref="RegionDanger.TierAt"/>) and rolls whether it is a
    /// champion at that tier's chance (<see cref="RegionDanger.ChampionChance"/>), then fills its health to the scaled
    /// pool. A surface mob's natural spawn only; a mob restored or mirrored takes it through <see cref="SetDanger"/>.</summary>
    internal void ApplyRegionDanger(Random random)
    {
        var tier = RegionDanger.TierFor(Position, Type.HomeTier);
        Become(tier, random, RegionDanger.ChampionChance(tier));
    }

    /// <summary>A natural spawn of a cave, hell, sky or tower mob (which keep their own layer scaling): rolls whether it
    /// is a champion at <see cref="MobConfig.ChampionRealmChance"/> and fills its health.</summary>
    internal void RollChampion(Random random) => Become(0, random, MobConfig.ChampionRealmChance);

    /// <summary>Whether a natural spawn of it may be a champion: any hostile kind by default.</summary>
    protected virtual bool MayBeChampion => RegionDanger.MayBeChampion(Type.Attitude);

    private void Become(int tier, Random random, float chance)
    {
        // Only a hostile kind may spawn a champion: a neutral animal or a critter never does
        var (champion, trait) = RegionDanger.RollChampion(MayBeChampion ? chance : 0f,
            random.NextSingle(), random.NextSingle(), random.NextSingle());
        var scaleBefore = BodyScale;
        SetDanger(tier, champion, trait);
        Health = MaxHealth;
        OnBodyScaleChanged(scaleBefore);
    }

    /// <summary>The quest log of the player whose blow killed it (set by the strike that killed it), or null for a death
    /// no player dealt: a champion's bonus loot follows its killer's progress (<see cref="MobLoot.ChampionExtra"/>).</summary>
    internal QuestLog? KillerQuests { get; set; }

    /// <summary>Scenario seam: turns this mob into a champion with <paramref name="trait"/> at once, refilled to its
    /// champion pool and grown on its feet, as a natural champion spawns.</summary>
    internal void MakeChampion(ChampionTrait trait)
    {
        var scaleBefore = BodyScale;
        SetDanger(DangerTier, champion: true, trait);
        Health = MaxHealth;
        OnBodyScaleChanged(scaleBefore);
    }

    /// <summary>The body grew from <paramref name="previousScale"/> to <see cref="BodyScale"/> (a fresh champion): a
    /// subclass keeps its feet where they were. Nothing by default.</summary>
    protected virtual void OnBodyScaleChanged(float previousScale) { }

    /// <summary>The tier the danger byte carries on the wire (<see cref="RegionDanger.Pack"/>): the danger tier; a kind
    /// with a tier of its own fixed where it spawned and a danger tier that stays 0 (a sky mob) carries its own.</summary>
    internal virtual int CarriedTier => DangerTier;

    /// <summary>A client's mirror of the danger byte: the <see cref="CarriedTier"/>, the champion state and the trait.</summary>
    internal virtual void MirrorDanger(int tier, bool champion, ChampionTrait trait) => SetDanger(tier, champion, trait);

    /// <summary>Sets the tier and the champion state (a restore, a client's mirror) without touching the health; an
    /// ordinary mob never keeps a trait.</summary>
    internal void SetDanger(int tier, bool champion, ChampionTrait trait)
    {
        DangerTier = Math.Clamp(tier, 0, RegionDanger.MaxTier);
        IsChampion = champion;
        Trait = champion ? trait : ChampionTrait.None;
    }

    /// <summary>A blow of <paramref name="baseDamage"/> this mob deals, scaled by its kind's <see cref="EntityType.DamageFactor"/>,
    /// to its danger tier and, for a champion, by <see cref="MobConfig.ChampionDamageFactor"/>.</summary>
    public int DangerDamage(int baseDamage) =>
        RegionDanger.ChampionScaled(RegionDanger.Scale(KindDamage(baseDamage), DangerTier), IsChampion,
            MobConfig.ChampionDamageFactor);

    // A blow scaled by the kind's own damage factor (EntityType.DamageFactor), rounded, never below 1 for a real blow
    private int KindDamage(int baseDamage) =>
        Type.DamageFactor == 1f || baseDamage <= 0 ? baseDamage : Math.Max(1, (int)MathF.Round(baseDamage * Type.DamageFactor));

    public bool IsDead => Health <= 0;

    /// <summary>Yaw in radians the body faces; the model faces -Z at 0.</summary>
    public float Facing { get; protected set; }

    /// <summary>Hit flash amount, 1 right after <see cref="TakeDamage"/> fading back to 0 along an
    /// ease-out (quick drop, soft tail). The entity pass tints the skin red by this (non-emissive).</summary>
    public float HitFlash => _hitFlash * _hitFlash;

    /// <summary>A springy 0-centered recoil the last hit started (positive = pushed in); the renderer
    /// squashes or leans the body by it.</summary>
    public float HitKick => _kick.Value;

    /// <summary>Whether the mob has been killed and is playing its death; it is no longer a target,
    /// a threat or part of the live count, but is still drawn until <see cref="IsRemovable"/>.</summary>
    public bool IsDying { get; private set; }

    /// <summary>Whether a player can stand on top of this mob's body right now (<see cref="Player.MobPlatforms"/>): its
    /// kind is a platform (<see cref="EntityType.IsPlatform"/>) and it is alive.</summary>
    public bool IsPlatform => Type.IsPlatform && !IsDying && !IsDead;

    /// <summary>
    /// A body just came down onto this platform mob's top, closing on it at <paramref name="impactSpeed"/> blocks
    /// per second (<see cref="Player.PlayerPhysics"/> calls it the frame the body is caught). Only for show (a sky
    /// jellyfish's bell wobbles), so it runs wherever the landing is seen, a client's mirror included. Nothing by
    /// default.
    /// </summary>
    public virtual void LandedOn(float impactSpeed)
    {
    }

    /// <summary>Seconds the death plays before the owner removes the mob.</summary>
    public virtual float DeathSeconds => DefaultDeathSeconds;

    /// <summary>0 when the death starts, 1 when it is over (0 for a mob that is not dying).</summary>
    public float DeathProgress => IsDying ? MathUtils.Clamp01(_deathTime / DeathSeconds) : 0f;

    /// <summary>Seconds since the death started, 0 for a mob that is not dying.</summary>
    public float DeathAge => IsDying ? _deathTime : 0f;

    /// <summary>True once the death has played out and the owner may drop the mob.</summary>
    public bool IsRemovable => IsDying && _deathTime >= DeathSeconds;

    /// <summary>0 at spawn, 1 once the pop-in is over.</summary>
    public float SpawnProgress => MathUtils.Clamp01(_spawnTime / SpawnInSeconds);

    /// <summary>Seconds this mob has lived (its own simulated time since it spawned or was restored).</summary>
    public float AgeSeconds => _spawnTime;

    /// <summary>Skips the spawn pop: the mob counts as already settled (a debugger restart of a mob that is not
    /// being shown spawning).</summary>
    public void FinishSpawn() => _spawnTime = SpawnInSeconds;

    /// <summary>Starts the death animation (idempotent). The owner rolls the loot at this moment for a
    /// kill; a despawn by distance starts it too, with no loot, so the mob fades out instead of vanishing.</summary>
    public void BeginDying()
    {
        if (IsDying) return;
        IsDying = true;
        _deathTime = 0f;
    }

    /// <summary>Advances the life-cycle clocks and the hit spring; every subclass calls it once a frame.</summary>
    protected void TickLife(float deltaTime)
    {
        _spawnTime += deltaTime;
        if (IsDying) _deathTime += deltaTime;
        _kick.Step(0f, deltaTime);
    }

    /// <summary>Advances a mob whose AI a client never runs (death, spawn, hit recoil and flash).</summary>
    public virtual void AnimateMirror(float deltaTime)
    {
        TickLife(deltaTime);
        SmoothMirror(deltaTime);
        _hitFlash = MathF.Max(0f, _hitFlash - deltaTime / 0.25f);
    }

    /// <summary>Eases <see cref="Facing"/> toward a yaw (radians) instead of snapping to it.</summary>
    protected void TurnToward(float targetYaw, float rate, float deltaTime) =>
        Facing = MathUtils.DampAngle(Facing * (180f / MathF.PI), targetYaw * (180f / MathF.PI), rate, deltaTime)
                 * (MathF.PI / 180f);

    /// <summary>Gives the body a hit recoil; <paramref name="strength"/> is roughly blocks of squash per second.</summary>
    protected void KickBody(float strength) => _kick.Impulse(strength);

    private float _landingSpeed;
    private float _landingGravity;

    /// <summary>The drop in blocks this mob lands from unhurt (<see cref="MobFallDamage"/>); a slime
    /// adds its own hop's apex, so its hops never hurt it.</summary>
    public virtual float SafeFallBlocks => MobConfig.MobSafeFallBlocks;

    /// <summary>
    /// Records that the body just landed at <paramref name="impactSpeed"/> blocks per second under
    /// <paramref name="gravity"/>, for the owner's landing dust to take (<see cref="TryTakeLanding"/>).
    /// Two landings before a take keep the harder one; nothing but the cosmetic dust reads it. The
    /// landing also bills its fall (<see cref="MobFallDamage"/> over <see cref="SafeFallBlocks"/>)
    /// unless the feet were <paramref name="inWater"/>; only a mob's own physics lands, which runs in
    /// the authoritative simulation alone, so a client's mirror never takes fall damage. A flyer
    /// (<see cref="Flies"/>) never falls, so it never bills one either. A dry walker's landing is also kept for a
    /// bellows it may have landed on and for its sound (<see cref="TryTakeDryLanding"/>).
    /// </summary>
    protected void NoteLanding(float impactSpeed, float gravity, bool inWater = false)
    {
        if (!inWater && !Flies)
        {
            var fall = LandingDust.FallFromImpactSpeed(impactSpeed, gravity);
            var damage = MobFallDamage.Damage(fall, SafeFallBlocks, MaxHealth);
            if (damage > 0) TakeDamage(damage);
            _bellowsFall = MathF.Max(_bellowsFall, fall);
        }

        if (impactSpeed <= _landingSpeed) return;
        _landingSpeed = impactSpeed;
        _landingGravity = gravity;
    }

    /// <summary>
    /// True once per landing noted since the last take: the speed the body hit the ground at and
    /// the height it fell to reach it. A world that spawns no dust (a headless server) never takes,
    /// which leaves one float standing.
    /// </summary>
    public bool TryTakeLanding(out float impactSpeed, out float fallBlocks)
    {
        impactSpeed = _landingSpeed;
        fallBlocks = LandingDust.FallFromImpactSpeed(_landingSpeed, _landingGravity);
        _landingSpeed = 0f;
        return impactSpeed > 0f;
    }

    // The fall of the hardest dry landing since the last take; kept apart from the dust's, which a headless
    // server never takes
    private float _bellowsFall;

    /// <summary>Whether a landing after a fall is heard as the block it came down on (<see cref="Audio.LandingSfx"/>);
    /// a kind with a landing sound of its own (a slime's splat) is not.</summary>
    public virtual bool LandsAudibly => true;

    /// <summary>
    /// True once per dry, non-flying landing noted since the last take, with the height the body fell: what the
    /// authoritative world reads to work a bellows the mob landed on (<see cref="Simulation.WorkStations.WorldStations.PressBellows"/>) and to sound
    /// the landing.
    /// </summary>
    public bool TryTakeDryLanding(out float fallBlocks)
    {
        fallBlocks = _bellowsFall;
        _bellowsFall = 0f;
        return fallBlocks > 0f;
    }

    private float _strideWalked;
    private bool _footfall;

    /// <summary>
    /// Records that the body just walked <paramref name="walked"/> blocks on the ground; a whole stride
    /// (<see cref="FootstepSfx.Stride"/>) notes a footfall for the owner's step sound to take
    /// (<see cref="TryTakeFootfall"/>). Cosmetic only.
    /// </summary>
    protected void NoteWalked(float walked)
    {
        if (!FootstepSfx.Stride(ref _strideWalked, walked)) return;
        _footfall = true;
        FootfallCount++;
    }

    /// <summary>How many footfalls the body has made; its parity says which foot lands next.</summary>
    public int FootfallCount { get; private set; }

    /// <summary>True once per footfall noted since the last take. A world that sounds no steps never
    /// takes, which leaves one flag standing.</summary>
    public bool TryTakeFootfall()
    {
        var taken = _footfall;
        _footfall = false;
        return taken;
    }

    /// <summary>The sound of its own footfall over that of the ground it treads (a heavy body's thud), null for none.</summary>
    public virtual string? FootfallSfx => null;

    private readonly MobInterest _interest = new();
    private Vector3 _wanderGoal;
    private float _wanderTimer;
    private bool _hasWanderGoal;

    /// <summary>Where a walker's wander goals are picked round instead of its own position (a camp goblin's fire,
    /// <c>GoblinCamps</c>), so it mills about there; null wanders from wherever it stands. Not saved.</summary>
    public Vector3? WanderAnchor { get; set; }

    /// <summary>How far, horizontally, this kind notices a target standing in the open
    /// (<see cref="MobTargets.NoticeRadius"/>): the shared <see cref="MobConfig.MobNoticeRadiusBlocks"/> unless a
    /// kind is shorter-sighted.</summary>
    protected virtual float NoticeRadiusBlocks => MobConfig.MobNoticeRadiusBlocks;

    /// <summary>Where the mob looks from for its line of sight: a little above the body center.</summary>
    public Vector3 SightOrigin => Position + new Vector3(0f, BodyHalfHeight * 0.6f, 0f);

    /// <summary>This mob's interest in what it noticed (lost after a while out of sight, idle time).</summary>
    public MobInterest Interest => _interest;

    /// <summary>
    /// The shared chase rule each manager asks once a frame before the mob's update: the nearest target it
    /// notices and sees, chased until it has been out of sight for
    /// <see cref="MobConfig.MobLoseInterestSeconds"/> (<see cref="MobInterest"/>). The index into
    /// <paramref name="targets"/>, or -1 when it chases nobody.
    /// </summary>
    public int PickTarget(IReadOnlyList<IMobTarget> targets, float deltaTime, ChunkManager chunks)
    {
        // A blinded mob chases nobody until it sees again
        if (_blindSeconds > 0f)
        {
            _blindSeconds -= deltaTime;
            return -1;
        }
        var index = _interest.Update(targets, Position, NoticeRadiusBlocks, SightOrigin, deltaTime, chunks);
        if (index >= 0) ForgetWanderGoal();
        return index;
    }

    private float _blindSeconds;

    /// <summary>Whether a spell blinded it (<see cref="Blind"/>): <see cref="PickTarget"/> chases nobody meanwhile.</summary>
    public bool IsBlinded => _blindSeconds > 0f;

    /// <summary>Blinds it for <paramref name="seconds"/> (a longer blinding already running is kept): it loses its
    /// target until then. Authoritative only, like every chase.</summary>
    internal void Blind(float seconds) => _blindSeconds = MathF.Max(_blindSeconds, seconds);

    /// <summary>Sets its velocity on all three axes, which a spell's hold does each tick (a slam's lift and throw, a
    /// singularity's pull); unlike <see cref="Shove"/> it moves a ground mob up and down too. Authoritative only.</summary>
    internal void Impel(Vector3 velocity) => SetVelocity(velocity);

    /// <summary>Drops the current wander goal, so the next <see cref="WanderGoal"/> picks a fresh one.</summary>
    protected void ForgetWanderGoal() => _hasWanderGoal = false;

    /// <summary>
    /// Where a mob that chases nobody strolls to: a goal <see cref="MobInterest.WanderPoint"/> picks
    /// around it, picked anew every <see cref="MobConfig.MobWanderRepickSeconds"/> or once
    /// reached. Null when there is nobody in play at all (<paramref name="targetCount"/> 0), so an empty
    /// server's mobs stand still. A flyer's goal is 3D (<see cref="MobInterest.FlyingWanderPoint"/>, an air
    /// cell of <paramref name="chunks"/> when given) and is reached in 3D.
    /// </summary>
    public Vector3? WanderGoal(int targetCount, float deltaTime, ChunkManager? chunks = null)
    {
        if (targetCount <= 0 || IsDying) return null;
        _wanderTimer -= deltaTime;
        var to = _wanderGoal - Position;
        if (!Flies) to.Y = 0f;
        var arrive = MobConfig.MobWanderArriveBlocks;
        if (!_hasWanderGoal || _wanderTimer <= 0f || to.LengthSquared() < arrive * arrive)
        {
            _wanderGoal = Flies
                ? FlyingWanderGoal(chunks)
                : MobInterest.WanderPoint(WanderAnchor ?? Position, Random.Shared.NextSingle(), Random.Shared.NextSingle());
            _wanderTimer = MobConfig.MobWanderRepickSeconds * (0.75f + 0.5f * Random.Shared.NextSingle());
            _hasWanderGoal = true;
        }
        return _wanderGoal;
    }

    /// <summary>Whether this flyer's medium is water (a fish, a shark, a jellyfish) rather than air: its wander
    /// goals lie in fluid cells and <see cref="RiggedMob.Fly"/> keeps it under the surface. False by default.</summary>
    public virtual bool Swims => false;

    // A 3D wander point in an open cell (air, or fluid for a swimmer), rerolled a few times; hovering in place
    // when every roll hits a block
    private Vector3 FlyingWanderGoal(ChunkManager? chunks)
    {
        for (var i = 0; i < MobConfig.MobFlightWanderTries; i++)
        {
            var point = MobInterest.FlyingWanderPoint(Position, Random.Shared.NextSingle(),
                Random.Shared.NextSingle(), Random.Shared.NextSingle());
            var cell = point.BlockCell();
            if (chunks == null) return point;
            var id = chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z);
            if (Swims ? BlockType.IsFluid(id) : id == 0) return point;
        }
        return Position;
    }

    /// <summary>Whether this mob, idle long enough and far from every one of <paramref name="targets"/>,
    /// despawns (<see cref="MobInterest.ShouldIdleDespawn"/>); never with nobody in play.</summary>
    public bool ShouldIdleDespawn(IReadOnlyList<IMobTarget> targets) =>
        targets.Count > 0
        && MobInterest.ShouldIdleDespawn(_interest.IdleSeconds, MobTargets.MinDistanceSquared(targets, Position));

    /// <summary>
    /// Whether moving along the horizontal <paramref name="direction"/> to <paramref name="distance"/> blocks from the
    /// body center would step off a drop of more than <see cref="MobConfig.MobLedgeMaxDropBlocks"/>, with
    /// <paramref name="targetEye"/> (the chased target's eye, or null) not standing below it, or into anything that hurts
    /// this mob (<see cref="HarmProbe.IsClosed"/>). Never for a flyer, which has no ledge to fall off
    /// (<see cref="HarmProbe.AvoidInFlight"/>).
    /// </summary>
    public bool IsLedgeAhead(Vector3 direction, float distance, ChunkManager chunks, Vector3? targetEye) =>
        !Flies && HarmProbe.IsClosed(Footprint, direction, distance, chunks, targetEye);

    /// <summary>The body as the ground it may walk on is judged for it.</summary>
    internal HazardBody Footprint =>
        new(Position - new Vector3(0f, BodyHalfHeight, 0f), BodyHalfExtent, BodyHalfHeight * 2f, Harm);

    private readonly MobHazards _hazards;

    /// <summary>The status effects on this mob (<see cref="StatusEffects"/>): ticked by
    /// <see cref="UpdateHazards"/> in the authoritative simulation, mirrored from the server on a client.</summary>
    public StatusEffectSet Effects { get; } = new();

    /// <summary>The movement speed factor of the active status effects (1 when none slows).</summary>
    public float MoveFactor => Effects.MoveFactor * (Trait == ChampionTrait.Swift ? MobConfig.ChampionSwiftFactor : 1f);

    /// <summary>The attack pace factor of the active status effects (1 when none slows).</summary>
    public float AttackFactor => Effects.AttackFactor;

    /// <summary>
    /// The shared world hazards, called by the owning manager once a frame right after the mob's own
    /// update, in the authoritative simulation only. The status effects tick first (their damage over
    /// time lands through <see cref="TakeDamage"/>; a dying mob's effects are cleared), then lava, water, a
    /// head stuck in a block and thorns (<see cref="MobHazards"/>), each only where <see cref="Harm"/> says it hurts this
    /// mob. A death any of them causes rolls the loot as usual, since the manager checks <see cref="IsDead"/> after this.
    /// </summary>
    public void UpdateHazards(float deltaTime, ChunkManager chunks)
    {
        if (deltaTime <= 0f || chunks == null) return;
        UpdateEffects(deltaTime);
        _hazards.Update(deltaTime, chunks, BreathPoint, Suffocates);
    }

    /// <summary>The point that must be clear of blocks for the mob to breathe: its head, or the middle of a body that
    /// clings to walls and ceilings.</summary>
    protected virtual Vector3 BreathPoint => SightOrigin;

    /// <summary>Whether a block over its head smothers it; not a body that moves through the ground.</summary>
    protected virtual bool Suffocates => !IsAmbient;

    /// <summary>Whether no status effect ever stays on it. False by default.</summary>
    protected virtual bool ShedsEffects => false;

    private void UpdateEffects(float deltaTime)
    {
        if (IsDying || ShedsEffects)
        {
            Effects.Clear();
            return;
        }

        var damage = Effects.Tick(deltaTime, MaxHealth, Type.WeakTo);
        if (damage > 0) TakeDamage(damage);
    }

    /// <summary>The mob's water-splash memory, stepped by the world from its feet each frame
    /// (<see cref="WaterSplash.Track"/>); cosmetic, so a server never steps it.</summary>
    public WaterSplashTracker Splash { get; } = new();

    /// <summary>The mob's memory of the mire it is in (<see cref="Mires.MireEffects"/>); cosmetic, like
    /// <see cref="Splash"/>.</summary>
    internal Mires.MireTracker MireTrack { get; } = new();

    /// <summary>
    /// Advances what only the eye sees of this mob (a spider's legs finding their footholds), once a frame from
    /// the world's effects pass; never on a server. <paramref name="chunks"/> is null where there is no world (a
    /// model viewer). Nothing by default.
    /// </summary>
    public virtual void AnimateCosmetics(float deltaTime, ChunkManager? chunks)
    {
    }

    /// <summary>Horizontal half extent of the collision body, used by touch and hit tests.</summary>
    public abstract float BodyHalfExtent { get; }

    /// <summary>Vertical half extent of the collision body about <see cref="Position"/>.</summary>
    public abstract float BodyHalfHeight { get; }

    /// <summary>Height of the top of the drawn body above <see cref="Position"/>, where the
    /// healthbar is placed.</summary>
    public abstract float HeadAboveCenter { get; }

    /// <summary>Counts the hits <see cref="TakeDamage"/> accepted, so a caller can tell whether its
    /// hit landed by comparing it before and after (the world shows each landed hit as a floating
    /// damage number of <see cref="LastHitDamage"/>).</summary>
    public int HitsTaken { get; private set; }

    /// <summary>The amount of the last hit <see cref="TakeDamage"/> accepted.</summary>
    public int LastHitDamage { get; private set; }

    /// <summary>
    /// Whether a cube of half extent <paramref name="halfExtent"/> centered at <paramref name="center"/> touches
    /// this mob's body (with a small slack): the body box by default; a multi-part body (the sandworm) tests
    /// every exposed part. Shared by thrown items and spell bolts (<see cref="ThrownProjectile.FindMobHit"/>).
    /// </summary>
    public virtual bool OverlapsBox(Vector3 center, float halfExtent)
    {
        var d = center - Position;
        var reachXz = halfExtent + BodyHalfExtent + 0.05f;
        var reachY = halfExtent + BodyHalfHeight + 0.05f;
        return MathF.Abs(d.X) <= reachXz && MathF.Abs(d.Z) <= reachXz && MathF.Abs(d.Y) <= reachY;
    }

    /// <summary>
    /// Whether the ray from <paramref name="origin"/> along the unit <paramref name="direction"/> enters this mob's body,
    /// grown by <paramref name="margin"/> on every side, within <paramref name="range"/>, at the distance
    /// <paramref name="t"/>: the body box by default; a multi-part body tests every exposed part. What the crosshair
    /// rests on, for the look-at label and a left click alike.
    /// </summary>
    public virtual bool RayMeetsBody(Vector3 origin, Vector3 direction, float range, float margin, out float t) =>
        RayMeetsBox(Position, new Vector3(BodyHalfExtent, BodyHalfHeight, BodyHalfExtent) + new Vector3(margin),
            origin, direction, range, out t);

    /// <summary>The ray test of one part of a body, a box of half extents <paramref name="half"/> about
    /// <paramref name="center"/>.</summary>
    protected static bool RayMeetsBox(Vector3 center, Vector3 half, Vector3 origin, Vector3 direction, float range, out float t) =>
        BlockRaycaster.RayIntersectsBox(origin, direction, center - half, center + half, range, out t, out _);

    /// <summary>Whether it holds on to what it sits on (a bird on a wire), so a body beside it does not push it off
    /// (<see cref="MobSeparation"/>). False by default.</summary>
    public virtual bool HoldsOn => false;

    /// <summary>A live bare wire at <paramref name="wire"/> just shocked it (<c>WireShock</c>, which also gives it the effect
    /// that hurts). Nothing by default. Authoritative side.</summary>
    public virtual void OnShocked(Vector3 wire)
    {
    }

    /// <summary>
    /// Slides the body horizontally by <paramref name="delta"/> through the shared block sweep, so a
    /// nudge can never push it into a solid cell: how <see cref="MobSeparation"/> resolves two
    /// bodies standing in the same space.
    /// </summary>
    internal virtual void Nudge(Vector3 delta, ChunkManager chunks)
    {
        var half = new Vector3(BodyHalfExtent, BodyHalfHeight, BodyHalfExtent);
        if (delta.X != 0f) Position = BoxSweep.MoveOnAxis(Position, delta.X, 0, half, chunks, out _, sinks: SinksInMire);
        if (delta.Z != 0f) Position = BoxSweep.MoveOnAxis(Position, delta.Z, 2, half, chunks, out _, sinks: SinksInMire);
    }

    /// <summary>
    /// The point melee swings aim at and test their line of sight to, seen from <paramref name="from"/>: the body
    /// center by default; a multi-part body gives its nearest exposed part, or null while none can be hit (a worm
    /// fully under the sand), which keeps the mob out of every swing.
    /// </summary>
    public virtual Vector3? AimPointFrom(Vector3 from) => IsAmbient ? null : Position;

    /// <summary>The most points <see cref="AimPoints"/> gives.</summary>
    public const int MaxAimPoints = 96;

    /// <summary>
    /// Every point a swing from <paramref name="from"/> along the crosshair's unit <paramref name="direction"/> may land
    /// on, the one the player most likely means first, written to <paramref name="into"/> (<see cref="MaxAimPoints"/>
    /// long); returns how many. <see cref="AimPointFrom"/> alone by default; a long body gives each part of it, so a swing
    /// that cannot reach one part still lands on another.
    /// </summary>
    public virtual int AimPoints(Vector3 from, Vector3 direction, Span<Vector3> into)
    {
        if (AimPointFrom(from) is not { } point) return 0;
        into[0] = point;
        return 1;
    }

    /// <summary>The height the part of the body at <paramref name="point"/> stands on, whose floor a swing forgives
    /// (<see cref="SwingAim"/>): the feet by default.</summary>
    public virtual float FootingAt(Vector3 point) => Position.Y - BodyHalfHeight;

    /// <summary>The center of the part of the body a blow at <paramref name="point"/> lands on, which its sparks fly off:
    /// the body center by default.</summary>
    public virtual Vector3 PartAt(Vector3 point) => Position;

    /// <summary>The center of the part the last blow landed on, where it sounds and its damage floats: the body center by
    /// default.</summary>
    public virtual Vector3 StruckPart => Position;

    /// <summary>Whether this is an ambient critter (<see cref="EntityType.Ambient"/>): it takes no damage, no
    /// swing, throw or spell finds it, and it shows no healthbar. Derived from the kind's data, so a client
    /// mirror agrees with the server without anything on the wire.</summary>
    public virtual bool IsAmbient => Type.Ambient;

    /// <summary>Whether the crosshair names it although no blow can find it (an unkillable pet). False by default.</summary>
    public virtual bool IsLabeledUnharmed => false;

    /// <summary>Whether this is a thing rather than a creature (<see cref="EntityType.Fixture"/>, the training dummy):
    /// hitting it earns nothing (no quest credit, no life steal, no combat for the striker), <c>/killmobs</c> passes it
    /// by, it shows no health, and it floats the numbers of its hits itself.</summary>
    public bool IsFixture => Type.Fixture;

    /// <summary>The damage a blow of <paramref name="amount"/> from <paramref name="from"/> deals: unchanged by
    /// default; a multi-part body scales it by the part the blow lands on.</summary>
    public virtual int ScaleDamage(int amount, Vector3 from) =>
        Trait == ChampionTrait.Armored ? Math.Max(1, (int)MathF.Round(amount * MobConfig.ChampionArmoredShare)) : amount;

    /// <summary>The damage a blow of <paramref name="amount"/> from <paramref name="from"/> that lands at
    /// <paramref name="at"/> deals: <see cref="ScaleDamage"/> by default; a body whose parts take a blow differently judges
    /// it by the part struck.</summary>
    public virtual int ScaleBlow(int amount, Vector3 from, Vector3 at) => ScaleDamage(amount, from);

    /// <summary>Whether a spell or a missile that carries the status effect <paramref name="effect"/> does this mob no damage
    /// at all, and only glances off it: fire on a mob that stands fire (<see cref="IsFireProof"/>), or an effect its kind is
    /// immune to and proof against (<see cref="EntityType.EffectProof"/>; poison on a stone statue).</summary>
    public bool ShrugsOff(string? effect) =>
        effect != null && ((IsFireProof && effect == RegionDanger.BurningEffect)
                           || (Type.EffectProof && Type.Immune.Contains(effect)));

    /// <summary>Whether the mob passes for something else right now (a statue nobody woke, a bush): no name label, no map
    /// pin and no healthbar gives it away, though a blow still finds it. False by default.</summary>
    public virtual bool IsConcealed => false;

    /// <summary>A tint the whole body is drawn mixed toward, on top of any status effect's: a linear color and its mix
    /// weight in w; zero (none) by default. A boss shows its state with it (a wind-up's glow, a spent crust).</summary>
    public virtual Vector4 BodyTint => Vector4.Zero;

    /// <summary>Whether the glowing parts of its skin (its kind's emissive mask) glow now: always, but for one whose eyes are
    /// still dark (<see cref="PyramidMobs.Pharaoh"/> on its throne).</summary>
    public virtual bool SkinGlows => true;

    /// <summary>Whether the floating healthbar is drawn over this mob: always, except a boss hidden under the
    /// ground (the sandworm), whose bar would hang in the sand.</summary>
    public virtual bool ShowsHealthbar => true;

    /// <summary>Whether this mob is a boss: while one lives (and is not dying) the HUD shows its boss bar.</summary>
    public virtual bool IsBoss => false;

    /// <summary>How far from the viewer this boss's bar still shows, in blocks: unlimited by default (the sandworm);
    /// a boss bound to an arena (the Skeleton King) shows its bar only nearby.</summary>
    public virtual float BossBarRange => float.PositiveInfinity;

    /// <summary>What a boss's bar is split into when it has several pools, each with its share left (0..1): one short bar
    /// each. Null, the usual, is one whole bar.</summary>
    public virtual IReadOnlyList<float>? BossBarParts => null;

    /// <summary>Whether this mob is undead (the tower's skeletons): gear with undead damage hits it harder.</summary>
    public virtual bool IsUndead => false;

    /// <summary>Whether a blow draws the kind's blood (its entity file's <c>blood</c>) right now; false while a cover
    /// takes them.</summary>
    public virtual bool Bleeds => true;

    /// <summary>Sound group (see <c>SfxLibrary</c>) played when a hit lands on this mob without killing it; null for
    /// silence: its kind's <c>hitSfx</c>.</summary>
    public virtual string? HitSoundGroup => Type.HitSfx;

    /// <summary>Sound group played when a hit kills this mob; null for silence: its kind's
    /// <c>deathSfx</c>.</summary>
    public string? DeathSoundGroup => Type.DeathSfx;

    /// <summary>Puts the body down with its feet at <paramref name="feet"/>, at rest: out of the way of blocks about to
    /// stand where it does.</summary>
    internal void StandAt(Vector3 feet)
    {
        Position = feet + new Vector3(0f, BodyHalfHeight + 0.01f, 0f);
        SetVelocity(Vector3.Zero);
    }

    /// <summary>Applies a hit; the owner drops the loot and removes the mob once dead.</summary>
    public virtual void TakeDamage(int amount)
    {
        if (amount <= 0 || IsDying || IsAmbient) return;
        Health = Math.Max(0, Health - amount);
        _hitFlash = 1f;
        KickBody(4f);
        HitsTaken++;
        LastHitDamage = amount;
    }

    /// <summary>Kills the mob outright (<c>/killmobs</c>, a weapon that slays), past anything that turns a blow
    /// aside (a submerged magma elemental) and without the split a hit can cause; the owner drops the loot as for any kill.</summary>
    public virtual void Slay()
    {
        if (IsDying || IsDead) return;
        LastHitDamage = Health;
        Health = 0;
        _hitFlash = 1f;
        HitsTaken++;
    }

    /// <summary>Whether a player keeps the mob (a tamed animal): it never despawns, and the natural caps leave it out
    /// (<see cref="IMobPopulation.LivingKept"/>). False by default.</summary>
    public virtual bool IsKept => false;

    /// <summary>Whether the mob is in the middle of an attack (a swing, a throw, a bite): a blow that lands now
    /// still hurts it but does not knock it back, so a hit never cancels the attack. False by default.</summary>
    public virtual bool IsMidAttack => false;

    /// <summary>This mob's guard (a shield, crossed arms), or null for a kind that never blocks
    /// (CB-7): <see cref="Interaction.MobStrikes.StrikeMob"/> asks it before a player's blow lands.</summary>
    public virtual MobGuard? Guard => null;

    /// <summary>The unit direction the body faces on the ground plane (<see cref="Facing"/>; the model faces -Z at 0).</summary>
    public Vector3 FacingDirection => new(-MathF.Sin(Facing), 0f, -MathF.Cos(Facing));

    /// <summary>A client's mirror takes the guard state its server sent (<see cref="MobGuard.NetFlags"/>): a kind that
    /// guards shows it (its guard clip up, its break). Nothing by default.</summary>
    public virtual void MirrorGuard(byte flags) { }

    /// <summary>Sets the shove a contact or hit imparts along <paramref name="direction"/>: a ground mob
    /// takes only its horizontal part and keeps its vertical motion, a flyer (<see cref="Flies"/>) is
    /// knocked along all three axes. Setting (not adding) keeps a sustained touch from accelerating the mob.</summary>
    public abstract void Shove(Vector3 direction, float speed);

    /// <summary>Current body velocity in blocks per second (what an entity save records).</summary>
    public abstract Vector3 Velocity { get; }

    /// <summary>Replaces the body velocity; the save-restore path of <see cref="RestoreState"/>.</summary>
    protected abstract void SetVelocity(Vector3 velocity);

    /// <summary>
    /// Puts back the health, facing and velocity a save recorded, on a mob freshly spawned at
    /// its saved position. The health is clamped into 1..<see cref="MaxHealth"/>, so
    /// a restored mob is never dead on arrival and never above its pool (a retuned
    /// <c>hp</c> wins). AI timers and the animation stay the constructor's: they restart.
    /// </summary>
    internal void RestoreState(int health, float facing, Vector3 velocity)
    {
        Health = Math.Clamp(health, 1, Math.Max(1, MaxHealth));
        Facing = facing;
        SetVelocity(velocity);
    }

    /// <summary>
    /// Adopts a server broadcast on a client: the authoritative position, facing, health and
    /// velocity, without the spawn clamps <see cref="RestoreState"/> applies (a client may see a
    /// mob at 0 health for the frame before the death broadcast removes it).
    /// </summary>
    internal void NetworkSetState(Vector3 position, float facing, int health, Vector3 velocity)
    {
        // The first snapshot places the mirror; later ones only move the point it glides toward
        // (SmoothMirror), so a 10 Hz broadcast never shows as a 10 Hz jump
        if (!_netSynced || !SmoothsMirror)
        {
            _netSynced = true;
            Position = position;
            Facing = facing;
        }
        _netPosition = position;
        _netFacing = facing;
        _netAge = 0f;
        Health = Math.Clamp(health, 0, Math.Max(1, MaxHealth));
        SetVelocity(velocity);
    }

    /// <summary>A snapshot of a mirror this client moves itself (the mount it rides): only the health is taken, and the
    /// glide's target stays where the mirror is, so it does not slide back once the ride ends.</summary>
    internal void NetworkSetHealth(int health)
    {
        _netSynced = true;
        _netPosition = Position;
        _netFacing = Facing;
        _netAge = 0f;
        Health = Math.Clamp(health, 0, Math.Max(1, MaxHealth));
    }

    /// <summary>Whether <see cref="AnimateMirror"/> glides a client mirror between snapshots (<see cref="SmoothMirror"/>);
    /// a kind that dead-reckons its mirror itself (the sandworm's head and chain) turns it off and takes each
    /// snapshot as it comes.</summary>
    protected virtual bool SmoothsMirror => true;

    private bool _netSynced;
    private Vector3 _netPosition;
    private float _netFacing;
    private float _netAge;

    /// <summary>
    /// A client mirror's motion between two snapshots: the server's last position carried on along its velocity
    /// (dead reckoning, horizontal only for a walker, whose vertical speed is gravity the ground cancels, and for
    /// at most <see cref="NetworkConfig.NetMirrorExtrapolateSeconds"/>), which the drawn position eases toward at
    /// <see cref="NetworkConfig.NetMirrorSmoothRate"/>. A jump past <see cref="NetworkConfig.NetMirrorSnapBlocks"/>
    /// (a teleport, a respawned id) snaps. The facing eases toward the server's the same way.
    /// </summary>
    private void SmoothMirror(float deltaTime)
    {
        if (!_netSynced || !SmoothsMirror) return;
        _netAge += deltaTime;
        var velocity = Velocity;
        if (!Flies) velocity.Y = 0f;
        var predicted = _netPosition + velocity * MathF.Min(_netAge, NetworkConfig.NetMirrorExtrapolateSeconds);
        if (Vector3.DistanceSquared(predicted, Position) > NetworkConfig.NetMirrorSnapBlocks * NetworkConfig.NetMirrorSnapBlocks)
            Position = predicted;
        else
            Position = Vector3.Lerp(predicted, Position, MathF.Exp(-NetworkConfig.NetMirrorSmoothRate * deltaTime));
        TurnToward(_netFacing, NetworkConfig.NetMirrorTurnRate, deltaTime);
    }
}
