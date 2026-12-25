using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>
/// The pharaoh: the undead miniboss on the throne of a desert pyramid's burial chamber. It sits (<c>throne_idle</c>), its
/// eyes dark, until its chamber's fight begins (<see cref="Simulation.Pyramids.PharaohFight"/>): its eyes light
/// (<see cref="Stir"/>) and it rises (<c>stand</c>) with its health scaled to the players in the chamber
/// (<see cref="Wake"/>), and while they still watch that it neither acts nor is hurt (<see cref="IsHeld"/>). In reach it
/// cuts three times (<see cref="PharaohMove.Combo"/>, its wind-up slowed as the tell); now and then it raises its crook (<see cref="PharaohMove.Summon"/>), which wakes the chamber's sarcophagi or,
/// with none left, raises a sandstorm; at range it throws a cursed bolt (<see cref="PharaohMove.Curse"/>, glowing as it
/// winds up). A heavy blow staggers it. At half health its mask cracks (<see cref="PharaohMove.Phase"/>; the
/// <c>MaskShard</c> group is hidden from then on) and it fights faster and harder. Every clip a mirror needs rides the
/// attack count; whether it still sits, whether it rages and its players count all follow from what a snapshot carries.
/// The manager bills its blows and spawns its bolt. Main thread only.
/// </summary>
public sealed class Pharaoh : CaveMob
{
    /// <summary>The entity file name (<c>assets/data/entities/pharaoh.json</c>).</summary>
    public const string EntityName = "pharaoh";

    public const string ComboClip = "combo";
    public const string SummonClip = "summon";
    public const string CurseClip = "curse";
    public const string StaggerClip = "stagger";
    public const string PhaseClip = "phase";
    public const string StandClip = "stand";
    public const string ThroneIdleClip = "throne_idle";

    public const string ImpactEvent = "impact";
    public const string SummonEvent = "summon";
    public const string ReleaseEvent = "release";
    public const string CrackEvent = "crack";

    /// <summary>The model group hidden once the mask has cracked.</summary>
    public const string MaskShardGroup = "MaskShard";

    // How far into the phase clip the mask cracks (its crack event)
    private readonly float _crackShare = 0.36f;
    private float _comboCooldown;
    private float _summonCooldown = PyramidMobConfig.PharaohFirstSummonSeconds;
    private float _curseCooldown;
    private float _staggerCooldown;
    private bool _staggerDue;
    private bool _phased;
    private int _cut;
    // Seconds since its eyes lit, on the side that draws them
    private float _lit;

    /// <param name="type">The kind, with its model and clips.</param>
    /// <param name="position">The body center, standing at the throne.</param>
    /// <param name="players">The players its health is scaled for; a fresh pharaoh sits on its throne.</param>
    public Pharaoh(EntityType type, Vector3 position, int players = 1)
        : base(type, position, 0, PyramidMobConfig.PharaohWalkClipSpeed, spawnIn: false)
    {
        Players = ClampPlayers(players);
        Health = MaxHealth;
        Animation.SetGait(ThroneIdleClip, ThroneIdleClip, PyramidMobConfig.PharaohWalkClipSpeed, 0f);
        if (Animation.Find(PhaseClip) is { Length: > 0f } phase && TimeOf(phase, CrackEvent) is { } crack)
            _crackShare = crack / phase.Length;
    }

    /// <summary>The players its health pool is scaled for (1 until it wakes).</summary>
    public int Players { get; private set; }

    /// <summary>Whether it still sits on its throne: it has not risen yet (no clip started).</summary>
    public bool IsSeated => AttackCount == 0;

    /// <summary>Whether its eyes are lit: once it stirs, and from then on.</summary>
    public bool EyesLit { get; private set; }

    /// <summary>Whether it is held as it is while its rise is watched: it does nothing and nothing hurts it. The
    /// authoritative side's.</summary>
    public bool IsHeld { get; internal set; }

    // They catch like a wick: two short flickers, then they burn
    /// <inheritdoc />
    public override bool SkinGlows => !IsSeated || (EyesLit && _lit is < 0.09f or > 0.2f and < 0.34f or > 0.46f);

    /// <summary>Whether it rages: risen, and at or under half health.</summary>
    public bool Enraged => !IsSeated && Health * 2 <= MaxHealth;

    /// <summary>Whether its mask shows cracked: enraged and past the phase clip's crack.</summary>
    public bool MaskCracked =>
        Enraged && !(Animation.IsPlaying(PhaseClip) && Animation.ActionProgress < _crackShare);

    /// <inheritdoc />
    protected override int BaseMaxHealth =>
        LayerDifficulty.ScaleBy(Type.MaxHealth, 1f + PyramidMobConfig.PharaohHealthPerExtraPlayer * (Players - 1));

    /// <inheritdoc />
    public override bool IsBoss => true;

    /// <inheritdoc />
    public override bool IsUndead => true;

    /// <inheritdoc />
    public override bool ShowsHealthbar => false;

    /// <summary>Its boss bar shows once it rises, to players within <see cref="PyramidMobConfig.PharaohBossBarRangeBlocks"/>;
    /// none while it sits on its throne.</summary>
    public override float BossBarRange => IsSeated ? 0f : PyramidMobConfig.PharaohBossBarRangeBlocks;

    /// <inheritdoc />
    public override float DeathSeconds => PyramidMobConfig.PharaohDeathSeconds;

    /// <inheritdoc />
    protected override float BaseBodyHeight => PyramidMobConfig.PharaohHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => PyramidMobConfig.PharaohHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => PyramidMobConfig.PharaohWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => PyramidMobConfig.PharaohJumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => Enraged ? PyramidMobConfig.PharaohRageSpeedFactor : 1f;

    /// <inheritdoc />
    protected override bool FacesTarget => !IsSeated && !IsHeld;

    // The players who watch its rise are nobody to chase, and it stays on its throne for them
    /// <inheritdoc />
    protected override bool Wanders => !IsSeated && !IsHeld;

    /// <inheritdoc />
    public override string AttackClip => ComboClip;

    /// <inheritdoc />
    protected override int AttackVariants => 6;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => (PharaohMove)variant switch
    {
        PharaohMove.Summon => SummonClip,
        PharaohMove.Curse => CurseClip,
        PharaohMove.Stagger => StaggerClip,
        PharaohMove.Phase => PhaseClip,
        PharaohMove.Stand => StandClip,
        _ => ComboClip,
    };

    // Before the rage the combo's wind-up plays slower than authored: the tell
    /// <inheritdoc />
    protected override float WindupFactorOf(int variant) =>
        (PharaohMove)variant == PharaohMove.Combo && !Enraged ? PyramidMobConfig.PharaohComboWindupFactor : 1f;

    /// <summary>The blows land harder in its rage.</summary>
    private int Rage(int damage) =>
        Enraged ? (int)MathF.Round(damage * PyramidMobConfig.PharaohRageDamageFactor) : damage;

    /// <summary>Its eyes light, still seated.</summary>
    public void Stir() => EyesLit = true;

    /// <summary>Rises from the throne for <paramref name="players"/> players: the pool is scaled to them, keeping
    /// whatever it lost while it sat. Does nothing once risen.</summary>
    public void Wake(int players)
    {
        if (!IsSeated || IsDying) return;
        Stir();
        var lost = MaxHealth - Health;
        Players = ClampPlayers(players);
        Health = Math.Max(1, MaxHealth - lost);
        StartAttack((int)PharaohMove.Stand);
    }

    /// <inheritdoc />
    protected override void OnAttackStarted(int variant)
    {
        if ((PharaohMove)variant == PharaohMove.Stand)
            Animation.SetGait(EntityAnimator.IdleClip, EntityAnimator.WalkClip, PyramidMobConfig.PharaohWalkClipSpeed);
        if ((PharaohMove)variant == PharaohMove.Combo) _cut = 0;
    }

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        if (IsHeld) return;
        base.TakeDamage(amount);
        if (IsSeated || IsDying || amount < PyramidMobConfig.PharaohStaggerHit || _staggerCooldown > 0f) return;
        if (Animation.IsPlaying(PhaseClip) || Animation.IsPlaying(StandClip)) return;
        _staggerDue = true;
        _staggerCooldown = PyramidMobConfig.PharaohStaggerCooldownSeconds;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        // The rage shortens every cooldown
        var dt = Enraged ? scaledDelta / PyramidMobConfig.PharaohRageCooldownFactor : scaledDelta;
        _comboCooldown = MathF.Max(0f, _comboCooldown - dt);
        _summonCooldown = MathF.Max(0f, _summonCooldown - dt);
        _curseCooldown = MathF.Max(0f, _curseCooldown - dt);
        _staggerCooldown = MathF.Max(0f, _staggerCooldown - scaledDelta);
    }

    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        if (IsSeated || IsHeld || IsDying) return;
        if (Enraged && !_phased)
        {
            _phased = true;
            _staggerDue = false;
            StartAttack((int)PharaohMove.Phase);
            return;
        }
        if (!_staggerDue) return;
        _staggerDue = false;
        StartAttack((int)PharaohMove.Stagger);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (IsSeated || IsHeld) return Vector3.Zero;
        if (MobTargets.InMeleeReach(Position, target.Eye, PyramidMobConfig.PharaohComboReach))
        {
            if (_comboCooldown > 0f) return Vector3.Zero;
            StartAttack((int)PharaohMove.Combo);
            _comboCooldown = PyramidMobConfig.PharaohComboCooldownSeconds;
            return Vector3.Zero;
        }
        if (_summonCooldown <= 0f)
        {
            StartAttack((int)PharaohMove.Summon);
            _summonCooldown = PyramidMobConfig.PharaohSummonCooldownSeconds;
            return Vector3.Zero;
        }
        if (dist >= PyramidMobConfig.PharaohCurseMinBlocks && _curseCooldown <= 0f && SeesTarget(EyePoint, target, chunks))
        {
            StartAttack((int)PharaohMove.Curse);
            _curseCooldown = PyramidMobConfig.PharaohCurseCooldownSeconds;
            return Vector3.Zero;
        }
        return toward;
    }

    /// <summary>True once per cut of the combo, at each impact event, with the cut's hit (the last is the heavy one,
    /// all harder in the rage).</summary>
    public bool TryTakeCut(out int damage)
    {
        damage = 0;
        if (!Animation.ConsumeEvent(ImpactEvent)) return false;
        damage = Rage(_cut >= 2 ? PyramidMobConfig.PharaohFinalCutDamage : PyramidMobConfig.PharaohCutDamage);
        _cut++;
        return true;
    }

    /// <summary>True once per raised crook, at the summon clip's event.</summary>
    public bool TryTakeSummon() => Animation.ConsumeEvent(SummonEvent);

    /// <summary>True once per cursed bolt, at the curse clip's release, with where it leaves the crook.</summary>
    public bool TryTakeCurseRelease(out Vector3 origin)
    {
        origin = EyePoint + Forward * (BodyHalfExtent + 0.4f);
        return Animation.ConsumeEvent(ReleaseEvent);
    }

    /// <summary>The cursed bolt's hit.</summary>
    public int CurseDamage => Rage(PyramidMobConfig.PharaohCurseDamage);

    /// <summary>Whether the reach of a cut lands on a player whose eye is at <paramref name="eye"/>.</summary>
    public bool CutReaches(Vector3 eye) => MobTargets.InMeleeReach(Position, eye, PyramidMobConfig.PharaohComboReach);

    /// <summary>The item field a server sends: the players its pool is scaled for, and whether its eyes are lit over them
    /// (<see cref="NetEyesBit"/>).</summary>
    public ushort PackNet() => (ushort)(Players | (EyesLit ? NetEyesBit : 0));

    /// <summary>A client's mirror takes what the server packed (<see cref="PackNet"/>).</summary>
    public void MirrorNet(ushort packed)
    {
        Players = ClampPlayers(packed & ~NetEyesBit);
        EyesLit = (packed & NetEyesBit) != 0;
    }

    private const int NetEyesBit = 1 << 8;

    /// <inheritdoc />
    public override void AnimateCosmetics(float deltaTime, ChunkManager? chunks)
    {
        base.AnimateCosmetics(deltaTime, chunks);
        if (EyesLit) _lit += deltaTime;
    }

    // The crook's glow while a curse winds up, the gold of a raised crook: the tells
    /// <inheritdoc />
    public override Vector4 BodyTint
    {
        get
        {
            if (Animation.IsPlaying(CurseClip) && Animation.ActionProgress < 0.6f)
                return new Vector4(0.25f, 0.55f, 0.08f, 0.35f * MathUtils.Clamp01(Animation.ActionProgress / 0.6f));
            if (Animation.IsPlaying(SummonClip) && Animation.ActionProgress < 0.55f)
                return new Vector4(0.7f, 0.5f, 0.12f, 0.3f);
            return Vector4.Zero;
        }
    }

    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet) => IsDying ? Matrix4x4.Identity : base.ShapeEffect(feet);

    /// <inheritdoc />
    public override void PosePartsAt(RigSkeleton skeleton, in Matrix4x4 root, Span<Matrix4x4> parts)
    {
        base.PosePartsAt(skeleton, root, parts);
        if (!MaskCracked) return;
        var shard = skeleton.IndexOf(MaskShardGroup);
        if (shard >= 0) parts[shard] = Matrix4x4.CreateScale(0f) * parts[shard];
    }

    /// <summary>Throws, naming the model file, unless the model is a humanoid rig with every clip and event the fight
    /// plays.</summary>
    public static void ValidateContent(EntityType type)
    {
        const string kind = "Pharaoh";
        EntityContract.RequireHumanoid(type, kind, ComboClip, ImpactEvent);
        EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, SummonClip), SummonEvent);
        EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, CurseClip), ReleaseEvent);
        EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, PhaseClip), CrackEvent);
        EntityContract.RequireClip(type, kind, StaggerClip);
        EntityContract.RequireClip(type, kind, StandClip);
        EntityContract.RequireClip(type, kind, ThroneIdleClip);
        EntityContract.RequireParts(type, kind, [MaskShardGroup]);
    }

    private static int ClampPlayers(int players) => Math.Clamp(players, 1, PyramidMobConfig.PharaohMaxScaledPlayers);

    private static float? TimeOf(AnimationClip clip, string eventName)
    {
        foreach (var e in clip.Events)
            if (e.Name == eventName) return e.Time;
        return null;
    }
}
