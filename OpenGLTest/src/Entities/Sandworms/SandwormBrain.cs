using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Config;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>What the worm is doing; the brain moves between these.</summary>
public enum SandwormPhase
{
    /// <summary>Summoned: rumbling in place, underground, before it starts to hunt.</summary>
    Thump,

    /// <summary>Burrowed and hunting: tunnels toward the target and locks a point to surface at.</summary>
    Dig,

    /// <summary>Erupting from the sand, head first, upward.</summary>
    Breach,

    /// <summary>Airborne, steering toward the target; at the apex it picks a dive or a slide.</summary>
    Air,

    /// <summary>Sliding along the surface, half in the sand, charging the target with a slow turn.</summary>
    Dash,

    /// <summary>Sinking away for good; <see cref="SandwormBrain.IsFinished"/> once it is under.</summary>
    Retreat,

    /// <summary>Head up over the sand at range, lobbing sand blasts at the target (<see cref="SandwormBrain.TakeSpit"/>).</summary>
    Spit,

    /// <summary>Burrowed and still, driving a ridge of sand along the ground at its target (<see cref="SandRidge"/>);
    /// last so the phases sent before it keep their numbers.</summary>
    Ridge,

    /// <summary>Holding still after a dash or a dive while its tail rises over a target by the body, then slams down
    /// (<see cref="SandwormBrain.TakeTailSlam"/>); appended so the phases sent before it keep their numbers.</summary>
    TailSlam,

    /// <summary>Enraged, circling its target under the sand before the ring.</summary>
    Circle,

    /// <summary>Burrowed and still while a ring of eruptions with one gap closes in on where its target stood
    /// (<see cref="SandRing"/>).</summary>
    Ring,
}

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
/// is left. From a dig at range it may surface its head and spit sand (<see cref="SandwormPhase.Spit"/>); a dive sends
/// a shockwave out where it goes under (<see cref="TakeDiveImpact"/>); a target by the body as a dash ends or a dive goes
/// under draws a telegraphed tail slam (<see cref="SandwormPhase.TailSlam"/>, <see cref="TakeTailSlam"/>); enraged, from a dig
/// it may circle its target and close a ring of eruptions on it (<see cref="SandwormPhase.Circle"/>,
/// <see cref="SandwormPhase.Ring"/>, plans/COMBAT.md CB-13); <see cref="Enraged"/> (set by the manager from
/// its health) a dive breaches again at once at the target and the dash turns faster (plans/PROGRESSION.md PR-10). It owns only the head's motion (<see cref="Velocity"/> and <see cref="Heading"/>) and the signals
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
    // The first spit waits a whole cooldown into the hunt, so a fight opens with the dig and the breach
    private float _spitCooldown = SandwormConfig.SpitCooldownSeconds;
    private float _spitClock;
    private int _spitsLeft;
    private int _spitsDue;
    private int _chainLeft = SandwormConfig.EnragedChainBreaches;
    private float _ridgeCooldown;
    private bool _ridgeArmed;
    private readonly List<Vector3> _sandMarks = [];
    private readonly List<Vector3> _sandBursts = [];
    private Vector3? _diveImpact;
    // A dash that ended or a dive that went under arms one tail slam check on the next dig step
    private bool _slamArmed;
    private bool _slamLanded;
    private Vector3? _slamDue;
    private float _ringCooldown;
    private Vector3 _circleCenter;
    private float _circleAngle;

    /// <summary>Whether the worm is enraged (set by the manager under <see cref="SandwormConfig.EnrageShare"/>).</summary>
    public bool Enraged { get; set; }

    /// <summary>How furious the worm is, 0 (full health) to 1 (none left), set by its manager each frame: its dig, air and
    /// dash speeds, its dash turn and its spit and ridge cooldowns move from calm toward furious with it
    /// (plans/COMBAT.md CB-9).</summary>
    public float Aggression { get; set; }

    /// <summary>A value that moves from <paramref name="calm"/> toward <paramref name="furious"/> with
    /// <see cref="Aggression"/>.</summary>
    public float Furious(float calm, float furious) => MathUtils.Lerp(calm, furious, MathUtils.Clamp01(Aggression));

    /// <summary>The ridge running now, or null.</summary>
    public SandRidge? Ridge { get; private set; }

    /// <summary>The closing ring running now, or null.</summary>
    public SandRing? Ring { get; private set; }

    /// <summary>The sand points marked this step for an eruption to come: a ridge's front, a ring as it starts, a tail
    /// slam's point as the tail rises (cleared every update).</summary>
    public IReadOnlyList<Vector3> SandMarks => _sandMarks;

    /// <summary>The sand points that erupted this step: a ridge's, a ring's, a tail slam's (cleared every update).</summary>
    public IReadOnlyList<Vector3> SandBursts => _sandBursts;

    /// <summary>Where a target at <paramref name="target"/> running at <paramref name="velocity"/> will be in
    /// <paramref name="seconds"/> (on the ground plane).</summary>
    public static Vector3 Lead(Vector3 target, Vector3 velocity, float seconds) =>
        target + new Vector3(velocity.X, 0f, velocity.Z) * MathF.Max(0f, seconds);

    /// <summary>The sand blasts due this frame (spit phase); the manager lobs them. Resets the count.</summary>
    public int TakeSpit()
    {
        var due = _spitsDue;
        _spitsDue = 0;
        return due;
    }

    /// <summary>Where the tail came down this frame, once; the manager bills the slam.</summary>
    public bool TakeTailSlam(out Vector3 point)
    {
        point = _slamDue ?? default;
        if (_slamDue == null) return false;
        _slamDue = null;
        return true;
    }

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
    }

    /// <summary>The current phase.</summary>
    public SandwormPhase Phase { get; private set; } = SandwormPhase.Thump;

    /// <summary>Seconds spent in the current phase.</summary>
    public float PhaseSeconds { get; private set; }

    /// <summary>The head's velocity this frame; the manager adds it to the head position.</summary>
    public Vector3 Velocity { get; private set; }

    /// <summary>The head's yaw in radians: it faces and travels along (sin, cos) = (X, Z).</summary>
    public float Heading { get; private set; }

    /// <summary>The point the worm has locked to surface at (valid while <see cref="HasLockedPoint"/>).</summary>
    public Vector3 LockedPoint { get; private set; }

    /// <summary>True from the moment the dig locks its surfacing point until the next breach or dig restart.</summary>
    public bool HasLockedPoint { get; private set; }

    /// <summary>How close the worm is to surfacing, 0..1, for the sand telegraph: 0 far or not digging, 1 about to breach.</summary>
    public float Telegraph { get; private set; }

    /// <summary>The earthquake strength, 0..1, while digging; 0 in every other phase.</summary>
    public float Shake { get; private set; }

    /// <summary>Where the worm is heading to surface: the locked point once locked, else the target spot on the
    /// sand; the sand puffs gather there. Meaningful while digging.</summary>
    public Vector3 SurfacePoint { get; private set; }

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
        SandwormPhase.Dash => SandwormContact.Slide,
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
        _spitCooldown = MathF.Max(0f, _spitCooldown - dt);
        _ridgeCooldown = MathF.Max(0f, _ridgeCooldown - dt);
        _ringCooldown = MathF.Max(0f, _ringCooldown - dt);
        _sandMarks.Clear();
        _sandBursts.Clear();
        Telegraph = 0f;
        Shake = 0f;
        switch (Phase)
        {
            case SandwormPhase.Thump: UpdateThump(); break;
            case SandwormPhase.Dig: UpdateDig(dt, senses); break;
            case SandwormPhase.Breach: UpdateBreach(dt, senses); break;
            case SandwormPhase.Air: UpdateAir(dt, senses); break;
            case SandwormPhase.Dash: UpdateDash(dt, senses); break;
            case SandwormPhase.Retreat: UpdateRetreat(senses); break;
            case SandwormPhase.Spit: UpdateSpit(dt, senses); break;
            case SandwormPhase.Ridge: UpdateRidge(dt, senses); break;
            case SandwormPhase.TailSlam: UpdateTailSlam(dt, senses); break;
            case SandwormPhase.Circle: UpdateCircle(dt, senses); break;
            case SandwormPhase.Ring: UpdateRing(dt, senses); break;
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
        Heading = gapYaw;
        SurfacePoint = center;
        Ring = new SandRing(center, gapYaw);
        Velocity = Vector3.Zero;
        Enter(SandwormPhase.Ring);
    }

    /// <summary>Gives the hunt up: the worm sinks away and finishes (no target left to hunt).</summary>
    public void BeginRetreat()
    {
        if (Phase == SandwormPhase.Retreat) return;
        HasLockedPoint = false;
        Enter(SandwormPhase.Retreat);
    }

    private void Enter(SandwormPhase phase)
    {
        Phase = phase;
        PhaseSeconds = 0f;
    }

    private void EnterDig()
    {
        HasLockedPoint = false;
        _idleSeconds = 0f;
        // Each dig may try one ridge when the target is in its band
        _ridgeArmed = true;
        Enter(SandwormPhase.Dig);
    }

    private void UpdateThump()
    {
        Velocity = Vector3.Zero;
        if (PhaseSeconds >= SandwormConfig.ThumpSeconds) EnterDig();
    }

    private void UpdateDig(float dt, in SandwormSenses senses)
    {
        var vertical = EaseVertical(senses.Head.Y, senses.GroundY - SandwormConfig.BurrowDepthBlocks, dt);
        if (senses.Target is not { } target)
        {
            _idleSeconds += dt;
            Velocity = new Vector3(0f, vertical, 0f);
            if (_idleSeconds >= SandwormConfig.RetreatAfterSeconds) Enter(SandwormPhase.Retreat);
            return;
        }

        _idleSeconds = 0f;
        var targetDistance = Horizontal(target - senses.Head).Length();
        // A target standing by the body as a dash ends or a dive goes under draws a tail slam
        if (_slamArmed)
        {
            _slamArmed = false;
            if (!HasLockedPoint && Horizontal(target - senses.Tail).Length() <= SandwormConfig.TailSlamReachBlocks)
            {
                StartTailSlam(senses, target);
                return;
            }
        }
        if (Enraged && !HasLockedPoint && _ringCooldown <= 0f && targetDistance >= SandwormConfig.RingMinRange
            && targetDistance <= SandwormConfig.RingMaxRange)
        {
            StartCircle(senses, target);
            return;
        }
        if (!HasLockedPoint && targetDistance >= SandwormConfig.SpitMinRange && _spitCooldown <= 0f)
        {
            _spitsLeft = Enraged ? SandwormConfig.SpitBlastsEnraged : SandwormConfig.SpitBlasts;
            _spitClock = SandwormConfig.SpitWindupSeconds;
            Enter(SandwormPhase.Spit);
            return;
        }
        if (!HasLockedPoint && _ridgeArmed && _ridgeCooldown <= 0f && targetDistance >= SandwormConfig.RidgeMinRange
            && targetDistance <= SandwormConfig.RidgeMaxRange)
        {
            _ridgeArmed = false;
            if (_roll() < SandwormConfig.RidgeChance)
            {
                StartRidge(senses, target);
                return;
            }
        }
        // Until the last few blocks it digs toward where the target is going, re-aimed every frame; only then does it
        // lock the breach point, just ahead of a running target
        var digSpeed = Furious(SandwormConfig.DigSpeed, SandwormConfig.DigSpeedMax);
        if (!HasLockedPoint && targetDistance <= SandwormConfig.LockDistanceBlocks)
        {
            HasLockedPoint = true;
            var ahead = Lead(target, senses.TargetVelocity, SandwormConfig.BreachLeadSeconds);
            LockedPoint = new Vector3(ahead.X, senses.GroundY, ahead.Z);
        }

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
            Velocity = new Vector3(0f, SandwormConfig.BreachUpSpeed, 0f);
            HasLockedPoint = false;
            Telegraph = 0f;
            Shake = 0f;
            Enter(SandwormPhase.Breach);
            return;
        }

        var direction = toGoal / goalDistance;
        Heading = MathF.Atan2(direction.X, direction.Z);
        var speed = MathF.Min(digSpeed, goalDistance / MathF.Max(dt, 1e-4f));
        Velocity = new Vector3(direction.X * speed, vertical, direction.Z * speed);
    }

    private void UpdateBreach(float dt, in SandwormSenses senses)
    {
        Velocity = new Vector3(Velocity.X, Velocity.Y - BodyMotion.Gravity * dt, Velocity.Z);
        if (senses.Head.Y < senses.GroundY + SandwormConfig.BreachClearBlocks) return;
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
        if (_slidePlanned)
        {
            if (senses.Head.Y <= senses.GroundY + SandwormConfig.SlideHeightBlocks) Enter(SandwormPhase.Dash);
            return;
        }

        if (senses.Head.Y > senses.GroundY - SandwormConfig.BurrowDepthBlocks * 0.5f) return;
        _diveImpact = new Vector3(senses.Head.X, senses.GroundY, senses.Head.Z);
        EnterDig();
        _slamArmed = true;
        // Enraged, a dive locks onto where the target is going at once and breaches again, up to EnragedChainBreaches
        // times in a row; then a dive digs as usual and the chain is ready again
        if (Enraged && _chainLeft > 0 && senses.Target is { } prey)
        {
            HasLockedPoint = true;
            var ahead = Lead(prey, senses.TargetVelocity, SandwormConfig.BreachLeadSeconds);
            LockedPoint = new Vector3(ahead.X, senses.GroundY, ahead.Z);
            _chainLeft--;
        }
        else
            _chainLeft = SandwormConfig.EnragedChainBreaches;
    }

    private void UpdateSpit(float dt, in SandwormSenses senses)
    {
        var vertical = EaseVertical(senses.Head.Y, senses.GroundY + SandwormConfig.SpitHeadHeight, dt);
        Velocity = new Vector3(0f, vertical, 0f);
        if (senses.Target is { } target)
        {
            var toTarget = Horizontal(target - senses.Head);
            if (toTarget.LengthSquared() > 1e-6f) Heading = MathF.Atan2(toTarget.X, toTarget.Z);
        }
        _spitClock -= dt;
        while (_spitClock <= 0f && _spitsLeft > 0)
        {
            _spitsDue++;
            _spitsLeft--;
            _spitClock += SandwormConfig.SpitIntervalSeconds;
        }
        if (_spitsLeft > 0 || _spitClock > 0f) return;
        _spitCooldown = Furious(SandwormConfig.SpitCooldownSeconds, SandwormConfig.SpitCooldownMinSeconds);
        EnterDig();
    }

    // The ridge starts at the burrowed head and runs along the line to where the target is going
    private void StartRidge(in SandwormSenses senses, Vector3 target)
    {
        var aim = Lead(target, senses.TargetVelocity, SandwormConfig.LeadMaxSeconds * 0.5f) - senses.Head;
        Ridge = new SandRidge(new Vector3(senses.Head.X, senses.GroundY, senses.Head.Z), aim);
        if (aim.X * aim.X + aim.Z * aim.Z > 1e-6f) Heading = MathF.Atan2(aim.X, aim.Z);
        Velocity = Vector3.Zero;
        Enter(SandwormPhase.Ridge);
    }

    // Burrowed and still while the ridge runs; once it has all erupted the dig goes on
    private void UpdateRidge(float dt, in SandwormSenses senses)
    {
        Velocity = new Vector3(0f, EaseVertical(senses.Head.Y, senses.GroundY - SandwormConfig.BurrowDepthBlocks, dt), 0f);
        if (Ridge == null)
        {
            EnterDig();
            return;
        }
        Ridge.Tick(dt, _sandMarks, _sandBursts);
        if (!Ridge.Done) return;
        Ridge = null;
        _ridgeCooldown = Furious(SandwormConfig.RidgeCooldownSeconds, SandwormConfig.RidgeCooldownMinSeconds);
        EnterDig();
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
        _slamArmed = true;
    }

    // The tail rises over where the target stands as the slam begins; that point is marked and churns until it lands
    private void StartTailSlam(in SandwormSenses senses, Vector3 target)
    {
        SurfacePoint = new Vector3(target.X, senses.GroundY, target.Z);
        _sandMarks.Add(SurfacePoint);
        _slamLanded = false;
        Velocity = Vector3.Zero;
        Enter(SandwormPhase.TailSlam);
    }

    // Still while the tail rises, then down on the marked point once; it digs on after a short recovery
    private void UpdateTailSlam(float dt, in SandwormSenses senses)
    {
        Velocity = new Vector3(0f, EaseVertical(senses.Head.Y, senses.GroundY - SandwormConfig.BurrowDepthBlocks, dt), 0f);
        if (!_slamLanded)
        {
            Telegraph = MathUtils.Clamp01(PhaseSeconds / SandwormConfig.TailSlamWindupSeconds);
            if (PhaseSeconds < SandwormConfig.TailSlamWindupSeconds) return;
            _slamLanded = true;
            _slamDue = SurfacePoint;
            _sandBursts.Add(SurfacePoint);
        }
        if (PhaseSeconds >= SandwormConfig.TailSlamWindupSeconds + SandwormConfig.TailSlamRecoverSeconds) EnterDig();
    }

    // The circle starts from wherever the head is round the target
    private void StartCircle(in SandwormSenses senses, Vector3 target)
    {
        _circleCenter = target;
        var fromCenter = Horizontal(senses.Head - target);
        _circleAngle = fromCenter.LengthSquared() > 1e-6f ? MathF.Atan2(fromCenter.X, fromCenter.Z) : Heading;
        Enter(SandwormPhase.Circle);
    }

    // Round the target under the sand, the circle's center following it; then the ring closes on where it stands, its
    // gap facing the worm's heading (a roll), so a mirror reads the gap off the heading it is sent
    private void UpdateCircle(float dt, in SandwormSenses senses)
    {
        if (senses.Target is { } target) _circleCenter = target;
        _circleAngle += MathF.Tau * SandwormConfig.CircleTurnsPerSecond * dt;
        var goal = _circleCenter + new Vector3(MathF.Sin(_circleAngle), 0f, MathF.Cos(_circleAngle)) * SandwormConfig.CircleRadiusBlocks;
        var toGoal = Horizontal(goal - senses.Head);
        var distance = toGoal.Length();
        var speed = MathF.Min(Furious(SandwormConfig.DigSpeed, SandwormConfig.DigSpeedMax) * 1.5f, distance / MathF.Max(dt, 1e-4f));
        var direction = distance > 1e-4f ? toGoal / distance : Vector3.Zero;
        if (distance > 1e-4f) Heading = MathF.Atan2(direction.X, direction.Z);
        Velocity = new Vector3(direction.X * speed,
            EaseVertical(senses.Head.Y, senses.GroundY - SandwormConfig.BurrowDepthBlocks, dt), direction.Z * speed);
        SurfacePoint = new Vector3(_circleCenter.X, senses.GroundY, _circleCenter.Z);
        Telegraph = MathUtils.Clamp01(PhaseSeconds / SandwormConfig.CircleSeconds);
        Shake = Telegraph * 0.6f;
        if (PhaseSeconds < SandwormConfig.CircleSeconds) return;

        StartRing(SurfacePoint, _roll() * MathF.Tau);
    }

    // Burrowed and still while the ring closes in; once every ring has erupted the dig goes on
    private void UpdateRing(float dt, in SandwormSenses senses)
    {
        Velocity = new Vector3(0f, EaseVertical(senses.Head.Y, senses.GroundY - SandwormConfig.BurrowDepthBlocks, dt), 0f);
        if (Ring == null)
        {
            EnterDig();
            return;
        }
        SurfacePoint = Ring.Center;
        Telegraph = 1f;
        Ring.Tick(dt, _sandMarks, _sandBursts);
        if (!Ring.Done) return;
        Ring = null;
        _ringCooldown = Furious(SandwormConfig.RingCooldownSeconds, SandwormConfig.RingCooldownMinSeconds);
        EnterDig();
    }

    private void UpdateRetreat(in SandwormSenses senses)
    {
        Velocity = new Vector3(0f, -SandwormConfig.DigSpeed, 0f);
        if (senses.Head.Y <= senses.GroundY - SandwormConfig.BurrowDepthBlocks - 2f) IsFinished = true;
    }

    // The vertical velocity that eases the head's height from currentY toward targetY.
    private static float EaseVertical(float currentY, float targetY, float dt) =>
        dt <= 0f ? 0f : (MathUtils.Damp(currentY, targetY, SandwormConfig.VerticalEaseRate, dt) - currentY) / dt;

    private static Vector3 Horizontal(Vector3 v) => new(v.X, 0f, v.Z);

    private static float TurnToward(float current, float target, float maxStep)
    {
        var delta = target - current;
        delta -= MathF.Round(delta / (2f * MathF.PI)) * 2f * MathF.PI;
        return current + Math.Clamp(delta, -maxStep, maxStep);
    }
}
