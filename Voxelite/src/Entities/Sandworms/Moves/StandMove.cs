using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms.Moves;

/// <summary>
/// The stand: the worm swims to a spot some blocks from its target, comes up out of it as a column with its plates open and
/// stays rooted there for a while, which is when it can be hurt. Its touch does nothing, it pauses before every attack
/// (<see cref="StandBag"/>), and each of them leaves room to go round it: the spew follows slower than somebody runs round
/// it close by, the brood has to be outrun, the bow comes down along a marked strip and leaves it dazed, and somebody who
/// stays away is lobbed at. Hurt badly enough, or into its rage, it reels; either way it shudders, draws in and hunts on.
/// It comes by its own clock, which every breach moves on (<see cref="NoteBreach"/>). Every beat is a phase of its own, so
/// its pose (<see cref="SandwormColumn"/>) and its marks follow from the phase and its clock.
/// </summary>
internal sealed class StandMove(Func<float> roll) : SandwormMove(SandwormStandConfig.FirstSeconds)
{
    private readonly StandBag _bag = new(roll);
    private readonly List<VenomShot> _venom = [];
    private readonly List<Vector3> _brood = [];
    private float _approach;
    private bool _up;
    private int _left;
    private float _hurt;
    private bool _raging;
    // Shots or scarabs of the running attack let out so far
    private int _out;
    // How far off the stream comes down
    private float _reach;
    private bool _bowed;
    // The attack a scenario or a test asked for
    private SandwormPhase? _asked;

    /// <inheritdoc />
    public override bool Stands => true;

    /// <inheritdoc />
    public override SandwormPhase Phase => SandwormPhase.Stand;

    /// <summary>Moves the venom let go this frame to <paramref name="into"/>.</summary>
    public void TakeVenom(List<VenomShot> into)
    {
        into.AddRange(_venom);
        _venom.Clear();
    }

    /// <summary>Moves the spots of the scarabs retched this frame to <paramref name="into"/>.</summary>
    public void TakeBrood(List<Vector3> into)
    {
        into.AddRange(_brood);
        _brood.Clear();
    }

    /// <summary>Whether it came down along its strip this frame, once.</summary>
    public bool TryTakeBow()
    {
        var bowed = _bowed;
        _bowed = false;
        return bowed;
    }

    /// <summary>A breach brings the next stand nearer.</summary>
    public void NoteBreach() => Cool(SandwormStandConfig.BreachHasteSeconds);

    /// <summary>It lost <paramref name="share"/> of its health.</summary>
    public void NoteHurt(float share)
    {
        if (_up) _hurt += share;
    }

    /// <inheritdoc />
    public override bool Answers(SandwormPhase ordered)
    {
        if (!SandwormColumn.Holds(ordered)) return false;
        _asked = ordered;
        return true;
    }

    /// <inheritdoc />
    public override bool Wants(SandwormBrain brain, in SandwormSenses senses, Vector3 target, float distance) =>
        distance <= SandwormStandConfig.MaxRange;

    /// <summary>It goes on digging, to where it will come up.</summary>
    public override void Begin(SandwormBrain brain, in SandwormSenses senses, Vector3 target)
    {
        _approach = 0f;
        _up = false;
        _hurt = 0f;
        _raging = brain.Enraged;
        _left = brain.Enraged ? SandwormStandConfig.AttacksEnraged : SandwormStandConfig.Attacks;
    }

    /// <inheritdoc />
    public override bool Step(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        if (!_up) return Approach(brain, dt, senses);
        if (brain.Phase is not (SandwormPhase.Rise or SandwormPhase.Reel or SandwormPhase.Sink)
            && (_hurt >= SandwormStandConfig.ReelShare || (brain.Enraged && !_raging)))
            brain.Enter(SandwormPhase.Reel);

        var t = brain.PhaseSeconds;
        switch (brain.Phase)
        {
            case SandwormPhase.Rise:
                brain.Shake = brain.Telegraph = MathUtils.Clamp01(t / SandwormStandConfig.ChurnSeconds);
                Turn(brain, senses, SandwormStandConfig.TurnDegreesPerSecond, dt);
                if (t >= SandwormStandConfig.RiseSeconds) brain.Enter(SandwormPhase.Stand);
                break;
            case SandwormPhase.Stand:
                Turn(brain, senses, SandwormStandConfig.TurnDegreesPerSecond, dt);
                var pause = brain.Furious(SandwormStandConfig.PauseSeconds, SandwormStandConfig.PauseMinSeconds);
                if (t >= (_left > 0 ? pause : pause * 0.5f)) Attack(brain, senses);
                break;
            case SandwormPhase.Spew: Spew(brain, dt, senses); break;
            case SandwormPhase.Lob: Lob(brain, dt, senses); break;
            case SandwormPhase.Brood: Brood(brain); break;
            case SandwormPhase.Bow: Bow(brain, dt, senses); break;
            case SandwormPhase.Dazed when t >= (_raging ? SandwormStandConfig.DazedMinSeconds : SandwormStandConfig.DazedSeconds):
                brain.Enter(SandwormPhase.Stand);
                break;
            case SandwormPhase.Reel when t >= SandwormStandConfig.ReelSeconds:
                brain.Enter(SandwormPhase.Sink);
                break;
            case SandwormPhase.Sink when t >= SandwormStandConfig.SinkSeconds:
                Rest(brain, SandwormStandConfig.EverySeconds, SandwormStandConfig.EveryMinSeconds);
                return true;
        }
        var stance = new SandwormStance(brain.Phase, brain.PhaseSeconds, brain.Heading, brain.SurfacePoint);
        brain.DriveHead(senses, SandwormColumn.Head(stance), SandwormColumn.Ease(stance, dt), dt);
        return false;
    }

    // Under the sand to a spot off its target, on the side it comes from
    private bool Approach(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        if (senses.Target is not { } target) return true;
        _approach += dt;
        var away = SandwormBrain.Horizontal(senses.Head - target);
        away = away.LengthSquared() > 0.25f
            ? Vector3.Normalize(away)
            : new Vector3(-MathF.Sin(brain.Heading), 0f, -MathF.Cos(brain.Heading));
        var spot = target + away * SandwormStandConfig.OffBlocks;
        var left = SandwormBrain.Horizontal(spot - senses.Head).Length();
        if (left > SandwormStandConfig.ApproachNearBlocks && _approach < SandwormStandConfig.ApproachSeconds)
        {
            brain.SwimTo(senses, spot, brain.Furious(SandwormConfig.DigSpeed, SandwormConfig.DigSpeedMax), dt);
            brain.MarkSurface(new Vector3(spot.X, senses.GroundY, spot.Z), brain.Heading);
            brain.Telegraph = 0.5f * (1f - MathUtils.Clamp01(left / SandwormConfig.TelegraphRangeBlocks));
            return false;
        }
        _up = true;
        brain.MarkSurface(new Vector3(senses.Head.X, senses.GroundY, senses.Head.Z), brain.Heading);
        brain.Enter(SandwormPhase.Rise);
        return false;
    }

    private void Attack(SandwormBrain brain, in SandwormSenses senses)
    {
        var asked = _asked ?? brain.TakeStandOrder();
        _asked = null;
        if (asked is SandwormPhase.Stand or SandwormPhase.Rise) asked = null;
        if (senses.Target is not { } target || (_left <= 0 && asked == null))
        {
            brain.Enter(SandwormPhase.Sink);
            return;
        }
        _left--;
        _out = 0;
        var distance = SandwormBrain.Horizontal(target - brain.SurfacePoint).Length();
        var attack = asked ?? _bag.Take(distance, brain.CanCall);
        brain.MarkSurface(brain.SurfacePoint, brain.Heading);
        if (attack == SandwormPhase.Lob)
        {
            var spot = SandwormBrain.Lead(target, senses.TargetVelocity, SandwormStandConfig.LobLeadSeconds) - brain.SurfacePoint;
            var way = SandwormBrain.Horizontal(spot);
            if (way.Length() > SandwormStandConfig.LobMaxRange) way *= SandwormStandConfig.LobMaxRange / way.Length();
            brain.AimPoint = brain.SurfacePoint + way;
        }
        brain.Enter(attack);
    }

    private void Spew(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        var t = brain.PhaseSeconds;
        var off = senses.Target is { } target ? SandwormBrain.Horizontal(target - brain.SurfacePoint).Length() : _reach;
        off = Math.Clamp(off, SandwormStandConfig.SpewMinReach, SandwormStandConfig.SpewMaxReach);
        brain.Telegraph = MathUtils.Clamp01(t / SandwormStandConfig.SpewWindupSeconds);
        if (t < SandwormStandConfig.SpewWindupSeconds)
        {
            if (t >= SandwormStandConfig.SpewWindupSeconds - SandwormStandConfig.SpewLockSeconds) return;
            Turn(brain, senses, SandwormStandConfig.TurnDegreesPerSecond, dt);
            brain.MarkSurface(brain.SurfacePoint, brain.Heading);
            _reach = off;
            return;
        }

        var into = t - SandwormStandConfig.SpewWindupSeconds;
        Turn(brain, senses, brain.Furious(SandwormStandConfig.SpewTurnDegreesPerSecond, SandwormStandConfig.SpewTurnMaxDegreesPerSecond), dt);
        _reach += Math.Clamp(off - _reach, -SandwormStandConfig.SpewReachSpeed * dt, SandwormStandConfig.SpewReachSpeed * dt);
        for (; into < SandwormStandConfig.SpewSeconds && _out * SandwormStandConfig.SpewEverySeconds <= into; _out++)
        {
            var spot = brain.SurfacePoint + Toward(brain.Heading) * _reach
                       + new Vector3(brain.Roll() - 0.5f, 0f, brain.Roll() - 0.5f) * (2f * SandwormStandConfig.SpewScatterBlocks);
            // At the feet of a target that stands higher or lower than the worm
            if (senses.Target is { } prey) spot.Y = prey.Y - 0.8f;
            var seconds = MathF.Max(SandwormStandConfig.SpewMinFlightSeconds, Vector3.Distance(senses.Head, spot) / SandwormStandConfig.SpewSpeed);
            _venom.Add(new VenomShot(spot, seconds, Burst: false));
        }
        if (into >= SandwormStandConfig.SpewSeconds + SandwormStandConfig.SpewRecoverSeconds) brain.Enter(SandwormPhase.Stand);
    }

    private void Lob(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        var t = brain.PhaseSeconds;
        var globs = GlobsOf(brain.Enraged);
        brain.Telegraph = MathUtils.Clamp01(t / SandwormStandConfig.LobWindupSeconds);
        Turn(brain, senses, SandwormStandConfig.TurnDegreesPerSecond, dt);
        for (; _out < globs && t >= SandwormStandConfig.LobWindupSeconds + _out * SandwormStandConfig.LobEverySeconds; _out++)
            _venom.Add(new VenomShot(LobSpot(brain.SurfacePoint, brain.AimPoint, _out),
                LobFlight(SandwormBrain.Horizontal(brain.AimPoint - brain.SurfacePoint).Length()), Burst: true));
        // Its marks lie there until the last one is down
        if (t >= LobLands(brain.SurfacePoint, brain.AimPoint, globs - 1)) brain.Enter(SandwormPhase.Stand);
    }

    private void Brood(SandwormBrain brain)
    {
        var t = brain.PhaseSeconds;
        brain.Telegraph = MathUtils.Clamp01(t / SandwormStandConfig.BroodWindupSeconds);
        for (; _out < SandwormStandConfig.BroodScarabs
               && t >= SandwormStandConfig.BroodWindupSeconds + _out * SandwormStandConfig.BroodEverySeconds; _out++)
            _brood.Add(ScarabMounds.BroodSpot(brain.SurfacePoint, brain.SurfaceYaw, _out));
        if (t >= SandwormStandConfig.BroodWindupSeconds + SandwormStandConfig.BroodScarabs * SandwormStandConfig.BroodEverySeconds
            + SandwormStandConfig.BroodRecoverSeconds)
            brain.Enter(SandwormPhase.Stand);
    }

    private void Bow(SandwormBrain brain, float dt, in SandwormSenses senses)
    {
        var t = brain.PhaseSeconds;
        brain.Telegraph = MathUtils.Clamp01(t / SandwormStandConfig.BowWindupSeconds);
        if (t < SandwormStandConfig.BowWindupSeconds - SandwormStandConfig.BowLockSeconds)
        {
            Turn(brain, senses, SandwormStandConfig.TurnDegreesPerSecond, dt);
            brain.MarkSurface(brain.SurfacePoint, brain.Heading);
        }
        if (t < SandwormStandConfig.BowWindupSeconds + SandwormStandConfig.BowFallSeconds) return;
        _bowed = true;
        brain.Enter(SandwormPhase.Dazed);
    }

    /// <summary>How many globs an <paramref name="enraged"/> worm lobs.</summary>
    public static int GlobsOf(bool enraged) => enraged ? SandwormStandConfig.LobGlobsEnraged : SandwormStandConfig.LobGlobs;

    /// <summary>The ground point glob <paramref name="index"/> is lobbed at from a worm rooted at <paramref name="root"/>
    /// that aims at <paramref name="aim"/>: there, then to either side of it in turn.</summary>
    public static Vector3 LobSpot(Vector3 root, Vector3 aim, int index)
    {
        var line = SandwormBrain.Horizontal(aim - root);
        var side = line.LengthSquared() > 1e-4f ? Vector3.Normalize(new Vector3(line.Z, 0f, -line.X)) : Vector3.UnitX;
        var step = (index + 1) / 2 * ((index & 1) == 0 ? -1 : 1);
        return aim + side * (step * SandwormStandConfig.LobSpreadBlocks);
    }

    /// <summary>The seconds a glob lobbed <paramref name="distance"/> blocks far flies.</summary>
    public static float LobFlight(float distance) => Math.Clamp(distance / SandwormStandConfig.LobSpeed,
        SandwormStandConfig.LobMinFlightSeconds, SandwormStandConfig.LobMaxFlightSeconds);

    /// <summary>How long into the lob glob <paramref name="index"/> comes down.</summary>
    public static float LobLands(Vector3 root, Vector3 aim, int index) =>
        SandwormStandConfig.LobWindupSeconds + index * SandwormStandConfig.LobEverySeconds
        + LobFlight(SandwormBrain.Horizontal(aim - root).Length());

    // Turns the column after its target by at most so many degrees a second
    private static void Turn(SandwormBrain brain, in SandwormSenses senses, float degreesPerSecond, float dt)
    {
        if (senses.Target is not { } target) return;
        var to = SandwormBrain.Horizontal(target - brain.SurfacePoint);
        if (to.LengthSquared() < 0.25f) return;
        brain.Heading = SandwormBrain.TurnToward(brain.Heading, MathF.Atan2(to.X, to.Z), MathUtils.ToRadians(degreesPerSecond) * dt);
    }

    private static Vector3 Toward(float yaw) => new(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
}
