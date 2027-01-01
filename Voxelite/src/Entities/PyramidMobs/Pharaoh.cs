using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.BossMarks;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>
/// The pharaoh: the undead boss on the throne of a desert pyramid's burial chamber. This class is the body, the same on the
/// authoritative side and on a client's mirror. It sits (<c>throne_idle</c>), its eyes dark, until its chamber's fight begins
/// (<see cref="Simulation.Pyramids.PharaohFight"/>): its eyes light (<see cref="Stir"/>) and it rises (<c>stand</c>) with its
/// health scaled to the players in the chamber (<see cref="Wake"/>), and while they still watch that it neither acts nor is
/// hurt (<see cref="IsHeld"/>). From then on <see cref="PharaohCombat"/>, built on its first own frame, decides its moves
/// (<see cref="PharaohMove"/>), each a clip that rides the attack count; what they lay, raise and set running in the hall are
/// its <see cref="Marks"/>, which ride entries of their own and pose its props (<see cref="PharaohProps"/>). A heavy blow
/// staggers it. At half health its mask cracks (the <c>MaskShard</c> group is hidden from then on) and it rages.
/// What a blow does to it depends on where it comes from (<see cref="ScaleDamage"/>). Main thread only.
/// </summary>
public sealed class Pharaoh : CaveMob
{
    /// <summary>The entity file name (<c>assets/data/entities/pharaoh.json</c>).</summary>
    public const string EntityName = "pharaoh";

    public const string SummonClip = "summon";
    public const string CurseClip = "curse";
    public const string PhaseClip = "phase";
    public const string StandClip = "stand";
    public const string ThroneIdleClip = "throne_idle";
    private const string SandStepClip = "sand_step";

    public const string ImpactEvent = "impact";
    public const string SummonEvent = "summon";
    public const string ReleaseEvent = "release";
    public const string CrackEvent = "crack";
    public const string DissolveEvent = "dissolve";
    public const string FormEvent = "form";
    public const string RaiseEvent = "raise";

    /// <summary>The model group hidden once the mask has cracked.</summary>
    public const string MaskShardGroup = "MaskShard";

    // The clip of each move, in PharaohMove's order
    private static readonly string[] Clips =
    [
        "combo", SummonClip, CurseClip, "stagger", PhaseClip, StandClip, "combo_spin", SandStepClip, "pull", "throw",
        "obelisks", "scarabs", "storm", "judgment", "ward",
    ];

    // The events the show answers, whatever clip they come in; an impact is what its move makes of it (CueOf)
    private static readonly (string Event, PharaohCue Cue)[] CueEvents =
    [
        (SummonEvent, PharaohCue.Summon), (ReleaseEvent, PharaohCue.Release), ("catch", PharaohCue.Catch),
        (DissolveEvent, PharaohCue.Dissolve), (FormEvent, PharaohCue.Form), (RaiseEvent, PharaohCue.Ward),
        (CrackEvent, PharaohCue.Crack), ("burst", PharaohCue.Scream),
    ];

    private const int NetPlayersMask = 0xFF;
    private const int NetEyesBit = 1 << 8;
    private const int NetWardBit = 1 << 9;

    // How far into the phase clip the mask cracks (its crack event), and between which times of the sand step it is sand
    private readonly float _crackShare = 0.36f;
    private readonly float _sandFrom;
    private readonly float _sandTo = 1f;
    private readonly MarkLedger<PharaohMark> _marks = new(PharaohProps.BurstSeconds);
    private readonly PendingList<PharaohCue> _cues = new();
    private readonly List<Vector3> _swallowed = [];
    private readonly List<Vector3> _taken = [];
    private PharaohProps? _props;
    private float _staggerCooldown;
    private bool _staggerDue;
    private bool _phased;
    // Seconds since its eyes lit, on the side that draws them
    private float _lit;
    // Where a move carries the body: the sand's way, held at its end, or a stride under a cut
    private (Vector3 From, Vector3 To, float Seconds)? _carried;
    private float _carriedFor;
    private Vector3 _stride;
    private float _strideLeft;

    /// <param name="type">The kind, with its model and clips.</param>
    /// <param name="position">The body center, standing at the throne.</param>
    /// <param name="players">The players its health is scaled for; a fresh pharaoh sits on its throne.</param>
    public Pharaoh(EntityType type, Vector3 position, int players = 1)
        : base(type, position, 0, PyramidMobConfig.PharaohWalkClipSpeed, spawnIn: false)
    {
        Players = ClampPlayers(players);
        Health = MaxHealth;
        Animation.SetGait(ThroneIdleClip, ThroneIdleClip, PyramidMobConfig.PharaohWalkClipSpeed, 0f);
        if (Animation.Find(PhaseClip) is { Length: > 0f } phase) _crackShare = phase.EventSeconds(CrackEvent) / phase.Length;
        if (Animation.Find(SandStepClip) is { Length: > 0f } step)
        {
            _sandFrom = step.EventSeconds(DissolveEvent) / step.Length;
            _sandTo = step.EventSeconds(FormEvent) / step.Length;
        }
    }

    // --- Its state ---

    /// <summary>The players its health pool is scaled for (1 until it wakes).</summary>
    public int Players { get; private set; }

    /// <summary>Whether it still sits on its throne: it has not risen yet (no clip started).</summary>
    public bool IsSeated => AttackCount == 0;

    /// <summary>Whether its eyes are lit: once it stirs, and from then on.</summary>
    public bool EyesLit { get; private set; }

    /// <summary>Whether it is held as it is while its rise is watched: it does nothing and nothing hurts it. The
    /// authoritative side's.</summary>
    public bool IsHeld { get; internal set; }

    /// <summary>Whether somebody struck it on its throne, which starts its fight and does it no harm.</summary>
    internal bool Provoked { get; private set; }

    /// <summary>Whether the sand stands about it that swallows shots from afar.</summary>
    public bool Warded { get; private set; }

    /// <summary>Whether it is sand right now, in the middle of a sand step: nothing hurts it.</summary>
    public bool IsSand => Animation.IsPlaying(SandStepClip) && Animation.ActionProgress >= _sandFrom && Animation.ActionProgress < _sandTo;

    // They catch like a wick: two short flickers, then they burn
    /// <inheritdoc />
    public override bool SkinGlows => !IsSeated || (EyesLit && _lit is < 0.09f or > 0.2f and < 0.34f or > 0.46f);

    /// <summary>Whether it rages: risen, and at or under half health.</summary>
    public bool Enraged => !IsSeated && Health * 2 <= MaxHealth;

    /// <summary>Whether its mask shows cracked: enraged and past the phase clip's crack.</summary>
    public bool MaskCracked =>
        Enraged && !(Animation.IsPlaying(PhaseClip) && Animation.ActionProgress < _crackShare);

    /// <summary>What its fight has lying, standing and running in the hall, laid by the fight or taken from the wire.</summary>
    public IReadOnlyList<PharaohMark> Marks => _marks.Live;

    /// <summary>The marks that struck a moment ago, each with the seconds since.</summary>
    internal IReadOnlyList<(PharaohMark Mark, float Age)> Bursts => _marks.Bursts;

    /// <summary>The move its clip shows, or the last one it showed.</summary>
    internal PharaohMove CurrentMove => (PharaohMove)CurrentVariant;

    /// <summary>The way it faces, a unit vector on the ground.</summary>
    public Vector3 Heading => Forward;

    /// <summary>The point its curses leave the crook at.</summary>
    public Vector3 CrookPoint => EyePoint + Forward * (BodyHalfExtent + 0.4f);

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
    /// <remarks>The gold in the sound goes with the mask.</remarks>
    public override string? HitSoundGroup => MaskCracked ? SfxLibrary.PharaohBareHitGroup : base.HitSoundGroup;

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
    protected override bool FacesTarget => !IsSeated && !IsHeld && Aim == null;

    // The players who watch its rise are nobody to chase, and it stays on its throne for them
    /// <inheritdoc />
    protected override bool Wanders => !IsSeated && !IsHeld;

    /// <inheritdoc />
    public override string AttackClip => Clips[0];

    /// <inheritdoc />
    protected override int AttackVariants => Clips.Length;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => Clips[variant];

    // Before the rage a combo's wind-up plays slower than authored: the tell
    /// <inheritdoc />
    protected override float WindupFactorOf(int variant) =>
        (PharaohMove)variant is PharaohMove.Combo or PharaohMove.ComboSpin && !Enraged ? PyramidMobConfig.PharaohComboWindupFactor : 1f;

    /// <summary>A raw <paramref name="damage"/> of its, which lands harder in its rage.</summary>
    internal int Rage(int damage) =>
        Enraged ? (int)MathF.Round(damage * PyramidMobConfig.PharaohRageDamageFactor) : damage;

    /// <summary>The cursed orb's hit.</summary>
    internal int CurseDamage => Rage(PyramidMobConfig.PharaohCurseDamage);

    // --- The throne ---

    /// <summary>Its eyes light, still seated.</summary>
    public void Stir() => EyesLit = true;

    /// <summary>Rises from the throne for <paramref name="players"/> players, its pool scaled to them and whole. Does nothing
    /// once risen.</summary>
    public void Wake(int players)
    {
        if (!IsSeated || IsDying) return;
        Stir();
        Players = ClampPlayers(players);
        Health = MaxHealth;
        StartAttack((int)PharaohMove.Stand);
    }

    /// <inheritdoc />
    protected override void OnAttackStarted(int variant)
    {
        if ((PharaohMove)variant == PharaohMove.Stand)
            Animation.SetGait(EntityAnimator.IdleClip, EntityAnimator.WalkClip, PyramidMobConfig.PharaohWalkClipSpeed);
    }

    // --- Its fight, on the authoritative side ---

    /// <summary>The hall it fights in; null on a client's mirror, and until its fight's first frame.</summary>
    internal PharaohArena? Arena { get; private set; }

    /// <summary>Its fight; null on a client's mirror, and until its first frame.</summary>
    internal PharaohCombat? Combat { get; private set; }

    /// <summary>Takes <paramref name="arena"/> for its fight.</summary>
    internal void Enter(in PharaohArena arena)
    {
        Arena = arena;
        Combat = new PharaohCombat(this, arena, _marks);
    }

    /// <summary>Its fight, in the hall it entered or on the ground round it.</summary>
    internal PharaohCombat Fight()
    {
        if (Combat == null) Enter(PharaohArena.Around(Feet));
        return Combat!;
    }

    /// <summary>Starts <paramref name="move"/>.</summary>
    internal void Begin(PharaohMove move) => StartAttack((int)move);

    /// <summary>How long after its clip started the <paramref name="nth"/> event named <paramref name="eventName"/> of
    /// <paramref name="move"/> comes.</summary>
    internal float EventSeconds(PharaohMove move, string eventName, int nth = 0) =>
        Animation.Find(Clips[(int)move])?.EventSeconds(eventName, nth, WindupFactorOf((int)move)) ?? 0f;

    /// <summary>The way a move holds it facing; null while it faces whoever it hunts.</summary>
    internal Vector3? Aim { get; set; }

    /// <summary>Whether it stands still between two moves: its opening.</summary>
    internal bool Holds { get; set; }

    /// <summary>Carries it as sand to <paramref name="feet"/> within <paramref name="seconds"/>, through whatever stands
    /// between, and holds it there until <see cref="Settle"/>.</summary>
    internal void RunAsSand(Vector3 feet, float seconds)
    {
        _carried = (Feet, feet, MathF.Max(seconds, 0.01f));
        _carriedFor = 0f;
    }

    /// <summary>It is where the sand ran to.</summary>
    internal void TakeForm()
    {
        if (_carried is { } way) _carriedFor = way.Seconds;
    }

    /// <summary>Walks it on at <paramref name="velocity"/> for so long while a clip plays.</summary>
    internal void Stride(Vector3 velocity, float seconds)
    {
        _stride = velocity;
        _strideLeft = seconds;
    }

    /// <summary>A move is over: nothing carries or aims it any more.</summary>
    internal void Settle()
    {
        if (_carried != null) SetVelocity(Vector3.Zero);
        _carried = null;
        _strideLeft = 0f;
        Aim = null;
    }

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime, ChunkManager chunks)
    {
        if (IsDying) Settle();
        if (_carried is { } way)
        {
            _carriedFor = MathF.Min(way.Seconds, _carriedFor + deltaTime);
            var center = Vector3.Lerp(way.From, way.To, MathUtils.SmoothStep(_carriedFor / way.Seconds))
                         + new Vector3(0f, BodyHalfHeight + 0.01f, 0f);
            SetVelocity((center - Position) / deltaTime);
            Position = center;
            IsGrounded = true;
            Animation.Update(deltaTime, 0f);
            return;
        }
        if (_strideLeft > 0f && _stride != Vector3.Zero)
        {
            _strideLeft -= deltaTime;
            var speed = _stride.Length();
            Walk(_stride / speed, target?.Eye, speed, speed, JumpSpeed, deltaTime, chunks);
            return;
        }
        base.Locomote(move, target, wander, deltaTime, chunks);
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _staggerCooldown = MathF.Max(0f, _staggerCooldown - scaledDelta);
        TickLooks(scaledDelta);
        if (IsDying || IsDead) EndFight();
    }

    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        if (IsSeated || IsHeld || IsDying) return;
        if (Aim is { } aim) FaceYaw(YawOf(aim), deltaTime);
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

    // Its fight starts its moves; here it only walks up to whoever is nearest
    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target) =>
        IsSeated || IsHeld || Holds || dist < PyramidMobConfig.PharaohStandoffBlocks ? Vector3.Zero : toward;

    // Nothing of its fight outlives it
    private void EndFight()
    {
        _marks.Clear();
        Warded = false;
    }

    // --- Damage ---

    /// <summary>The far damage it took lately, which makes its ward due.</summary>
    internal float FarDamage { get; private set; }

    /// <summary>Lets so much of <see cref="FarDamage"/> go.</summary>
    internal void ForgetFarDamage(float amount) => FarDamage = MathF.Max(0f, FarDamage - amount);

    /// <summary>Raises the ward.</summary>
    internal void RaiseWard()
    {
        Warded = true;
        FarDamage = 0f;
    }

    /// <summary>Lets the ward fall.</summary>
    internal void DropWard() => Warded = false;

    /// <summary>Where the shots came from that the ward swallowed since the last call.</summary>
    internal IReadOnlyList<Vector3> TakeSwallowed()
    {
        _taken.Clear();
        _taken.AddRange(_swallowed);
        _swallowed.Clear();
        return _taken;
    }

    // On its throne, and while its rise is watched, nothing clings to it either
    /// <inheritdoc />
    protected override bool ShedsEffects => IsSeated || IsHeld;

    /// <summary>
    /// What a blow from <paramref name="from"/> does to it: nothing from outside its hall, where none of its moves reach, and
    /// nothing while it is sand. A blow from afar counts toward its ward, and one that meets the ward is swallowed. On its
    /// throne any blow is let through, to provoke it (<see cref="TakeDamage"/>).
    /// </summary>
    public override int ScaleDamage(int amount, Vector3 from)
    {
        if (IsSeated || IsHeld) return amount;
        if (IsSand || Arena is { } arena && !arena.Contains(from)) return 0;
        amount = base.ScaleDamage(amount, from);
        var away = new Vector2(from.X - Position.X, from.Z - Position.Z).Length();
        if (away <= PharaohMovesConfig.WardFarBlocks) return amount;
        if (Warded)
        {
            _swallowed.Add(from);
            return 0;
        }
        FarDamage += amount;
        return amount;
    }

    /// <summary>A blow hurts it only once it has risen and nobody watches that any more; on its throne it is provoked
    /// (<see cref="Provoked"/>). A heavy one breaks off what it is at, but not often, and not its sand step, its thrown khopesh,
    /// its rising, its rage's start or the judgment.</summary>
    public override void TakeDamage(int amount)
    {
        if (IsHeld || amount <= 0) return;
        if (IsSeated)
        {
            Provoked = true;
            return;
        }
        base.TakeDamage(amount);
        if (IsDying || amount < PyramidMobConfig.PharaohStaggerHit || _staggerCooldown > 0f || IsUnbreakable) return;
        _staggerDue = true;
        _staggerCooldown = PyramidMobConfig.PharaohStaggerCooldownSeconds;
    }

    private bool IsUnbreakable => Animation.IsActionPlaying && (PharaohMove)CurrentVariant is PharaohMove.Phase
        or PharaohMove.Stand or PharaohMove.SandStep or PharaohMove.Throw or PharaohMove.Judgment;

    // --- The wire ---

    /// <summary>The item field a server sends: the players its pool is scaled for, whether its eyes are lit
    /// (<see cref="NetEyesBit"/>) and whether its ward is up (<see cref="NetWardBit"/>).</summary>
    public ushort PackNet() => (ushort)(Players | (EyesLit ? NetEyesBit : 0) | (Warded ? NetWardBit : 0));

    /// <summary>A client's mirror takes what the server packed (<see cref="PackNet"/>).</summary>
    public void MirrorNet(ushort packed)
    {
        Players = ClampPlayers(packed & NetPlayersMask);
        EyesLit = (packed & NetEyesBit) != 0;
        Warded = (packed & NetWardBit) != 0;
    }

    /// <summary>A client's mirror takes the server's live marks whole (<see cref="MarkLedger{TMark}.Mirror"/>).</summary>
    public void MirrorMarks(IReadOnlyList<PharaohMark> live) => _marks.Mirror(live);

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        TickLooks(deltaTime);
        if (IsDying) EndFight();
        _marks.Coast(deltaTime);
    }

    // --- Looks ---

    /// <summary>True once per mark that struck or ran out, with the mark: its burst's cue, on both sides.</summary>
    public bool TryTakeStruck(out PharaohMark mark) => _marks.TryTakeStruck(out mark);

    /// <summary>True once per moment of its clips the show answers, on both sides.</summary>
    public bool TryTakeCue(out PharaohCue cue) => _cues.TryTake(out cue);

    // The moments of its clips, on both sides
    private void TickLooks(float deltaTime)
    {
        _marks.TickBursts(deltaTime);
        foreach (var (name, cue) in CueEvents)
            while (Animation.ConsumeEvent(name)) _cues.Add(cue);
        while (Animation.ConsumeEvent(ImpactEvent))
            _cues.Add((PharaohMove)CurrentVariant switch
            {
                PharaohMove.Pull => PharaohCue.Cast,
                PharaohMove.Obelisks or PharaohMove.Scarabs or PharaohMove.Judgment => PharaohCue.Strike,
                PharaohMove.Storm => PharaohCue.Storm,
                _ => PharaohCue.Swing,
            });
    }

    /// <inheritdoc />
    public override void AnimateCosmetics(float deltaTime, ChunkManager? chunks)
    {
        base.AnimateCosmetics(deltaTime, chunks);
        if (EyesLit) _lit += deltaTime;
    }

    // What winds up shows on it: curse green for the crook's magic, gold for the sun's and the summons, sand for the ward
    /// <inheritdoc />
    public override Vector4 BodyTint
    {
        get
        {
            var wound = MathUtils.Clamp01(Animation.ActionProgress / 0.55f);
            if (Animation.IsActionPlaying && Animation.ActionProgress < 0.6f)
                switch ((PharaohMove)CurrentVariant)
                {
                    case PharaohMove.Curse or PharaohMove.Pull: return new Vector4(0.25f, 0.55f, 0.08f, 0.35f * wound);
                    case PharaohMove.Summon: return new Vector4(0.7f, 0.5f, 0.12f, 0.3f);
                    case PharaohMove.Obelisks or PharaohMove.Judgment: return new Vector4(0.8f, 0.55f, 0.15f, 0.35f * wound);
                }
            return Warded ? new Vector4(0.55f, 0.4f, 0.2f, 0.25f) : Vector4.Zero;
        }
    }

    // A body that dies or stands about as sand is posed by its clip alone
    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet) => IsDying ? Matrix4x4.Identity : base.ShapeEffect(feet);

    // Its props stand all over the hall
    /// <inheritdoc />
    protected override float PoseReach(float rigReach) => MathF.Max(rigReach, PharaohMovesConfig.StormReach * 1.6f);

    /// <inheritdoc />
    public override void PosePartsAt(RigSkeleton skeleton, in Matrix4x4 root, Span<Matrix4x4> parts)
    {
        base.PosePartsAt(skeleton, root, parts);
        if (!ReferenceEquals(_props?.Skeleton, skeleton)) _props = new PharaohProps(skeleton);
        // Its lean and its flinch are its body's, not theirs
        if (!Matrix4x4.Invert(BodyEffect(Feet), out var straight)) straight = Matrix4x4.Identity;
        _props!.Pose(_marks.Live, _marks.Bursts, straight, parts);
        if (!MaskCracked) return;
        var shard = skeleton.IndexOf(MaskShardGroup);
        if (shard >= 0) parts[shard] = Matrix4x4.CreateScale(0f) * parts[shard];
    }

    /// <summary>Throws, naming the model file, unless the model is a humanoid rig with every clip, event and prop the fight
    /// needs.</summary>
    public static void ValidateContent(EntityType type)
    {
        const string kind = "Pharaoh";
        EntityContract.RequireHumanoid(type, kind, Clips[0], ImpactEvent);
        foreach (var clip in Clips) EntityContract.RequireClip(type, kind, clip);
        EntityContract.RequireClip(type, kind, ThroneIdleClip);
        foreach (var (clip, name) in new[]
                 {
                     (SummonClip, SummonEvent), (CurseClip, ReleaseEvent), (PhaseClip, CrackEvent), ("combo_spin", ImpactEvent),
                     (SandStepClip, DissolveEvent), (SandStepClip, FormEvent), (SandStepClip, ImpactEvent), ("pull", ImpactEvent),
                     ("throw", ReleaseEvent), ("obelisks", ImpactEvent), ("scarabs", ImpactEvent), ("judgment", ImpactEvent),
                     ("ward", RaiseEvent),
                 })
            EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, clip), name);
        EntityContract.RequireParts(type, kind, [MaskShardGroup, .. PharaohProps.RequiredParts]);
    }

    private static int ClampPlayers(int players) => Math.Clamp(players, 1, PyramidMobConfig.PharaohMaxScaledPlayers);
}
