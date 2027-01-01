using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Core;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Interaction;

namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>
/// The T-rex, the underground jungle's miniboss. It lies asleep (<see cref="TRexSlumber"/>) until somebody disturbs it: first
/// it stirs with an eye open, then it is up (<see cref="IsUp"/>), and only then shows its health. Up, it hunts whoever it
/// notices: it runs faster than a sprint but swings round slowly, bites and grabs what is before it, stomps what is at its
/// feet, sweeps its tail at what is behind it, roars, and charges in a straight line that rock ends in a daze. Somebody it
/// cannot reach has the rock rammed (<see cref="TRexBlow.Ram"/>), and after <see cref="TRexConfig.RamLimit"/> of those it walks
/// off and mends. Badly hurt it rages. What each clip does is told once by <see cref="TryTakeBlow"/> for
/// <c>TRexAttacks</c> to bill, and what there is to see of it by <see cref="TakeShows"/>. Up, charging and raging ride its
/// <see cref="Posture"/> to a client; the rest is counted clips and velocity. Main thread only.
/// </summary>
public sealed class TRex : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/trex.json</c>).</summary>
    public const string EntityName = "trex";

    // The loops: running, charging, and lying asleep (not named "sleep": it does not keep the wild animals' nights)
    public const string SprintClip = "run";
    public const string ChargeClip = "charge";
    public const string SlumberClip = "slumber";

    // The counted action clips (RealmMob.StartAttack), which a client's mirror replays by their index here
    internal const int BiteAction = 0;
    internal const int GrabAction = 1;
    private const int ThrashAction = 2;
    internal const int TailAction = 3;
    internal const int StompAction = 4;
    internal const int RoarAction = 5;
    private const int RageAction = 6;
    internal const int WindupAction = 7;
    private const int RamAction = 8;
    private const int DazeAction = 9;
    private const int StirAction = 10;
    private const int WakeAction = 11;
    private const int SettleAction = 12;

    private static readonly string[] ActionClips =
        ["bite", "grab", "thrash", "tail", "stomp", "roar", "rage", "windup", "ram", "daze", "stir", "wake", "settle"];

    // The timeline events: a blow lands, the voice breaks out, the charge starts, the held one is thrown, the body hits
    // the ground
    private const string ImpactEvent = "impact";
    private const string RoarEvent = "roar";
    private const string ReleaseEvent = "release";
    private const string ThrowEvent = "throw";
    private const string ThudEvent = "thud";

    private const byte UpBit = 1;
    private const byte ChargingBit = 2;
    private const byte RagingBit = 4;

    // What its charge ends at
    private static readonly ChargeWall Wall = new(TRexConfig.CrashAheadBlocks, TRexConfig.CrashLowBlocks,
        TRexConfig.CrashHighBlocks, TRexConfig.CrashHalfWidthBlocks);

    private readonly TRexSlumber _slumber = new();
    private readonly TRexBlows _blows = new();
    private readonly HashSet<object> _rammed = [];
    private Vector3 _lair;
    private IMobTarget? _quarry;
    private Vector3? _wrongedFrom;

    private bool _up;
    private bool _charging;
    private bool _raging;
    private bool _hurrying;
    private bool _lunging;
    private bool _inReach;

    private float _anger;
    private float _aloneFor;
    private float _homeFor;
    private float _leaving;
    private float _mended;

    private float _baffledFor;
    private int _rams;

    private Vector3 _chargeDirection;
    private float _chargeLeft;
    private float _chargeAge;

    private TRexBlow _blow;
    private TRexShows _shows;
    private float _stride;
    private float _snoreIn = 1f;

    public TRex(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, TRexConfig.WalkClipSpeed, spawnIn)
    {
        Facing = Random.Shared.NextSingle() * MathF.Tau;
        _lair = Feet;
        Animation.SetGait(SlumberClip, SlumberClip, WalkSpeed);
        KeepNose();
    }

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.TRex;

    /// <summary>Whether it is awake and on its feet.</summary>
    public bool IsUp => _up;

    /// <summary>Whether it runs its charge right now.</summary>
    public bool IsCharging => _charging;

    /// <summary>Whether it wants to be somewhere and gets nowhere.</summary>
    public bool IsPushing => _baffledFor > 0f;

    /// <summary>Whether it rages.</summary>
    public bool IsRaging => _raging;

    /// <summary>Whether it gave up on somebody out of its reach and walks off.</summary>
    public bool IsLeaving => _leaving > 0f;

    /// <summary>Whether it reels from a wall it ran into or a hold that was beaten off.</summary>
    public bool IsDazed => IsPlaying(DazeAction);

    /// <summary>Who is in its jaws, or null.</summary>
    public TRexGrip? Grip { get; private set; }

    private bool IsPlaying(int action) => Animation.IsPlaying(ActionClips[action]);

    /// <inheritdoc />
    protected override float BaseBodyHeight => TRexConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => TRexConfig.HalfExtent;

    /// <inheritdoc />
    public override float HeadAboveCenter => _up ? TRexConfig.HealthbarAboveCenter : 0f;

    /// <inheritdoc />
    protected override ReadOnlySpan<BodyPart> BodyBoxes =>
        !_up ? TRexBody.Lying
        : IsPlaying(BiteAction) || IsPlaying(GrabAction) || IsPlaying(ThrashAction) || IsPlaying(DazeAction) || _charging
            ? TRexBody.JawsDown
            : TRexBody.Standing;

    /// <summary>Where it looks from: the raised head.</summary>
    public Vector3 HeadPoint => Feet + new Vector3(0f, 4.6f, 0f) + FacingDirection * 2f;

    /// <inheritdoc />
    public override float ShoveSpeed => 0f;

    // Nothing a player swings or sets off moves it
    /// <inheritdoc />
    public override void Shove(Vector3 direction, float speed)
    {
    }

    // A miniboss is never a champion on top
    /// <inheritdoc />
    protected override bool MayBeChampion => false;

    /// <inheritdoc />
    protected override float WalkSpeed => TRexConfig.WalkSpeed;

    /// <inheritdoc />
    protected override (string Clip, float Speed) WalkGait => (EntityAnimator.WalkClip, TRexConfig.WalkClipSpeed);

    /// <inheritdoc />
    protected override float JumpSpeed => TRexConfig.JumpSpeed;

    /// <inheritdoc />
    protected override string? RunClip => !_up ? null : _charging ? ChargeClip : SprintClip;

    /// <inheritdoc />
    protected override float RunSpeed => _charging ? TRexConfig.ChargeClipSpeed : TRexConfig.RunClipSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor =>
        (_charging ? TRexConfig.ChargeSpeed : _lunging ? TRexConfig.LungeSpeed : _hurrying ? TRexConfig.RunSpeed : WalkSpeed)
        / WalkSpeed * (_raging ? TRexConfig.RageSpeedFactor : 1f);

    /// <inheritdoc />
    protected override float NoseTurnRate =>
        IsPlaying(WindupAction) ? TRexConfig.WindupTurnRate
        : Animation.IsActionPlaying ? TRexConfig.BlowTurnRate : _hurrying ? TRexConfig.RunTurnRate : TRexConfig.WalkTurnRate;

    // Its blows go where they were aimed; only the jaws and the pawing still follow a little
    /// <inheritdoc />
    protected override bool FacesTarget =>
        _up && !_charging && (!Animation.IsActionPlaying
                              || IsPlaying(BiteAction) || IsPlaying(GrabAction) || IsPlaying(RoarAction));

    /// <inheritdoc />
    protected override bool IsCommitted => _charging;

    /// <inheritdoc />
    protected override bool Wanders => false;

    /// <inheritdoc />
    public override string AttackClip => ActionClips[BiteAction];

    /// <inheritdoc />
    protected override int AttackVariants => ActionClips.Length;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => ActionClips[variant];

    /// <inheritdoc />
    public override bool ShowsHealthbar => _up;

    /// <inheritdoc />
    public override float DeathSeconds => TRexConfig.DeathSeconds;

    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet) => IsDying ? ShrinkAway(feet) : base.ShapeEffect(feet);

    /// <summary>Throws, naming the model file, unless the model is a rig on the humanoid group names with its loops, every
    /// action clip and the events they are timed by.</summary>
    public static void ValidateContent(EntityType type)
    {
        const string kind = "T-rex";
        EntityContract.RequireHumanoid(type, kind, ActionClips[BiteAction], ImpactEvent);
        foreach (var clip in (string[])[SprintClip, ChargeClip, SlumberClip, .. ActionClips])
            EntityContract.RequireClip(type, kind, clip);
        foreach (var (action, timed) in ((int, string)[])
                 [
                     (GrabAction, ImpactEvent), (TailAction, ImpactEvent), (StompAction, ImpactEvent), (RamAction, ImpactEvent),
                     (ThrashAction, ThrowEvent), (RoarAction, RoarEvent), (RageAction, RoarEvent), (WakeAction, RoarEvent),
                     (WindupAction, ReleaseEvent),
                 ])
            EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, ActionClips[action]), timed);
    }

    // --- Its sleep ---

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        if (!_up)
        {
            _slumber.Feel(targets, DistanceTo);
            return false;
        }
        if (IsLeaving) return false;
        if (_anger > 0f) ChooseQuarry(targets);
        else _quarry = null;
        return _quarry != null || NearestThreatSquared(targets) <= TRexConfig.NoticeRangeBlocks * TRexConfig.NoticeRangeBlocks;
    }

    // Angry it keeps after one body, behind a wall or up on a ledge too: who hurt it last, else who is nearest
    private void ChooseQuarry(IReadOnlyList<IMobTarget> targets)
    {
        var from = _wrongedFrom ?? Position;
        if (_wrongedFrom == null && _quarry is { IsImmune: false, IsDead: false } hunted
            && Vector3.Distance(hunted.Eye, Position) <= TRexConfig.AngerRangeBlocks) return;
        _wrongedFrom = null;
        _quarry = null;
        var nearest = TRexConfig.AngerRangeBlocks;
        for (var i = 0; i < targets.Count; i++)
        {
            var distance = Vector3.Distance(targets[i].Eye, from);
            if (targets[i].IsImmune || distance >= nearest) continue;
            nearest = distance;
            _quarry = targets[i];
        }
    }

    /// <inheritdoc />
    public override IMobTarget? Quarry => _up && !IsLeaving ? _quarry : null;

    private float DistanceTo(Vector3 eye) => Vector3.Distance(eye, AimPointFrom(eye) ?? Position);

    /// <inheritdoc />
    protected override float NoticeRadiusBlocks => _anger > 0f ? TRexConfig.AngerRangeBlocks : TRexConfig.NoticeRangeBlocks;

    /// <inheritdoc />
    public override void Hear(Vector3 at, float radius)
    {
        if (!_up) _slumber.Hear(DistanceTo(at), radius);
    }

    private void TickSlumber(float deltaTime)
    {
        MendSlowly(deltaTime);
        // Still lying down
        if (IsPlaying(SettleAction)) return;
        if (_slumber.Tick(deltaTime))
        {
            Wake();
            return;
        }
        if (_slumber.IsStirring && !IsPlaying(StirAction)) StartAttack(StirAction);
    }

    private void Wake()
    {
        if (_up || IsDying) return;
        SetUp(true);
        _lair = Feet;
        _slumber.Reset();
        _anger = TRexConfig.AngerSeconds;
        _aloneFor = _leaving = _baffledFor = _homeFor = 0f;
        _rams = 0;
        _blows.OnWoken();
        StartAttack(WakeAction);
    }

    private void LieDown()
    {
        StartAttack(SettleAction);
        SetUp(false);
        _slumber.Reset();
        _leaving = _anger = 0f;
    }

    // Up it stands, walks and runs; down the slumber is the whole locomotion pair
    private void SetUp(bool up)
    {
        if (_up == up) return;
        _up = up;
        if (up) Regait(0.4f);
        else Animation.SetGait(SlumberClip, SlumberClip, WalkSpeed, 0.6f);
    }

    private void SetCharging(bool charging)
    {
        if (_charging == charging) return;
        _charging = charging;
        if (_up) Regait(EntityAnimator.GaitBlendSeconds);
    }

    private void MendSlowly(float deltaTime)
    {
        if (Health >= MaxHealth || IsDying) return;
        _mended += MaxHealth * TRexConfig.HealShare * deltaTime;
        var whole = (int)_mended;
        if (whole <= 0) return;
        _mended -= whole;
        Mend(whole);
        if (Health > MaxHealth * TRexConfig.RageShare) _raging = false;
    }

    // --- Its temper ---

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount <= 0 || IsDying) return;
        _anger = TRexConfig.AngerSeconds;
        Grip?.NoteWound(amount);
        if (!_up) Wake();
    }

    // Somebody within its reach hurt it while it was leaving: it turns on them after all
    /// <inheritdoc />
    protected override void OnWronged(Vector3 from)
    {
        _wrongedFrom = from;
        if (IsLeaving && DistanceTo(from) <= TRexConfig.BiteFarBlocks && from.Y - Feet.Y < TRexConfig.BiteHighBlocks)
            _leaving = 0f;
    }

    /// <inheritdoc />
    public override int ScaleDamage(int amount, Vector3 from)
    {
        var scaled = base.ScaleDamage(amount, from);
        return IsDazed ? (int)MathF.Round(scaled * TRexConfig.DazedDamageFactor) : scaled;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        if (_raging) scaledDelta *= TRexConfig.RageHaste;
        _anger = MathF.Max(0f, _anger - scaledDelta);
        _blows.Tick(scaledDelta, Animation.IsActionPlaying);
    }

    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        // It lowers its head for the charge toward where they will be, and near by keeps its jaws a little before their way
        if (target != null && _up && !_charging && LeadSeconds(dist) is > 0f and var lead)
            FaceYaw(YawOf(target.Eye + target.Velocity * lead - Position), deltaTime);
        // As far round as it really came, before a blow is chosen by it
        NoseFirst(Vector3.Zero, deltaTime);
        KeepNose();
        TakeClipEvents();
        TickShows(deltaTime);
        if (IsDying) return;
        if (!_up)
        {
            TickSlumber(deltaTime);
            return;
        }
        _aloneFor = target == null ? _aloneFor + deltaTime : 0f;
        if (target != null) _homeFor = 0f;
        // The windup ends in the charge whether or not its target is still there to see
        if (Animation.ConsumeEvent(ReleaseEvent)) BeginCharge(dist);
    }

    private float LeadSeconds(float dist)
    {
        if (IsPlaying(WindupAction)) return TRexConfig.ChargeLead * dist / TRexConfig.ChargeSpeed;
        return FacesTarget && dist <= TRexConfig.BiteFarBlocks + TRexConfig.LungeBlocks ? TRexConfig.BiteLeadSeconds : 0f;
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (_charging) return _chargeDirection;
        _hurrying = false;
        // Somebody it cannot hurt (creative, flying) is only watched
        if (target.IsImmune) return Vector3.Zero;
        var sees = SeesTarget(HeadPoint, target, chunks);
        if (sees) _anger = MathF.Max(_anger, TRexConfig.AngerSeconds * 0.5f);
        var rise = target.Eye.Y - Player.Camera.EyeHeight - Feet.Y;
        _inReach = sees && dist <= TRexConfig.BiteFarBlocks && rise is >= -TRexConfig.LowBlocks and <= TRexConfig.BiteHighBlocks;

        if (!_raging && IsGrounded && Health <= MaxHealth * TRexConfig.RageShare)
        {
            _raging = true;
            StartAttack(RageAction);
            return Vector3.Zero;
        }
        if (IsGrounded && TryBlow(target, dist, sees))
        {
            // A roar reaches nobody it could not reach before
            if (!IsPlaying(RoarAction)) (_baffledFor, _rams) = (0f, 0);
            return Vector3.Zero;
        }
        if (GivesUpOn(chunks, toward)) return Vector3.Zero;
        _hurrying = dist > TRexConfig.RunBeyondBlocks;
        return dist < TRexConfig.StandoffBlocks ? Vector3.Zero : toward;
    }

    // --- Its blows ---

    // The first blow that would land on the target from here and is due; false for none
    private bool TryBlow(IMobTarget target, float dist, bool sees)
    {
        if (_blows.Choose(Feet, FacingDirection, target.Eye, dist, sees) is not { } action) return false;
        if (action is BiteAction or GrabAction)
            _lunging = Vector3.Dot(target.Eye - Feet, FacingDirection) > TRexConfig.LungeStopBlocks;
        StartAttack(action);
        return true;
    }

    /// <summary>Whether <paramref name="blow"/> landing now reaches a player whose eye is at <paramref name="eye"/>, whatever
    /// stands between.</summary>
    public bool Reaches(TRexBlow blow, Vector3 eye) => TRexBody.Reaches(blow, Feet, FacingDirection, eye);

    /// <summary>Where its foot comes down in a stomp.</summary>
    public Vector3 StompPoint => Feet + FacingDirection * TRexConfig.StompAheadBlocks;

    /// <summary>Where its jaws meet the ground in a bite and the rock in a ram.</summary>
    public Vector3 SnoutPoint => Feet + FacingDirection * 5.4f + new Vector3(0f, 0.9f, 0f);

    /// <summary>Where its breath leaves its raised head.</summary>
    public Vector3 MouthPoint => Feet + FacingDirection * 5f + new Vector3(0f, 4.4f, 0f);

    /// <summary>Where its jaws are while it shakes what it holds.</summary>
    public Vector3 JawPoint
    {
        get
        {
            var at = TRexGrip.JawsAt(Grip?.Age ?? 0f);
            return Feet + Right * at.X + new Vector3(0f, at.Y, 0f) + FacingDirection * at.Z;
        }
    }

    /// <summary>A blow of <paramref name="baseDamage"/>, scaled to where it spawned and to its rage.</summary>
    public int BlowDamage(int baseDamage) =>
        DangerDamage((int)MathF.Round(baseDamage * (_raging ? TRexConfig.RageDamageFactor : 1f)));

    /// <summary>What its clip just did to the world, once per blow; the manager bills it. Authoritative side.</summary>
    public bool TryTakeBlow(out TRexBlow blow)
    {
        blow = _blow;
        _blow = TRexBlow.None;
        return blow != TRexBlow.None && !IsDying && !IsDead;
    }

    /// <summary>Its grab caught <paramref name="target"/>: it shakes them now.</summary>
    public void Seize(IMobTarget target)
    {
        Grip = new TRexGrip(target, (int)MathF.Ceiling(MaxHealth * TRexConfig.GripBreakShare));
        StartAttack(ThrashAction);
    }

    /// <summary>It holds nobody any more; <paramref name="beatenOff"/>, it reels from it.</summary>
    public void LetGo(bool beatenOff)
    {
        Grip = null;
        if (!beatenOff || IsDying) return;
        StartAttack(DazeAction);
    }

    // --- Whoever is out of its reach ---

    // Getting no nearer to its target it rams the rock before it, and leaves after a few of those; true when it did either
    private bool GivesUpOn(ChunkManager chunks, Vector3 toward)
    {
        if (_baffledFor < TRexConfig.BaffledSeconds || !_blows.MayRam || !IsGrounded) return false;
        _baffledFor = 0f;
        if (_rams >= TRexConfig.RamLimit)
        {
            _rams = 0;
            _homeFor = 0f;
            _leaving = TRexConfig.LeaveSeconds;
            return true;
        }
        _rams++;
        _blows.OnRam();
        // With no rock before it (somebody across a pit) it only roars at them
        StartAttack(HasRockAhead(chunks, toward) ? RamAction : RoarAction);
        return true;
    }

    private bool HasRockAhead(ChunkManager chunks, Vector3 toward)
    {
        var reach = toward * TRexConfig.RamReachBlocks;
        // Low, at its snout and at its brow: a burrow too low for its head has rock over it
        foreach (var height in (ReadOnlySpan<float>)[0.6f, 1.5f, TRexConfig.Height])
        {
            var from = Feet + new Vector3(0f, height, 0f);
            if (BlockRaycaster.SegmentHitsBlock(from, from + reach, chunks)) return true;
        }
        return false;
    }

    // --- How it moves ---

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime, ChunkManager chunks)
    {
        if (_charging && !IsDying)
        {
            TickCharge(deltaTime, chunks);
            KeepNose();
            return;
        }

        SetCharging(false);
        if (IsDying || !_up) move = Vector3.Zero;
        else if (target == null) move = GoHome(deltaTime);
        if (_lunging)
        {
            _lunging = !IsDying && (IsPlaying(BiteAction) || IsPlaying(GrabAction))
                       && (target == null || Vector3.Dot(target.Eye - Position, FacingDirection) > TRexConfig.LungeStopBlocks);
            if (_lunging) move = FacingDirection;
        }
        base.Locomote(NoseFirst(move, deltaTime), target, null, deltaTime, chunks);
        KeepNose();

        // Wanting to go somewhere and getting nowhere, or standing right under somebody up on a ledge
        var stuck = target is { IsImmune: false } && !_inReach && !Animation.IsActionPlaying && !_blows.IsPausing
                    && new Vector2(Velocity.X, Velocity.Z).LengthSquared() < TRexConfig.BaffledSpeed * TRexConfig.BaffledSpeed;
        _baffledFor = stuck ? _baffledFor + deltaTime : MathF.Max(0f, _baffledFor - deltaTime * 0.5f);
    }

    // With nobody to hunt it goes back to where it slept, or as near as it gets, and lies down
    private Vector3 GoHome(float deltaTime)
    {
        _hurrying = false;
        if (Animation.IsActionPlaying) return Vector3.Zero;
        if (IsLeaving)
        {
            _leaving = MathF.Max(0f, _leaving - deltaTime);
            MendSlowly(deltaTime);
        }
        else if (_aloneFor < TRexConfig.RestAfterSeconds) return Vector3.Zero;

        _homeFor += deltaTime;
        var to = (_lair - Feet) with { Y = 0f };
        if (to.Length() > TRexConfig.HomeArriveBlocks && _homeFor < TRexConfig.HomeSeconds)
        {
            FaceYaw(YawOf(to), deltaTime);
            _hurrying = IsLeaving;
            return Vector3.Normalize(to);
        }
        if (IsLeaving || !IsGrounded) return Vector3.Zero;
        _homeFor = 0f;
        LieDown();
        return Vector3.Zero;
    }

    private void BeginCharge(float dist)
    {
        SetCharging(true);
        _chargeDirection = FacingDirection;
        _chargeLeft = dist <= 0f
            ? TRexConfig.ChargeSeconds
            : MathF.Min(TRexConfig.ChargeSeconds, (dist + TRexConfig.ChargePastBlocks) / TRexConfig.ChargeSpeed);
        _chargeAge = 0f;
        _rammed.Clear();
    }

    private void TickCharge(float deltaTime, ChunkManager chunks)
    {
        _chargeAge += deltaTime;
        _chargeLeft -= deltaTime;
        FaceYaw(YawOf(_chargeDirection), deltaTime);
        if (Wall.Stops(chunks, Feet, _chargeDirection))
        {
            SetCharging(false);
            SetVelocity(-_chargeDirection * 2f);
            _blow = TRexBlow.Crash;
            StartAttack(DazeAction);
            return;
        }

        base.Locomote(_chargeDirection, null, null, deltaTime, chunks);
        var speed = new Vector2(Velocity.X, Velocity.Z).Length();
        var stalled = _chargeAge > TRexConfig.ChargeStallGraceSeconds
                      && speed < TRexConfig.ChargeSpeed * TRexConfig.ChargeStallShare;
        if (_chargeLeft <= 0f || stalled) SetCharging(false);
    }

    /// <inheritdoc />
    public override bool IsRamming => _charging && !IsDying;

    /// <inheritdoc />
    public override (Vector3 Center, float HalfExtent) RamFront =>
        (Feet + FacingDirection * TRexConfig.ChargeAheadBlocks + new Vector3(0f, TRexConfig.ChargeHalfExtent, 0f),
            TRexConfig.ChargeHalfExtent);

    // Each body is thrown once per charge
    /// <inheritdoc />
    public override bool TryClaimRamHit(object victim) => _rammed.Add(victim);

    /// <inheritdoc />
    public override HitKind RamKind => HitKind.Heavy;

    /// <inheritdoc />
    public override int StrikeDamage =>
        _raging ? (int)MathF.Round(TRexConfig.ChargeDamage * TRexConfig.RageDamageFactor) : TRexConfig.ChargeDamage;

    /// <inheritdoc />
    public override float StrikeKnockbackSpeed => TRexConfig.ChargeKnockbackSpeed;

    /// <inheritdoc />
    public override float StrikeKnockbackLift => TRexConfig.ChargeKnockbackLift;

    // --- What is seen of it, on both sides of the wire ---

    // The clips' events, each a blow for the side that decides and a show for both
    private void TakeClipEvents()
    {
        if (Animation.ConsumeEvent(ImpactEvent))
        {
            _lunging = false;
            var (blow, show) = CurrentVariant switch
            {
                GrabAction => (TRexBlow.Grab, TRexShows.Bite),
                TailAction => (TRexBlow.Tail, TRexShows.Tail),
                StompAction => (TRexBlow.Stomp, TRexShows.Stomp),
                RamAction => (TRexBlow.Ram, TRexShows.Ram),
                _ => (TRexBlow.Bite, TRexShows.Bite),
            };
            _blow = blow;
            _shows |= show;
        }
        if (Animation.ConsumeEvent(RoarEvent))
        {
            // Getting up it only warns
            if (CurrentVariant != WakeAction) _blow = TRexBlow.Roar;
            _shows |= TRexShows.Roar;
        }
        if (Animation.ConsumeEvent(ThrowEvent)) _blow = TRexBlow.Throw;
        if (Animation.ConsumeEvent(ThudEvent)) _shows |= TRexShows.Thud;
    }

    private void TickShows(float deltaTime)
    {
        if (!_up || IsDying)
        {
            _stride = 0f;
            _snoreIn -= deltaTime;
            if (_snoreIn > 0f || IsDying || Animation.IsActionPlaying) return;
            _snoreIn = TRexConfig.SnoreEverySeconds;
            _shows |= TRexShows.Snore;
            return;
        }
        _stride += new Vector2(Velocity.X, Velocity.Z).Length() * deltaTime;
        if (_stride < (IsRunning ? TRexConfig.RunStrideBlocks : TRexConfig.WalkStrideBlocks)) return;
        _stride = 0f;
        _shows |= TRexShows.Step;
    }

    /// <summary>What there was to see and hear of it since the last call.</summary>
    public TRexShows TakeShows()
    {
        var shows = _shows;
        _shows = TRexShows.None;
        return shows;
    }

    /// <inheritdoc />
    protected override void OnAttackStarted(int variant)
    {
        if (variant == StirAction) _shows |= TRexShows.Stir;
        if (variant == DazeAction) _shows |= TRexShows.Ram;
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        TakeClipEvents();
        TickShows(deltaTime);
    }

    /// <inheritdoc />
    public override byte Posture =>
        (byte)((_up ? UpBit : 0) | (_charging ? ChargingBit : 0) | (_raging ? RagingBit : 0));

    /// <inheritdoc />
    public override void MirrorPosture(byte posture)
    {
        SetUp((posture & UpBit) != 0);
        SetCharging((posture & ChargingBit) != 0);
        _raging = (posture & RagingBit) != 0;
    }

    /// <inheritdoc />
    public override byte PostureShowing(string clip) => clip switch
    {
        SlumberClip => 0,
        ChargeClip => UpBit | ChargingBit,
        _ => UpBit,
    };

    // --- A save keeps whether it is up and raging ---

    /// <inheritdoc />
    internal override int? SavedHabit => Posture & ~ChargingBit;

    /// <inheritdoc />
    internal override void RestoreHabit(int saved)
    {
        SetUp((saved & UpBit) != 0);
        _raging = (saved & RagingBit) != 0;
        KeepNose();
    }
}
