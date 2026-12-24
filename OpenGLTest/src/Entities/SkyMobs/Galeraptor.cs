using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.SkyMobs;

/// <summary>
/// The galeraptor: the sky islands' dueling flyer (a <see cref="RiggedMob.Fly"/> kind, <see cref="Tuning"/>). Between
/// attacks it circles its target, watching it; one attack at a time, and only while it holds the turn
/// (<see cref="HasTurn"/>, which its manager hands to one raptor per target), it starts (<see cref="Begin"/>):
/// <list type="bullet">
/// <item>the <b>raking swoop</b>, its main attack: it rears and screeches (<see cref="RaptorPhase.SwoopTell"/>), folds
/// its wings with the line fixed and marked (<see cref="RaptorPhase.SwoopLock"/>, <see cref="SwoopPlan"/>), then flies
/// that line whatever its target does (<see cref="RaptorPhase.Rake"/>). The manager rakes the first chest in reach
/// (<see cref="CanRake"/>, <see cref="NoteRake"/>). A swoop that touched nobody ends on the ground in an
/// <b>opening</b> (<see cref="RaptorPhase.Grounded"/>); a blocked or parried one, or one flown into a wall, in a
/// longer one (<see cref="RaptorPhase.Stunned"/>);</item>
/// <item>the <b>feather volley</b> from mid range (<see cref="TryTakeVolley"/>);</item>
/// <item>the <b>wing gust</b> against a target close by, over a marked cone (<see cref="TryTakeGust"/>);</item>
/// <item>the <b>boulder drop</b>: a rock fetched from the ground, carried over the target and let go on a marked
/// spot (<see cref="TryTakeBoulderGrab"/>, <see cref="TryTakeBoulderRelease"/>).</item>
/// </list>
/// A swoop follows every other attack. Below a third of its pool it is <see cref="IsEnraged"/>: faster, with shorter
/// tells and rests. Everything it shows follows <see cref="Phase"/> and <see cref="Mark"/>, which a client's mirror
/// takes from the wire (<see cref="MirrorPhase"/>, <see cref="MirrorMark"/>). It never lifts a player. Main thread only.
/// </summary>
public sealed class Galeraptor : SkyMob
{
    /// <summary>The entity file name (<c>assets/data/entities/galeraptor.json</c>).</summary>
    public const string EntityName = "galeraptor";

    /// <summary>The swoop's tell: rearing up with a screech, then folding the wings by its <see cref="LockEvent"/>.</summary>
    public const string DiveClip = "dive";

    /// <summary>Timeline event on <see cref="DiveClip"/> at which the swoop's line is fixed.</summary>
    public const string LockEvent = "lock";

    /// <summary>The gait of the folded stoop and the rake along the line.</summary>
    public const string RakeClip = "rake";

    /// <summary>Played once as it comes down into an opening: the tumble and slide to a stop.</summary>
    public const string SkidClip = "skid";

    /// <summary>The gait of an opening: down on the ground, wings spread and heaving.</summary>
    public const string GroundedClip = "grounded";

    /// <summary>Played once as it beats back up off the ground.</summary>
    public const string TakeOffClip = "takeoff";

    /// <summary>The feather volley, thrown at its <see cref="ReleaseEvent"/>.</summary>
    public const string VolleyClip = "volley";

    /// <summary>Timeline event on <see cref="VolleyClip"/> at which the feathers leave.</summary>
    public const string ReleaseEvent = "release";

    /// <summary>The wing gust, blown at its <see cref="BlowEvent"/>.</summary>
    public const string GustClip = "gust";

    /// <summary>Timeline event on <see cref="GustClip"/> at which the gust pushes.</summary>
    public const string BlowEvent = "blow";

    /// <summary>The gait while it hauls a rock: hard beats over its back, the talons hanging to grip the load.</summary>
    public const string CarryClip = "carry";

    /// <inheritdoc />
    public override string AttackClip => DiveClip;

    /// <summary>How the galeraptor flies.</summary>
    public static readonly FlightTuning Tuning = new(
        GaleraptorConfig.CruiseSpeed, GaleraptorConfig.VerticalSpeed, GaleraptorConfig.Acceleration,
        GaleraptorConfig.HoverMinBlocks, GaleraptorConfig.HoverMaxBlocks, GaleraptorConfig.MinClearanceBlocks,
        GaleraptorConfig.BobBlocks, GaleraptorConfig.BobHz);

    // How far ahead round the ring the circling goal leads, in seconds of orbit
    private const float OrbitLeadSeconds = 0.8f;
    // A rush stopped with more than this much of its line left flew into a wall; with less it only set down
    private const float CrashSlackBlocks = 1f;
    // The tell or follow-through of a clip the model does not time
    private const float FallbackClipSeconds = 0.6f;

    private readonly float _orbitSign = Random.Shared.Next(2) == 0 ? 1f : -1f;
    private float _phaseSeconds;
    private float _rest = GaleraptorConfig.FirstAttackDelaySeconds;
    private float _volleyCooldown;
    private float _gustCooldown;
    private float _boulderCooldown;
    private bool _swoopDue = true;
    // Within a phase: whether its one moment (the release, the blow, the grab) has passed
    private bool _fired;
    private SwoopPlan _swoop;
    private float _traveled;
    private bool _rakeSpent;
    private bool _rakeLanded;
    private Vector3 _rockSpot;
    private bool _volleyReady;
    private bool _gustReady;
    private bool _boulderGrabbed;
    private bool _boulderReleased;

    public Galeraptor(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, GaleraptorConfig.CruiseSpeed, spawnIn, Tuning)
    {
    }

    /// <inheritdoc />
    protected override float NoticeRadiusBlocks => GaleraptorConfig.NoticeRadiusBlocks;

    /// <inheritdoc />
    protected override float BaseBodyHeight => GaleraptorConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => GaleraptorConfig.HalfExtent;

    // A flyer never walks: Locomote steers its flight instead, so these only fill the walker's slots
    /// <inheritdoc />
    protected override float WalkSpeed => GaleraptorConfig.CruiseSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    /// <summary>What it is doing: on a client's mirror, what the server's is (<see cref="MirrorPhase"/>).</summary>
    public RaptorPhase Phase { get; private set; }

    /// <summary>The ground its attack is about to strike, or null: a swoop's strip from the lock on, a gust's cone
    /// through its tell, the disc under a boulder from the aim until the rock is down.</summary>
    public RaptorMark? Mark { get; private set; }

    /// <summary>Whether it may start an attack: its manager lets one raptor per target attack at a time and makes the
    /// others wait further off. True until a manager says otherwise.</summary>
    public bool HasTurn { get; set; } = true;

    /// <summary>The target of the attack under way (fixed when it started), or null between attacks.</summary>
    public IMobTarget? Victim { get; private set; }

    /// <summary>Whether an attack, or the opening after one, is under way: what holds the turn.</summary>
    public bool IsEngaged => Phase != RaptorPhase.Hover;

    /// <summary>Whether it sits out an opening: down, in a blade's reach, attacking nobody.</summary>
    public bool IsOpen => Phase is RaptorPhase.Grounded or RaptorPhase.Stunned;

    /// <summary>Whether it is below <see cref="GaleraptorConfig.EnrageHealthShare"/> of its pool: faster and angrier.
    /// A pure function of its health, so a client's mirror agrees.</summary>
    public bool IsEnraged => !IsDead && Health <= MaxHealth * GaleraptorConfig.EnrageHealthShare;

    /// <summary>The line of the swoop under way (meaningful from <see cref="RaptorPhase.SwoopLock"/> to the end of the
    /// rake).</summary>
    public SwoopPlan Swoop => _swoop;

    /// <summary>The damage a rake deals in this galeraptor's zone.</summary>
    public int RakeDamage => InZone(GaleraptorConfig.RakeDamage);

    /// <summary>The damage one feather deals in this galeraptor's zone.</summary>
    public int VolleyDamage => InZone(GaleraptorConfig.VolleyDamage);

    /// <summary>The damage its boulder deals in this galeraptor's zone.</summary>
    public int BoulderDamage => InZone(GaleraptorConfig.BoulderDamage);

    /// <summary>How many feathers a volley throws now.</summary>
    public int VolleyFeathers => IsEnraged ? GaleraptorConfig.VolleyFeathersEnraged : GaleraptorConfig.VolleyFeathers;

    // A blow's damage in its zone: a flat step per tier, since armor takes a flat amount off every blow
    private int InZone(int damage) => damage + Tier * GaleraptorConfig.RakeDamagePerTier;

    /// <summary>Whether a galeraptor centered at <paramref name="center"/> rakes a player whose eye is at
    /// <paramref name="eye"/>: its chest within <see cref="GaleraptorConfig.RakeReach"/> in 3D.</summary>
    public static bool InRakeReach(Vector3 center, Vector3 eye) =>
        Vector3.DistanceSquared(center, ChestOf(eye)) <= GaleraptorConfig.RakeReach * GaleraptorConfig.RakeReach;

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with idle, fly, the dive tell with its
    /// lock event, the volley and gust with theirs, and the rake, skid, grounded, takeoff and carry clips.</summary>
    public static void ValidateContent(EntityType type)
    {
        const string kind = "Galeraptor";
        EntityContract.RequireFlyer(type, kind, DiveClip, LockEvent);
        EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, VolleyClip), ReleaseEvent);
        EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, GustClip), BlowEvent);
        foreach (var clip in new[] { RakeClip, SkidClip, GroundedClip, TakeOffClip, CarryClip })
            EntityContract.RequireClip(type, kind, clip);
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _rest = MathF.Max(0f, _rest - scaledDelta);
        _volleyCooldown = MathF.Max(0f, _volleyCooldown - scaledDelta);
        _gustCooldown = MathF.Max(0f, _gustCooldown - scaledDelta);
        _boulderCooldown = MathF.Max(0f, _boulderCooldown - scaledDelta);
    }

    // It watches the target it circles; through a committed move it faces the way that move goes
    /// <inheritdoc />
    protected override bool FacesTarget =>
        Phase is RaptorPhase.Hover or RaptorPhase.SwoopTell or RaptorPhase.Volley or RaptorPhase.TakeOff
            or RaptorPhase.BoulderCarry or RaptorPhase.BoulderAim or RaptorPhase.BoulderFall;

    // On the ground it lies level
    /// <inheritdoc />
    protected override bool LeansIntoFlight => !IsOpen;

    // The phases decide everything, in Locomote, which also runs with nobody to chase (a swoop finishes all the same)
    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target) => Vector3.Zero;

    /// <summary>One frame of whatever <see cref="Phase"/> it is in: its clocks, its transitions and its flight.</summary>
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (IsDying)
        {
            Mark = null;
            Fly(null, chasing: false, 1f, deltaTime, chunks);
            return;
        }

        if (Mark is { } mark) Mark = mark.After(deltaTime);
        _phaseSeconds -= deltaTime;
        switch (Phase)
        {
            case RaptorPhase.SwoopTell: TellSwoop(deltaTime, chunks); break;
            case RaptorPhase.SwoopLock: HoldLine(deltaTime, chunks); break;
            case RaptorPhase.Rake: FlyLine(deltaTime, chunks); break;
            case RaptorPhase.Grounded or RaptorPhase.Stunned: SitOut(deltaTime, chunks); break;
            case RaptorPhase.TakeOff: TakeOff(target, deltaTime, chunks); break;
            case RaptorPhase.Volley: Volley(deltaTime, chunks); break;
            case RaptorPhase.Gust: Gust(deltaTime, chunks); break;
            case RaptorPhase.BoulderFetch: FetchRock(deltaTime, chunks); break;
            case RaptorPhase.BoulderCarry: CarryRock(deltaTime, chunks); break;
            case RaptorPhase.BoulderAim: AimRock(deltaTime, chunks); break;
            case RaptorPhase.BoulderFall:
                Circle(target, wander, deltaTime, chunks);
                if (_phaseSeconds <= 0f) BoulderLanded();
                break;
            default:
                if (target != null && HasTurn && _rest <= 0f) ChooseAttack(target, chunks);
                Circle(target, wander, deltaTime, chunks);
                break;
        }
    }

    // ---- between attacks ---------------------------------------------------------------------------

    // Circles the target it watches (further off and higher while another raptor has the turn), or with nobody to
    // chase flies its wander goal or holds its hover over the floor
    private void Circle(IMobTarget? target, Vector3? wander, float deltaTime, ChunkManager chunks)
    {
        if (target == null)
        {
            Fly(wander, chasing: false, (wander == null ? 1f : MobConfig.MobWanderSpeedFactor) * MoveFactor, deltaTime,
                chunks);
            return;
        }

        var ring = HasTurn ? GaleraptorConfig.StandoffBlocks : GaleraptorConfig.WaitingStandoffBlocks;
        var onRing = MathF.Abs(Across(target.Eye) - ring) < MobConfig.MobFlightArriveBlocks;
        var pace = onRing ? GaleraptorConfig.OrbitRadiansPerSecond * ring / GaleraptorConfig.CruiseSpeed : 1f;
        Fly(OrbitGoal(target.Eye, ring), chasing: true, pace * Haste, deltaTime, chunks, faceGoal: false);
    }

    // The point a little further round the ring about a target's eye, at its hover height
    private Vector3 OrbitGoal(Vector3 eye, float ring)
    {
        var from = new Vector3(Position.X - eye.X, 0f, Position.Z - eye.Z);
        var outward = from.LengthSquared() > 0.01f ? Vector3.Normalize(from) : -Forward;
        var (sin, cos) = MathF.SinCos(_orbitSign * GaleraptorConfig.OrbitRadiansPerSecond * OrbitLeadSeconds);
        var turned = new Vector3(outward.X * cos - outward.Z * sin, 0f, outward.X * sin + outward.Z * cos);
        var lift = HoverHeight + (HasTurn ? 0f : GaleraptorConfig.WaitingLiftBlocks);
        return eye + turned * ring + new Vector3(0f, lift, 0f);
    }

    // Picks the next attack against a target in view: the gust when it stands close, else (a swoop behind it) a
    // boulder or a volley now and then, else the swoop
    private void ChooseAttack(IMobTarget target, ChunkManager chunks)
    {
        if (!SeesTarget(Position, target, chunks)) return;
        var across = Across(target.Eye);
        if (across <= GaleraptorConfig.GustTriggerBlocks && _gustCooldown <= 0f && Begin(RaptorAttack.Gust, target, chunks))
            return;
        if (!_swoopDue)
        {
            if (_boulderCooldown <= 0f && Random.Shared.NextSingle() < GaleraptorConfig.BoulderChance
                                       && Begin(RaptorAttack.Boulder, target, chunks))
                return;
            if (_volleyCooldown <= 0f && across is >= GaleraptorConfig.VolleyMinRangeBlocks and <= GaleraptorConfig.VolleyMaxRangeBlocks
                                      && Random.Shared.NextSingle() < GaleraptorConfig.VolleyChance
                                      && Begin(RaptorAttack.Volley, target, chunks))
                return;
        }
        Begin(RaptorAttack.Swoop, target, chunks);
    }

    /// <summary>
    /// Starts <paramref name="attack"/> against <paramref name="victim"/> now, whatever the cooldowns say (they are
    /// <see cref="ChooseAttack"/>'s to judge; a test or a viewer starts one directly). False, and nothing changes, when
    /// an attack is already under way, it is dying, or a boulder was asked for with no ground near to take one from.
    /// </summary>
    public bool Begin(RaptorAttack attack, IMobTarget victim, ChunkManager chunks)
    {
        if (IsEngaged || IsDying) return false;
        switch (attack)
        {
            case RaptorAttack.Swoop:
                Enter(RaptorPhase.SwoopTell, TellSeconds(DiveClip, LockEvent));
                break;
            case RaptorAttack.Volley:
                _volleyCooldown = GaleraptorConfig.VolleyCooldownSeconds;
                Enter(RaptorPhase.Volley, TellSeconds(VolleyClip, ReleaseEvent));
                break;
            case RaptorAttack.Gust:
                _gustCooldown = GaleraptorConfig.GustCooldownSeconds;
                var tell = TellSeconds(GustClip, BlowEvent);
                Enter(RaptorPhase.Gust, tell);
                var to = new Vector3(victim.Eye.X - Position.X, 0f, victim.Eye.Z - Position.Z);
                Mark = RaptorMark.Gust(new Vector3(Position.X, victim.Eye.Y - Camera.EyeHeight, Position.Z),
                    to.Length() > 0.5f ? Vector3.Normalize(to) : Forward, tell);
                break;
            default:
                if (!TryFindRock(victim, chunks, out _rockSpot)) return false;
                _boulderCooldown = GaleraptorConfig.BoulderCooldownSeconds;
                Enter(RaptorPhase.BoulderFetch, GaleraptorConfig.BoulderFetchMaxSeconds);
                break;
        }
        Victim = victim;
        return true;
    }

    // ---- the swoop and its opening ------------------------------------------------------------------

    // The tell: it rises a little as it rears, still turning with its target; at its end the line is fixed
    private void TellSwoop(float deltaTime, ChunkManager chunks)
    {
        if (Victim is not { IsDead: false } victim)
        {
            Settle(swooped: false);
            return;
        }
        Fly(Position + Vector3.UnitY, chasing: true, 0.5f, deltaTime, chunks, faceGoal: false);
        if (_phaseSeconds > 0f) return;

        _swoop = SwoopPlan.Aim(Position, victim.Eye, Forward, HalfExtents, chunks);
        _traveled = 0f;
        _rakeSpent = false;
        _rakeLanded = false;
        var hold = IsEnraged ? GaleraptorConfig.SwoopLockEnragedSeconds : GaleraptorConfig.SwoopLockSeconds;
        Enter(RaptorPhase.SwoopLock, hold);
        Mark = _swoop.Mark(hold + _swoop.Length / SwoopSpeed);
    }

    // Wings folded over the fixed line, hanging where it is
    private void HoldLine(float deltaTime, ChunkManager chunks)
    {
        Rush(Vector3.Zero, deltaTime, chunks);
        FaceYaw(YawOf(_swoop.Forward), deltaTime);
        if (_phaseSeconds <= 0f) Enter(RaptorPhase.Rake, 0f, keepMark: true);
    }

    // The rush along the line: nothing its target does bends it. A wall in the way drops it stunned; at the line's
    // end a swoop that raked somebody climbs away and one that touched nobody skids into its opening
    private void FlyLine(float deltaTime, ChunkManager chunks)
    {
        var speed = SwoopSpeed;
        var stopped = Rush(_swoop.DirectionAt(_traveled) * speed, deltaTime, chunks);
        _traveled += speed * deltaTime;
        var left = _swoop.Length - _traveled;
        if (stopped && left > CrashSlackBlocks)
        {
            Stagger();
            return;
        }
        if (left > 0f && !stopped) return;

        if (_rakeLanded)
        {
            Settle(swooped: true, GaleraptorConfig.RestAfterHitSeconds);
            return;
        }
        SetVelocity(_swoop.Forward * GaleraptorConfig.SkidSpeed);
        Enter(RaptorPhase.Grounded, GaleraptorConfig.OpeningSeconds * OpeningFactor);
    }

    /// <summary>Whether its rush can still rake somebody: flying its line, having touched nobody yet.</summary>
    public bool CanRake => Phase == RaptorPhase.Rake && !_rakeSpent;

    /// <summary>Its rake reached a target (once per swoop): one that <paramref name="landed"/> lets it fly on and climb
    /// away; one that was turned (a block, a parry) knocks it out of the air, stunned.</summary>
    public void NoteRake(bool landed)
    {
        if (!CanRake) return;
        _rakeSpent = true;
        if (landed) _rakeLanded = true;
        else Stagger();
    }

    // Knocked out of its rush: thrown back a little and down, dazed
    private void Stagger()
    {
        SetVelocity(-_swoop.Forward * GaleraptorConfig.SkidSpeed * 0.5f);
        Enter(RaptorPhase.Stunned, GaleraptorConfig.StunSeconds * OpeningFactor);
    }

    // An opening: it lies where it came down (or, with no ground near under it, hangs winded in the air) until it
    // has its breath back
    private void SitOut(float deltaTime, ChunkManager chunks)
    {
        var grounded = FlightSteering.GroundBelow(chunks, Position, Position.Y - BodyHalfHeight,
            GaleraptorConfig.GroundedProbeBlocks, fluidIsFloor: false) != null;
        if (grounded) Walk(Vector3.Zero, null, 0f, 0f, 0f, deltaTime, chunks);
        else Rush(Vector3.Zero, deltaTime, chunks);
        if (_phaseSeconds <= 0f) Enter(RaptorPhase.TakeOff, ClipSeconds(TakeOffClip));
    }

    // Back into the air; somebody still close as it rises may get the gust at once
    private void TakeOff(IMobTarget? target, float deltaTime, ChunkManager chunks)
    {
        if (target == null) Fly(null, chasing: false, Haste, deltaTime, chunks);
        else Fly(OrbitGoal(target.Eye, GaleraptorConfig.StandoffBlocks), chasing: true, Haste, deltaTime, chunks, faceGoal: false);
        if (_phaseSeconds > 0f) return;

        Settle(swooped: true);
        if (target != null && HasTurn && _gustCooldown <= 0f && Across(target.Eye) <= GaleraptorConfig.GustTriggerBlocks
            && Random.Shared.NextSingle() < GaleraptorConfig.GustChance)
            Begin(RaptorAttack.Gust, target, chunks);
    }

    // ---- the volley and the gust --------------------------------------------------------------------

    // Hangs where it is through the tell, throws at the release, then follows through
    private void Volley(float deltaTime, ChunkManager chunks)
    {
        Fly(Position, chasing: true, 0.3f, deltaTime, chunks, faceGoal: false);
        if (_phaseSeconds > 0f) return;
        if (_fired)
        {
            Settle(swooped: false);
            return;
        }
        _fired = true;
        _volleyReady = Victim is { IsDead: false };
        _phaseSeconds = FollowThroughSeconds(VolleyClip, ReleaseEvent);
    }

    /// <summary>True once per volley, at its release: the feathers leave <paramref name="origin"/> toward
    /// <paramref name="aim"/>, its target's chest as it is now.</summary>
    public bool TryTakeVolley(out Vector3 origin, out Vector3 aim)
    {
        origin = EyePoint + Forward * BodyHalfWidth;
        aim = Victim == null ? origin + Forward : ChestOf(Victim.Eye);
        var ready = _volleyReady && Victim != null;
        _volleyReady = false;
        return ready;
    }

    // Drops low over the cone's apex, facing down the cone it marked, and blows at the clip's blow
    private void Gust(float deltaTime, ChunkManager chunks)
    {
        if (Mark is { } cone)
        {
            var low = cone.Origin + new Vector3(0f, GaleraptorConfig.GustHoverBlocks + BodyHalfHeight, 0f);
            Fly(low, chasing: true, Haste, deltaTime, chunks, faceGoal: false);
            FaceYaw(YawOf(cone.Forward), deltaTime);
        }
        else
        {
            Fly(Position, chasing: true, 0.3f, deltaTime, chunks, faceGoal: false);
        }
        if (_phaseSeconds > 0f) return;
        if (_fired)
        {
            Settle(swooped: false);
            return;
        }
        _fired = true;
        _gustReady = Mark != null;
        _phaseSeconds = FollowThroughSeconds(GustClip, BlowEvent);
    }

    /// <summary>True once per gust, at its blow: everyone in <paramref name="cone"/>, the cone that was marked, is
    /// pushed.</summary>
    public bool TryTakeGust(out RaptorMark cone)
    {
        cone = Mark ?? default;
        var ready = _gustReady && Mark != null;
        _gustReady = false;
        if (ready) Mark = null;
        return ready;
    }

    // ---- the boulder --------------------------------------------------------------------------------

    /// <summary>Whether a rock hangs in its talons: fetched, not yet let go.</summary>
    public bool HoldsBoulder => !IsDying && Phase is RaptorPhase.BoulderCarry or RaptorPhase.BoulderAim;

    /// <summary>Where the rock it holds hangs: under its body, in the talons.</summary>
    public Vector3 RockPoint => Position - new Vector3(0f, GaleraptorConfig.BoulderHangBlocks, 0f);

    // Ground to take a rock from: under itself, else beside its target on its own side
    private bool TryFindRock(IMobTarget victim, ChunkManager chunks, out Vector3 spot)
    {
        var feet = victim.Eye - new Vector3(0f, Camera.EyeHeight, 0f);
        var from = new Vector3(Position.X - feet.X, 0f, Position.Z - feet.Z);
        var beside = from.LengthSquared() > 0.01f ? Vector3.Normalize(from) : -Forward;
        Span<Vector3> columns =
        [
            Position,
            feet + beside * GaleraptorConfig.BoulderFetchRadiusBlocks * 0.5f + new Vector3(0f, GaleraptorConfig.Height, 0f),
        ];
        foreach (var column in columns)
        {
            if (new Vector3(column.X - feet.X, 0f, column.Z - feet.Z).Length() > GaleraptorConfig.BoulderFetchRadiusBlocks)
                continue;
            if (FlightSteering.GroundBelow(chunks, column, column.Y, MobConfig.MobFlightGroundProbeBlocks,
                    fluidIsFloor: false) is not { } depth)
                continue;
            spot = new Vector3(column.X, column.Y - depth, column.Z);
            return true;
        }
        spot = default;
        return false;
    }

    // Down to the ground it picked; there it takes a moment to get its talons round a rock
    private void FetchRock(float deltaTime, ChunkManager chunks)
    {
        var grab = _rockSpot + new Vector3(0f, BodyHalfHeight + GaleraptorConfig.MinClearanceBlocks, 0f);
        Fly(grab, chasing: true, Haste, deltaTime, chunks);
        if (!_fired)
        {
            if (Vector3.Distance(Position, grab) <= MobConfig.MobFlightArriveBlocks)
            {
                _fired = true;
                _phaseSeconds = GaleraptorConfig.BoulderGrabSeconds;
            }
            else if (_phaseSeconds <= 0f)
            {
                Settle(swooped: false);
            }
            return;
        }
        if (_phaseSeconds > 0f) return;
        _boulderGrabbed = true;
        Enter(RaptorPhase.BoulderCarry, GaleraptorConfig.BoulderCarryMaxSeconds);
    }

    /// <summary>True once per boulder, when the rock is in its talons: its manager makes the rock, which hangs at
    /// <see cref="RockPoint"/> while <see cref="HoldsBoulder"/>.</summary>
    public bool TryTakeBoulderGrab()
    {
        var grabbed = _boulderGrabbed;
        _boulderGrabbed = false;
        return grabbed;
    }

    // Hauls the rock up over its target; once over it (or out of patience) it marks the ground under the target
    private void CarryRock(float deltaTime, ChunkManager chunks)
    {
        if (Victim is not { IsDead: false } victim)
        {
            Settle(swooped: false);
            return;
        }
        var over = victim.Eye + new Vector3(0f, GaleraptorConfig.BoulderDropHeightBlocks, 0f);
        Fly(over, chasing: true, GaleraptorConfig.BoulderCarrySpeedFactor * Haste, deltaTime, chunks);
        var above = Across(victim.Eye) <= GaleraptorConfig.BoulderOverTargetBlocks
                    && over.Y - Position.Y <= MobConfig.MobFlightArriveBlocks;
        if (!above && _phaseSeconds > 0f) return;

        var feetY = victim.Eye.Y - Camera.EyeHeight;
        var ground = FlightSteering.GroundBelow(chunks, victim.Eye, feetY + 0.5f, MobConfig.MobFlightGroundProbeBlocks,
            fluidIsFloor: false) is { } depth
            ? feetY + 0.5f - depth
            : feetY;
        var spot = new Vector3(victim.Eye.X, ground, victim.Eye.Z);
        var fall = MathF.Sqrt(2f * MathF.Max(0f, RockPoint.Y - ground) / ThrownProjectile.Gravity);
        Enter(RaptorPhase.BoulderAim, GaleraptorConfig.BoulderAimSeconds);
        Mark = RaptorMark.Boulder(spot, GaleraptorConfig.BoulderAimSeconds + fall);
    }

    // Holds the rock over the marked spot, then lets go
    private void AimRock(float deltaTime, ChunkManager chunks)
    {
        if (Mark is { } spot)
        {
            var over = spot.Origin + new Vector3(0f, Camera.EyeHeight + GaleraptorConfig.BoulderDropHeightBlocks, 0f);
            Fly(over, chasing: true, Haste, deltaTime, chunks);
        }
        if (_phaseSeconds > 0f) return;
        _boulderReleased = true;
        Enter(RaptorPhase.BoulderFall, GaleraptorConfig.BoulderFallMaxSeconds, keepMark: true);
    }

    /// <summary>True once per boulder, when the talons open: the rock falls from where it hangs.</summary>
    public bool TryTakeBoulderRelease()
    {
        var released = _boulderReleased;
        _boulderReleased = false;
        return released;
    }

    /// <summary>Its rock came down (or was lost on the way): the mark goes and it is free for its next attack.</summary>
    public void BoulderLanded()
    {
        if (Phase != RaptorPhase.BoulderFall) return;
        Settle(swooped: false);
    }

    // ---- phases, clips and the mirror ---------------------------------------------------------------

    // Back to circling after an attack, resting before the next
    private void Settle(bool swooped, float rest = GaleraptorConfig.RestSeconds)
    {
        _swoopDue = !swooped;
        _rest = rest * (IsEnraged ? GaleraptorConfig.EnrageRestFactor : 1f);
        Victim = null;
        Enter(RaptorPhase.Hover, 0f);
    }

    private void Enter(RaptorPhase phase, float seconds, bool keepMark = false)
    {
        Phase = phase;
        _phaseSeconds = seconds;
        _fired = false;
        if (!keepMark) Mark = null;
        ShowPhase(phase);
    }

    // The clips a phase shows, here and on a client's mirror alike
    private void ShowPhase(RaptorPhase phase)
    {
        var (idle, moving) = phase switch
        {
            RaptorPhase.SwoopTell or RaptorPhase.SwoopLock or RaptorPhase.Rake => (RakeClip, RakeClip),
            RaptorPhase.Grounded or RaptorPhase.Stunned => (GroundedClip, GroundedClip),
            RaptorPhase.BoulderCarry or RaptorPhase.BoulderAim => (CarryClip, CarryClip),
            _ => (EntityAnimator.IdleClip, MoveClip),
        };
        Animation.SetGait(idle, moving, Animation.WalkReferenceSpeed);
        switch (phase)
        {
            case RaptorPhase.SwoopTell: Animation.Play(DiveClip, TellStretch); break;
            case RaptorPhase.Volley: Animation.Play(VolleyClip, TellStretch); break;
            case RaptorPhase.Gust: Animation.Play(GustClip, TellStretch); break;
            case RaptorPhase.Grounded or RaptorPhase.Stunned: Animation.Play(SkidClip); break;
            case RaptorPhase.TakeOff: Animation.Play(TakeOffClip); break;
            case RaptorPhase.Rake: Animation.CutAction(); break;
        }
    }

    /// <summary>The entity item field a server sends: its <see cref="Phase"/>.</summary>
    public ushort PackNet() => (ushort)Phase;

    /// <summary>A client's mirror takes the server's phase from a snapshot's item field; a change shows that phase's
    /// clips. A value this build does not know reads as circling.</summary>
    public void MirrorPhase(ushort packed)
    {
        var phase = Enum.IsDefined((RaptorPhase)packed) && packed <= byte.MaxValue ? (RaptorPhase)packed : RaptorPhase.Hover;
        if (phase == Phase || IsDying) return;
        Phase = phase;
        ShowPhase(phase);
    }

    /// <summary>A client's mirror takes the server's mark from a snapshot (null: it lists none).</summary>
    public void MirrorMark(RaptorMark? mark) => Mark = mark;

    /// <inheritdoc />
    /// <remarks>Its mark fills on between snapshots.</remarks>
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        if (Mark is { } mark) Mark = IsDying ? null : mark.After(deltaTime);
    }

    // ---- small rules --------------------------------------------------------------------------------

    private float Across(Vector3 eye) => new Vector2(eye.X - Position.X, eye.Z - Position.Z).Length();

    // How fast it flies now: an enraged one faster, a slowed one slower
    private float Haste => (IsEnraged ? GaleraptorConfig.EnrageSpeedFactor : 1f) * MoveFactor;

    private float SwoopSpeed => GaleraptorConfig.SwoopSpeed * Haste;

    private float OpeningFactor => IsEnraged ? GaleraptorConfig.EnrageOpeningFactor : 1f;

    // A calm raptor's tells play stretched; an enraged one's as authored
    private float TellStretch => IsEnraged ? 1f : GaleraptorConfig.CalmTellStretch;

    // The seconds a clip's tell takes now: up to its event, stretched as the clip is played
    private float TellSeconds(string clip, string eventName) => EventSeconds(clip, eventName) * TellStretch;

    // What is left of a clip after its event
    private float FollowThroughSeconds(string clip, string eventName) =>
        MathF.Max(0f, ClipSeconds(clip) - EventSeconds(clip, eventName));

    private float ClipSeconds(string clip) => Animation.Find(clip)?.Length ?? FallbackClipSeconds;

    private float EventSeconds(string clip, string eventName)
    {
        if (Animation.Find(clip) is not { } found) return FallbackClipSeconds;
        foreach (var e in found.Events)
            if (string.Equals(e.Name, eventName, StringComparison.OrdinalIgnoreCase))
                return e.Time;
        return found.Length;
    }
}
