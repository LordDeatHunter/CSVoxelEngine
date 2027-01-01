using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Config;
using VoxelEngine.Entities.Sandworms.Moves;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>What the head's contact does to a target it overlaps.</summary>
public enum SandwormContact
{
    None,

    /// <summary>The breaching and airborne head: heavy damage and an upward launch.</summary>
    Chomp,

    /// <summary>The surface dash: lighter, from any exposed segment.</summary>
    Slide,
}

/// <summary>
/// What the brain reads each frame: where the <see cref="Head"/> is, the nearest non-immune
/// <see cref="Target"/>'s position (null for none), the sand surface height under the head
/// (<see cref="GroundY"/>) and whether that surface is sand or sandstone (<see cref="OnSand"/>; a dash ends
/// when it runs out). <see cref="Tail"/> is the tail segment's center, which a tail slam measures its reach from.
/// </summary>
public readonly record struct SandwormSenses(Vector3 Head, Vector3? Target, float GroundY, bool OnSand,
    Vector3 TargetVelocity = default, Vector3 Tail = default);

/// <summary>
/// The sandworm's behavior as a pure state machine (plans/SANDWORM.md): thump, dig toward the target under
/// the sand, breach under it, fly, then either dive and dig again or slide and dash, and retreat when nobody
/// is left. From a dig it may start one of its set pieces (<see cref="SandwormMove"/>, one class each under
/// <c>Moves/</c>), the one it did longest ago first, and every so often it stands (<see cref="StandMove"/>). The hunt has a
/// beat: a few blows in a row, then a wide circle to breathe (<see cref="SandwormStandConfig.PressureMoves"/>), and a hush
/// over the marked spot before every breach. But for the stand it never idles while it has somebody to hunt: two pieces that
/// keep the head in place always have <see cref="SandwormConfig.RoamBetweenStandsSeconds"/> of travel between them, a breach
/// leaps as hard as its depth asks, and a worm that lost its target prowls round where it last was until it gives up.
/// <see cref="Enraged"/> (set by the manager from its health) a dive breaches again at once at the target and the dash
/// turns faster (PR-10). It owns only the head's motion (<see cref="Velocity"/> and <see cref="Heading"/>) and the signals
/// the world reads (telegraph, shake, contact); the manager moves the head by the velocity and the chain
/// follows it. GL-free and deterministic given its roll source.
/// </summary>
public sealed class SandwormBrain
{
    private readonly Func<float> _roll;
    private bool _planned;
    private bool _slidePlanned;
    private bool _lastWasSlide;
    private float _idleSeconds;
    private Vector3? _lastSeen;
    private int _chainLeft = SandwormConfig.EnragedChainBreaches;
    private Vector3? _diveImpact;

    // The blows since the last breather, and the seconds of the one it takes now
    private int _pressed;
    private float _breather;
    private float _hush;

    private readonly TailSlamMove _slam = new();
    private readonly StandMove _stand;
    private readonly EncircleMove _encircle = new();
    private readonly CoilMove _coil = new();
    private readonly CallMove _call = new();
    private readonly LeapMove _leap = new();
    private readonly QuicksandMove _quicksand = new();
    private readonly SpitMove _spit = new();
    private readonly RidgeMove _ridge = new();
    // Every set piece in the order a dig tries them: the slam, which only a body just come to rest can do, the stand, then
    // the others, the one used last at the end
    private readonly List<SandwormMove> _moves;
    private SandwormMove? _move;
    // Seconds since the last piece that kept the head in place
    private float _roamSeconds = SandwormConfig.RoamBetweenStandsSeconds;

    private bool _hunted;
    // The move the next dig starts with whatever its range and cooldown, if any
    private SandwormPhase? _ordered;

    /// <summary>Whether the worm is enraged (set by the manager under <see cref="SandwormConfig.EnrageShare"/>). The moment
    /// it becomes so in the middle of a hunt it rears up and roars (<see cref="SandwormPhase.Call"/>).</summary>
    public bool Enraged
    {
        get;
        set
        {
            if (value && !field && _hunted) Order(SandwormPhase.Call);
            field = value;
        }
    }

    /// <summary>Whether giant scarabs may answer its call now (set by the manager: hardly any of the last brood
    /// left).</summary>
    public bool CanCall { get; set; }

    /// <summary>How furious the worm is, 0 (full health) to 1 (none left), set by its manager each frame: its dig, air and
    /// dash speeds, its dash turn and its spit and ridge cooldowns move from calm toward furious with it
    /// (CB-9).</summary>
    public float Aggression { get; set; }

    /// <summary>A value that moves from <paramref name="calm"/> toward <paramref name="furious"/> with
    /// <see cref="Aggression"/>.</summary>
    public float Furious(float calm, float furious) => MathUtils.Lerp(calm, furious, MathUtils.Clamp01(Aggression));

    /// <summary>The ridge running now, or null.</summary>
    public SandRidge? Ridge => _ridge.Ridge;

    /// <summary>The closing ring running now, or null.</summary>
    public SandRing? Ring => _encircle.Ring;

    /// <summary>The sand points marked this step for an eruption to come: a ridge's front, a ring as it starts, a tail
    /// slam's point as the tail rises (cleared every update).</summary>
    public IReadOnlyList<Vector3> SandMarks => Marks;

    /// <summary>The sand points that erupted this step: a ridge's, a ring's, a tail slam's (cleared every update).</summary>
    public IReadOnlyList<Vector3> SandBursts => Bursts;

    /// <summary>What the points of <see cref="SandBursts"/> do to whoever stands by one; null when nothing erupts, or when
    /// the blow is billed another way (a tail slam's, <see cref="TakeTailSlam"/>).</summary>
    public SandEruption? Eruption { get; internal set; }

    /// <summary>Whether a set piece that keeps the head about where it is runs now.</summary>
    internal bool StandsStill => _move is { Stands: true };

    /// <summary>What <see cref="SandMarks"/> reads, for the moves to fill.</summary>
    internal List<Vector3> Marks { get; } = [];

    /// <summary>What <see cref="SandBursts"/> reads, for the moves to fill.</summary>
    internal List<Vector3> Bursts { get; } = [];

    /// <summary>Where a target at <paramref name="target"/> running at <paramref name="velocity"/> will be in
    /// <paramref name="seconds"/> (on the ground plane).</summary>
    public static Vector3 Lead(Vector3 target, Vector3 velocity, float seconds) =>
        target + new Vector3(velocity.X, 0f, velocity.Z) * MathF.Max(0f, seconds);

    /// <summary>The sand blasts due this frame (spit phase); the manager lobs them. Resets the count.</summary>
    public int TakeSpit() => _spit.Take();

    /// <summary>Where the tail came down this frame, once; the manager bills the slam.</summary>
    public bool TakeTailSlam(out Vector3 point) => _slam.TryTake(out point);

    /// <summary>Whether the scarabs it called come out this frame, once a call, from the mounds round
    /// <see cref="SurfacePoint"/> (<see cref="ScarabMounds"/>).</summary>
    public bool TakeCall() => _call.TryTake();

    /// <summary>Moves the venom the standing worm let go this frame to <paramref name="into"/>.</summary>
    public void TakeVenom(List<VenomShot> into) => _stand.TakeVenom(into);

    /// <summary>Moves the ground points the standing worm retched a scarab at this frame to <paramref name="into"/>.</summary>
    public void TakeBrood(List<Vector3> into) => _stand.TakeBrood(into);

    /// <summary>Whether the standing worm came down along its strip this frame, once: from <see cref="SurfacePoint"/> along
    /// <see cref="SurfaceYaw"/>.</summary>
    public bool TakeBow() => _stand.TryTakeBow();

    /// <summary>The worm lost <paramref name="share"/> of its whole health since the last step.</summary>
    public void NoteHurt(float share) => _stand.NoteHurt(share);

    /// <summary>Moves the ground points it heaved a glob of quicksand at this frame to <paramref name="into"/>.</summary>
    public void TakeGlobs(List<Vector3> into) => _quicksand.Take(into);

    /// <summary>Where a dive went back under the sand this frame, once; the manager sends the shockwave out.</summary>
    public bool TakeDiveImpact(out Vector3 point)
    {
        point = _diveImpact ?? default;
        if (_diveImpact == null) return false;
        _diveImpact = null;
        return true;
    }

    /// <param name="heading">Initial yaw in radians (see <see cref="Heading"/>).</param>
    /// <param name="roll">A uniform 0..1 source for the dive-or-slide pick.</param>
    public SandwormBrain(float heading, Func<float> roll)
    {
        Heading = heading;
        _roll = roll;
        _stand = new StandMove(roll);
        _moves = [_slam, _stand, _encircle, _coil, _call, _leap, _quicksand, _spit, _ridge];
    }

    /// <summary>The next uniform 0..1 roll.</summary>
    internal float Roll() => _roll();

    /// <summary>The current phase.</summary>
    public SandwormPhase Phase { get; private set; } = SandwormPhase.Thump;

    /// <summary>Seconds spent in the current phase.</summary>
    public float PhaseSeconds { get; private set; }

    /// <summary>The head's velocity this frame; the manager adds it to the head position.</summary>
    public Vector3 Velocity { get; internal set; }

    /// <summary>The head's yaw in radians: it faces and travels along (sin, cos) = (X, Z).</summary>
    public float Heading { get; internal set; }

    /// <summary>The point the worm has locked to surface at (valid while <see cref="HasLockedPoint"/>).</summary>
    public Vector3 LockedPoint { get; private set; }

    /// <summary>True from the moment the dig locks its surfacing point until the next breach or dig restart.</summary>
    public bool HasLockedPoint { get; private set; }

    /// <summary>How close the worm is to surfacing, 0..1, for the sand telegraph: 0 far or not digging, 1 about to breach.</summary>
    public float Telegraph { get; internal set; }

    /// <summary>The earthquake strength, 0..1, while digging or circling; 0 otherwise.</summary>
    public float Shake { get; internal set; }

    /// <summary>Where the worm is heading to surface: the locked point once locked, else the target spot on the
    /// sand; the sand puffs gather there. While a set piece runs, the ground point it is laid out from: a ridge's start, a
    /// tail slam's target, a ring's center.</summary>
    public Vector3 SurfacePoint { get; private set; }

    /// <summary>The yaw a set piece is laid out by (radians, like <see cref="Heading"/>): a ridge's line, a ring's
    /// gap.</summary>
    public float SurfaceYaw { get; private set; }

    /// <summary>The far ground point a standing worm aims at (<see cref="SandwormPhase.Lob"/>), its root being the
    /// <see cref="SurfacePoint"/>; a client is sent it beside that.</summary>
    public Vector3 AimPoint { get; internal set; }

    /// <summary>True once the worm has sunk away after retreating and should be removed.</summary>
    public bool IsFinished { get; private set; }

    /// <summary>The plan made at the apex (true a slide, false a dive); meaningful once <see cref="HasPlan"/>.</summary>
    public bool PlansSlide => _slidePlanned;

    /// <summary>True in the air once the apex pick has been made.</summary>
    public bool HasPlan => _planned;

    /// <summary>What the head's contact does now; the manager still checks the overlap and a cooldown.</summary>
    public SandwormContact Contact => Phase switch
    {
        SandwormPhase.Breach or SandwormPhase.Air => SandwormContact.Chomp,
        SandwormPhase.Leap when PhaseSeconds >= SandwormConfig.LeapWindupSeconds => SandwormContact.Chomp,
        SandwormPhase.Dash => SandwormContact.Slide,
        SandwormPhase.Coil when PhaseSeconds >= SandwormConfig.CoilGraceSeconds => SandwormContact.Slide,
        _ => SandwormContact.None,
    };

    /// <summary>The chance of picking a slide at the apex, given whether the previous pick was one: the repeat is made less likely.</summary>
    public static float SlideChanceAfter(bool lastWasSlide) =>
        lastWasSlide
            ? SandwormConfig.SlideChance * SandwormConfig.RepeatPickFactor
            : 1f - (1f - SandwormConfig.SlideChance) * SandwormConfig.RepeatPickFactor;

    /// <summary>Advances the brain by <paramref name="dt"/> seconds.</summary>
    public void Update(float dt, in SandwormSenses senses)
    {
        PhaseSeconds += dt;
        foreach (var move in _moves) move.Cool(dt);
        _roamSeconds = StandsStill ? 0f : _roamSeconds + dt;
        if (senses.Target is { } seen) _lastSeen = seen;
        Marks.Clear();
        Bursts.Clear();
        Eruption = null;
        Telegraph = 0f;
        Shake = 0f;
        if (_move != null)
        {
            if (!_move.Step(this, dt, senses)) return;
            var over = _move;
            EnterDig();
            if (over != _stand) NotePressure();
            // Nothing leads on past a stand that is due
            if (!_stand.IsReady) over.After(this, senses);
            return;
        }
        _hunted |= Phase != SandwormPhase.Thump;
        switch (Phase)
        {
            case SandwormPhase.Thump: UpdateThump(); break;
            case SandwormPhase.Dig: UpdateDig(dt, senses); break;
            case SandwormPhase.Breach: UpdateBreach(dt, senses); break;
            case SandwormPhase.Air: UpdateAir(dt, senses); break;
            case SandwormPhase.Dash: UpdateDash(dt, senses); break;
            case SandwormPhase.Retreat: UpdateRetreat(senses); break;
        }
    }

    /// <summary>Skips the summon's thump and starts hunting at once (a worm restored from a save).</summary>
    public void SkipThump()
    {
        if (Phase == SandwormPhase.Thump) EnterDig();
    }

    /// <summary>Closes a ring on <paramref name="center"/> (ground level) at once, its gap facing
    /// <paramref name="gapYaw"/>, as the end of a circle does (a test seam: a test world has no desert to fight in).</summary>
    internal void StartRing(Vector3 center, float gapYaw)
    {
        _move = _encircle;
        _encircle.StartRing(this, center, gapYaw);
    }

    /// <summary>Gives the hunt up: the worm sinks away and finishes (no target left to hunt).</summary>
    public void BeginRetreat()
    {
        if (Phase == SandwormPhase.Retreat) return;
        HasLockedPoint = false;
        _move = null;
        Enter(SandwormPhase.Retreat);
    }

    /// <summary>Starts <paramref name="phase"/>'s clock.</summary>
    internal void Enter(SandwormPhase phase)
    {
        Phase = phase;
        PhaseSeconds = 0f;
    }

    /// <summary>Sets the ground point and the yaw a move is laid out from, which a client is sent
    /// (<see cref="SurfacePoint"/>, <see cref="SurfaceYaw"/>).</summary>
    internal void MarkSurface(Vector3 point, float yaw)
    {
        SurfacePoint = point;
        SurfaceYaw = yaw;
    }

    /// <summary>The body went back under the sand at <paramref name="point"/> with a dive's shockwave.</summary>
    internal void NoteDive(Vector3 point) => _diveImpact = point;

    /// <summary>The body just came to rest on the sand: the dig that starts may begin with a tail slam.</summary>
    internal void PrimeSlam() => _slam.Prime();

    /// <summary>Takes the head <paramref name="share"/> of the way to <paramref name="goal"/>, wherever the sand is.</summary>
    internal void DriveHead(in SandwormSenses senses, Vector3 goal, float share, float dt) =>
        Velocity = dt <= 0f ? Vector3.Zero : (goal - senses.Head) * (share / dt);

    /// <summary>Swims under the sand along the unit ground direction <paramref name="direction"/> at
    /// <paramref name="speed"/>, the head <paramref name="height"/> blocks over the sand (under it by default).</summary>
    internal void Swim(in SandwormSenses senses, Vector3 direction, float speed, float dt,
        float height = -SandwormConfig.BurrowDepthBlocks)
    {
        if (direction.LengthSquared() > 1e-6f) Heading = MathF.Atan2(direction.X, direction.Z);
        Velocity = new Vector3(direction.X * speed,
            EaseVertical(senses.Head.Y, senses.GroundY + height, dt), direction.Z * speed);
    }

    /// <summary>Swims under the sand toward <paramref name="goal"/> at <paramref name="speed"/>, never past it.</summary>
    internal void SwimTo(in SandwormSenses senses, Vector3 goal, float speed, float dt,
        float height = -SandwormConfig.BurrowDepthBlocks)
    {
        var to = Horizontal(goal - senses.Head);
        var distance = to.Length();
        Swim(senses, distance > 1e-4f ? to / distance : Vector3.Zero, MathF.Min(speed, distance / MathF.Max(dt, 1e-4f)), dt,
            height);
    }

    /// <summary>Keeps the head where it is under the sand.</summary>
    internal void HoldUnder(in SandwormSenses senses, float dt) => Swim(senses, Vector3.Zero, 0f, dt);

    /// <summary>Holds the head <paramref name="height"/> blocks over the sand, facing the target.</summary>
    internal void HoldOver(in SandwormSenses senses, float height, float dt, float rate = SandwormConfig.VerticalEaseRate)
    {
        Velocity = new Vector3(0f, EaseVertical(senses.Head.Y, senses.GroundY + height, dt, rate), 0f);
        if (senses.Target is not { } target) return;
        var toTarget = Horizontal(target - senses.Head);
        if (toTarget.LengthSquared() > 1e-6f) Heading = MathF.Atan2(toTarget.X, toTarget.Z);
    }

    /// <summary>The yaw from <paramref name="center"/> out to <paramref name="head"/>; the heading when it is right
    /// over it.</summary>
    internal float YawRound(Vector3 center, Vector3 head)
    {
        var away = Horizontal(head - center);
        return away.LengthSquared() > 1e-6f ? MathF.Atan2(away.X, away.Z) : Heading;
    }

    // One more blow of the string; after the last of it the worm takes a breath
    private void NotePressure()
    {
        if (++_pressed < (Enraged ? SandwormStandConfig.PressureMovesEnraged : SandwormStandConfig.PressureMoves)) return;
        _pressed = 0;
        _breather = Enraged ? SandwormStandConfig.BreatherEnragedSeconds : SandwormStandConfig.BreatherSeconds;
    }

    private void EnterDig()
    {
        HasLockedPoint = false;
        _hush = 0f;
        _idleSeconds = 0f;
        _move = null;
        foreach (var move in _moves) move.Arm();
        Enter(SandwormPhase.Dig);
    }

    private void UpdateThump()
    {
        Velocity = Vector3.Zero;
        if (PhaseSeconds >= SandwormConfig.ThumpSeconds) EnterDig();
    }

    private void UpdateDig(float dt, in SandwormSenses senses)
    {
        if (senses.Target is not { } target)
        {
            Prowl(dt, senses);
            return;
        }

        _idleSeconds = 0f;
        var targetDistance = Horizontal(target - senses.Head).Length();
        if (!HasLockedPoint && PickMove(senses, target, targetDistance) is { } move)
        {
            _move = move;
            Velocity = Vector3.Zero;
            move.Begin(this, senses, target);
            return;
        }
        if (!HasLockedPoint && _breather > 0f)
        {
            _breather -= dt;
            Shake = 1f - MathUtils.Clamp01(targetDistance / SandwormConfig.ShakeRangeBlocks);
            SwimRound(senses, target, SandwormStandConfig.BreatherRadius, Furious(SandwormConfig.DigSpeed, SandwormConfig.DigSpeedMax), dt);
            return;
        }
        // Until the last few blocks it digs toward where the target is going, re-aimed every frame; only then does it
        // lock the breach point, just ahead of a running target
        var digSpeed = Furious(SandwormConfig.DigSpeed, SandwormConfig.DigSpeedMax);
        if (!HasLockedPoint && targetDistance <= SandwormConfig.LockDistanceBlocks) LockOn(senses, target);

        var goal = HasLockedPoint
            ? LockedPoint
            : Lead(target, senses.TargetVelocity, MathF.Min(SandwormConfig.LeadMaxSeconds, targetDistance / digSpeed));
        var toGoal = Horizontal(goal - senses.Head);
        var goalDistance = toGoal.Length();
        SurfacePoint = new Vector3(goal.X, senses.GroundY, goal.Z);
        Telegraph = 1f - MathUtils.Clamp01(goalDistance / SandwormConfig.TelegraphRangeBlocks);
        Shake = 1f - MathUtils.Clamp01(targetDistance / SandwormConfig.ShakeRangeBlocks);

        if (goalDistance <= SandwormConfig.BreachTriggerBlocks)
        {
            // Right under the marked spot everything goes quiet for a moment, the warning that it comes up now
            if (!HasLockedPoint) LockOn(senses, target);
            _hush += dt;
            Telegraph = 1f;
            Shake = 0f;
            if (_hush < Furious(SandwormStandConfig.HushSeconds, SandwormStandConfig.HushMinSeconds))
            {
                SwimTo(senses, LockedPoint, digSpeed, dt);
                return;
            }
            // As hard as the depth asks, so a breach from deep under a rise clears it all the same
            Velocity = new Vector3(0f, LaunchSpeed(senses.GroundY + SandwormConfig.BreachRiseBlocks - senses.Head.Y), 0f);
            HasLockedPoint = false;
            Telegraph = 0f;
            _stand.NoteBreach();
            Enter(SandwormPhase.Breach);
            return;
        }

        SwimTo(senses, goal, digSpeed, dt);
    }

    /// <summary>Makes the move that begins in <paramref name="phase"/> the next one, whatever its range and
    /// cooldown.</summary>
    internal void Order(SandwormPhase phase) => _ordered = phase;

    /// <summary>Makes the move that begins in <paramref name="phase"/> the next one, unless another one was ordered.</summary>
    internal void FollowWith(SandwormPhase phase) => _ordered ??= phase;

    /// <summary>What a worm that stands already was ordered to do there, once; null for nothing.</summary>
    internal SandwormPhase? TakeStandOrder()
    {
        if (_ordered is not { } ordered || !SandwormColumn.Holds(ordered)) return null;
        _ordered = null;
        return ordered;
    }

    // The one ordered, else the first set piece that is ready and wants to be used, if any
    private SandwormMove? PickMove(in SandwormSenses senses, Vector3 target, float distance)
    {
        foreach (var move in _moves)
        {
            if (move.Stands && _roamSeconds < SandwormConfig.RoamBetweenStandsSeconds) continue;
            if (_ordered != null)
            {
                if (!move.Answers(_ordered.Value)) continue;
                _ordered = null;
                return move;
            }
            // While it takes its breath only what cannot wait
            if (_breather > 0f && move != _slam && move != _stand) continue;
            if (move.IsReady && move.Wants(this, senses, target, distance)) return Used(move);
        }
        return null;
    }

    // A set piece goes to the end of the list once it is used, so the others get their turn before it comes again
    private SandwormMove Used(SandwormMove move)
    {
        if (move == _slam || move == _stand) return move;
        _moves.Remove(move);
        _moves.Add(move);
        return move;
    }

    // Nobody to hunt: round and round where the last one was, until it gives up
    private void Prowl(float dt, in SandwormSenses senses)
    {
        _lastSeen ??= senses.Head;
        _idleSeconds += dt;
        SwimRound(senses, _lastSeen.Value, SandwormConfig.ProwlRadiusBlocks, SandwormConfig.ProwlSpeed, dt);
        if (_idleSeconds >= SandwormConfig.RetreatAfterSeconds) BeginRetreat();
    }

    // Along a circle round center, from wherever it is
    private void SwimRound(in SandwormSenses senses, Vector3 center, float radius, float speed, float dt)
    {
        var yaw = YawRound(center, senses.Head) + 0.5f;
        SwimTo(senses, center + new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * radius, speed, dt);
    }

    /// <summary>Sets the point it will surface at: just ahead of where the target is going.</summary>
    internal void LockOn(in SandwormSenses senses, Vector3 target)
    {
        HasLockedPoint = true;
        var ahead = Lead(target, senses.TargetVelocity, SandwormConfig.BreachLeadSeconds);
        LockedPoint = new Vector3(ahead.X, senses.GroundY, ahead.Z);
    }

    // The upward speed that carries a body height blocks up
    private static float LaunchSpeed(float height) => MathF.Sqrt(2f * BodyMotion.Gravity * MathF.Max(1f, height));

    private void UpdateBreach(float dt, in SandwormSenses senses)
    {
        Velocity = new Vector3(Velocity.X, Velocity.Y - BodyMotion.Gravity * dt, Velocity.Z);
        // Falling back without having cleared the sand (it went up under a cliff) it flies on all the same, and dives
        if (senses.Head.Y < senses.GroundY + SandwormConfig.BreachClearBlocks && Velocity.Y > 0f) return;
        _planned = false;
        Enter(SandwormPhase.Air);
    }

    private void UpdateAir(float dt, in SandwormSenses senses)
    {
        var horizontal = Horizontal(Velocity);
        var desired = Vector3.Zero;
        var diving = _planned && !_slidePlanned;
        if (!diving && senses.Target is { } target)
        {
            var toTarget = Horizontal(target - senses.Head);
            if (toTarget.LengthSquared() > 1e-6f)
            {
                desired = Vector3.Normalize(toTarget) * Furious(SandwormConfig.AirSpeed, SandwormConfig.AirSpeedMax);
                Heading = MathF.Atan2(toTarget.X, toTarget.Z);
            }
        }

        horizontal += (desired - horizontal) * (1f - MathF.Exp(-SandwormConfig.AirSteerRate * dt));
        var vy = Velocity.Y - BodyMotion.Gravity * dt;
        if (!_planned && vy <= 0f) Plan();
        if (_planned && !_slidePlanned) vy -= SandwormConfig.DiveAcceleration * dt;
        Velocity = new Vector3(horizontal.X, vy, horizontal.Z);

        if (!_planned) return;
        if (diving) MarkLanding(senses);
        if (_slidePlanned)
        {
            if (senses.Head.Y <= senses.GroundY + SandwormConfig.SlideHeightBlocks) Enter(SandwormPhase.Dash);
            return;
        }

        if (senses.Head.Y > senses.GroundY - SandwormConfig.BurrowDepthBlocks * 0.5f) return;
        NoteDive(new Vector3(senses.Head.X, senses.GroundY, senses.Head.Z));
        EnterDig();
        PrimeSlam();
        NotePressure();
        // Enraged, a dive locks onto where the target is going at once and breaches again, up to EnragedChainBreaches
        // times in a row; then, or once a stand is due, a dive digs as usual and the chain is ready again
        if (Enraged && _chainLeft > 0 && !_stand.IsReady && senses.Target is { } prey)
        {
            LockOn(senses, prey);
            _chainLeft--;
        }
        else
            _chainLeft = SandwormConfig.EnragedChainBreaches;
    }

    // Where a dive will go under, as it slows over the ground, and how near that is
    private void MarkLanding(in SandwormSenses senses)
    {
        var height = MathF.Max(0f, senses.Head.Y - senses.GroundY);
        var seconds = MathF.Sqrt(2f * height / (BodyMotion.Gravity + SandwormConfig.DiveAcceleration));
        var slide = (1f - MathF.Exp(-SandwormConfig.AirSteerRate * seconds)) / SandwormConfig.AirSteerRate;
        MarkSurface(new Vector3(senses.Head.X + Velocity.X * slide, senses.GroundY, senses.Head.Z + Velocity.Z * slide), Heading);
        Telegraph = MathF.Max(0.01f, 1f - MathUtils.Clamp01(height / SandwormConfig.BreachRiseBlocks));
    }

    private void Plan()
    {
        _slidePlanned = _roll() < SlideChanceAfter(_lastWasSlide);
        _lastWasSlide = _slidePlanned;
        _planned = true;
    }

    private void UpdateDash(float dt, in SandwormSenses senses)
    {
        if (senses.Target is { } target)
        {
            var toTarget = Horizontal(target - senses.Head);
            if (toTarget.LengthSquared() > 1e-6f)
            {
                var want = MathF.Atan2(toTarget.X, toTarget.Z);
                var turn = Furious(SandwormConfig.DashTurnDegreesPerSecond, SandwormConfig.DashTurnMaxDegreesPerSecond)
                           * (Enraged ? SandwormConfig.EnrageTurnFactor : 1f);
                Heading = TurnToward(Heading, want, turn * MathF.PI / 180f * dt);
            }
        }

        var vertical = EaseVertical(senses.Head.Y, senses.GroundY + SandwormConfig.SlideHeightBlocks, dt);
        var dash = Furious(SandwormConfig.DashSpeed, SandwormConfig.DashSpeedMax);
        Velocity = new Vector3(MathF.Sin(Heading) * dash, vertical, MathF.Cos(Heading) * dash);
        if (PhaseSeconds < SandwormConfig.DashMaxSeconds && senses.OnSand) return;
        EnterDig();
        PrimeSlam();
        NotePressure();
    }

    // Down until the whole body is under the sand, so it never vanishes in the open
    private void UpdateRetreat(in SandwormSenses senses)
    {
        Velocity = new Vector3(0f, -SandwormConfig.DigSpeed, 0f);
        var under = senses.Head.Y <= senses.GroundY - SandwormConfig.BurrowDepthBlocks - 2f
                    && senses.Tail.Y <= senses.GroundY - SandwormConfig.HeadRadiusBlocks;
        if (under || PhaseSeconds >= SandwormConfig.RetreatMaxSeconds) IsFinished = true;
    }

    // The vertical velocity that eases the head's height from currentY toward targetY.
    private static float EaseVertical(float currentY, float targetY, float dt, float rate = SandwormConfig.VerticalEaseRate) =>
        dt <= 0f ? 0f : (MathUtils.Damp(currentY, targetY, rate, dt) - currentY) / dt;

    /// <summary><paramref name="v"/> on the ground plane.</summary>
    internal static Vector3 Horizontal(Vector3 v) => new(v.X, 0f, v.Z);

    /// <summary><paramref name="current"/> (radians) turned toward <paramref name="target"/> the short way by at most
    /// <paramref name="maxStep"/>.</summary>
    internal static float TurnToward(float current, float target, float maxStep)
    {
        var delta = target - current;
        delta -= MathF.Round(delta / (2f * MathF.PI)) * 2f * MathF.PI;
        return current + Math.Clamp(delta, -maxStep, maxStep);
    }
}
