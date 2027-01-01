using System;
using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The Antlered One's fight. It stalks one fighter after another round the pillars of its hall, turning slowly, and
/// answers by where they stand: its antlers sweep whoever is before it, a rearing stomp sends roots out along its heading,
/// and whoever keeps away gets a charge down a marked lane it never turns out of. A charge that reaches a pillar or a wall
/// rams its antlers into it: it is stuck there for some seconds, the opening at its back, while the crash's wave and
/// boulders (<see cref="BoulderFall"/>) cross the hall. Whenever somebody has stayed behind it for some
/// seconds outside that opening (<see cref="WatchItsBack"/>) its next move is a kick, whose wave runs out backwards.
/// Every few attacks it leaps at a fighter picked at random, near or far: it crouches facing them, and as it springs the
/// disc it will land on is marked where they stand then; its landing shakes the hall like a crash.
/// Under half its health it rages: faster, and its stomp fans out. All through the fight it bellows for batches of moss
/// boars and drift spores (<see cref="BatchOf"/>), on a clock that runs on whether the last ones live or not, up to a cap;
/// the first comes soon after its entrance and one with its rage. No attack but the kick starts while a mark of another
/// still waits to strike. GL-free.
/// </summary>
internal sealed class AntlerFight(AntleredOne stag, GardenArena arena) : GardenFight(stag, arena)
{
    private enum Stage { Stalking, Squaring, Winding, Charging, Stuck, Acting, Crouching, Leaping }

    // A charge with less room than this ahead is a stomp instead
    private const float LeastRun = 4f;
    // One far attack in this many is a stomp's roots rather than a charge
    private const int FarStompEvery = 3;
    private const int NearStompEvery = 3;
    private const int CallTries = 6;

    private readonly AntleredOne _stag = stag;
    private Stage _stage;
    private AntlerMove _planned;
    private IMobTarget? _focus;
    private int _focusTurn;
    private int _nearTurn;
    private int _farTurn;
    private int _sinceLeap;
    private Vector3 _flight;
    private float _timer;
    private float _behind;
    private float _sinceBehind;
    private int _lane;
    private Vector2 _from;
    private Vector2 _heading;
    private float _run;
    private float _traveled;
    private bool _crashes;
    private float _batch;
    private float _bellow;

    // The calm or the enraged pace, as an index into the paired tuning
    private int Pace => _stag.Raging ? 1 : 0;

    private Vector2 Heading => new(_stag.Heading.X, _stag.Heading.Z);

    /// <inheritdoc />
    protected override void Begin()
    {
        _focus = null;
        _behind = 0f;
        _batch = GardenBossConfig.FirstBatchSeconds;
        _bellow = 0f;
        _sinceLeap = 0;
        _stag.Begin(AntlerMove.Roar);
        _stage = Stage.Acting;
    }

    /// <inheritdoc />
    protected override void Advance(float deltaTime)
    {
        _timer -= deltaTime;
        _batch -= deltaTime;
        if (_bellow > 0f && (_bellow -= deltaTime) <= 0f) CallBatch();
        var camped = WatchItsBack(deltaTime);
        switch (_stage)
        {
            case Stage.Stalking or Stage.Squaring when !_stag.Raging
                    && _stag.Health <= _stag.MaxHealth * GardenBossConfig.EnrageShare:
                _stag.Raging = true;
                Bellow();
                return;

            // It waits for no mark an earlier attack left: boulders and roots would keep whoever is at its back safe there
            case Stage.Stalking or Stage.Squaring when camped && _behind >= GardenBossConfig.KickPatienceSeconds:
                _behind = 0f;
                Strike(AntlerMove.Kick);
                return;

            case Stage.Stalking when _batch <= 0f && Fighters.Count > 0 && _stag.Adds.Spawn != null
                    && BatchRoom >= GardenBossConfig.BatchLeastRoom && !AnyBlowPending():
                Bellow();
                return;

            case Stage.Stalking:
                Stalk(deltaTime);
                return;

            case Stage.Squaring:
                var faces = _focus == null || _stag.TurnTo(Flat(_focus), Rate, deltaTime);
                if ((faces || _timer <= 0f) && !AnyBlowPending()) LaunchPlanned();
                return;

            case Stage.Winding:
                if (_timer > 0f) return;
                _stag.Charging = true;
                _stage = Stage.Charging;
                return;

            case Stage.Charging:
                Charge(deltaTime);
                return;

            case Stage.Crouching:
                if (_focus != null) _stag.TurnTo(Flat(_focus), Rate, deltaTime);
                if (_timer <= 0f) Spring();
                return;

            case Stage.Leaping:
                Fly();
                return;

            case Stage.Stuck:
                if (_timer > 0f) return;
                _stag.Stuck = false;
                Act(AntlerMove.Free);
                return;

            case Stage.Acting:
                if (!_stag.IsResting) return;
                _stage = Stage.Stalking;
                _timer = GardenBossConfig.At(GardenBossConfig.AttackGapSeconds, Pace);
                return;
        }
    }

    private float Rate => GardenBossConfig.At(GardenBossConfig.TurnRate, Pace);

    // Plays a move that strikes nothing by itself, standing still
    private void Act(AntlerMove move)
    {
        Stand();
        _stag.Begin(move);
        _stage = Stage.Acting;
    }

    private void Stand() => _stag.Place(_stag.Ground, Vector2.Zero);

    // --- The batches ---

    // It rears and bellows, and at its cry a batch comes in
    private void Bellow()
    {
        Act(AntlerMove.Bellow);
        _bellow = _stag.SecondsTo(AntlerMove.Bellow, AntleredOne.RoarEvent);
        _batch = GardenBossConfig.At(GardenBossConfig.BatchSeconds, Pace);
    }

    // How many more may live
    private int BatchRoom => GardenBossConfig.At(GardenBossConfig.BatchCap, Pace)
        + GardenBossConfig.BatchCapPerPlayer * (_stag.Players - 1) - _stag.Adds.Living;

    /// <summary>The boars and spores of one batch, by pace (0 calm, 1 enraged) and players, a boar first and turn about as
    /// far as <paramref name="room"/> goes.</summary>
    internal static (int Boars, int Spores) BatchOf(int pace, int players, int room)
    {
        var boars = GardenBossConfig.At(GardenBossConfig.BatchBoars, pace) + (players - 1) / 2;
        var spores = GardenBossConfig.At(GardenBossConfig.BatchSpores, pace) + players - 1;
        var size = Math.Clamp(room, 0, boars + spores);
        var led = Math.Min(boars, (size + 1) / 2);
        var followed = Math.Min(spores, size - led);
        return (Math.Min(boars, size - followed), followed);
    }

    private void CallBatch()
    {
        var (boars, spores) = BatchOf(Pace, _stag.Players, BatchRoom);
        for (var i = 0; i < boars; i++) CallIn(MossBoar.EntityName, 0f);
        const float lifted = GardenBossConfig.AddSporeHeight - GardenMobConfig.SporeHeight * 0.5f;
        for (var i = 0; i < spores; i++) CallIn(DriftSpore.EntityName, lifted);
    }

    // One somewhere on open floor, or over it, away from everybody; where the floor is not free it tries another spot
    private void CallIn(string kind, float lifted)
    {
        for (var tries = 0; tries < CallTries; tries++)
        {
            var spot = GardenAdds.Spot(Arena, _stag.Ground, Fighters, Random) + new Vector3(0f, lifted, 0f);
            if (_stag.Adds.TryCall(new GardenCall(kind, spot))) return;
        }
    }

    // --- Stalking ---

    private void Stalk(float deltaTime)
    {
        if (Fighters.Count == 0)
        {
            Stand();
            return;
        }
        if (_focus == null || !Holds(_focus)) TakeNextFocus();
        var to = Flat(_focus!) - _stag.Ground;
        var distance = to.Length();
        if (_timer <= 0f && !AnyBlowPending())
        {
            Plan(distance, to);
            return;
        }

        if (distance <= GardenBossConfig.StalkBlocks)
        {
            _stag.TurnTo(Flat(_focus!), Rate, deltaTime);
            Stand();
            return;
        }
        // It walks where it faces, slower the more it still has to turn
        var room = GardenBossConfig.AntleredHalfExtent + 0.3f;
        _stag.TurnTo(Arena.Waypoint(_stag.Ground, Flat(_focus!), room), Rate, deltaTime);
        var goal = Arena.Waypoint(_stag.Ground, Flat(_focus!), room) - _stag.Ground;
        var ahead = goal.LengthSquared() < 0.01f ? 1f : MathUtils.Clamp01(Vector2.Dot(Vector2.Normalize(goal), Heading));
        var velocity = Heading * (GardenBossConfig.At(GardenBossConfig.StalkSpeed, Pace) * ahead);
        _stag.Place(Arena.Clamp(_stag.Ground + velocity * deltaTime, room), velocity);
    }

    private bool Holds(IMobTarget target)
    {
        foreach (var fighter in Fighters)
            if (ReferenceEquals(fighter, target)) return true;
        return false;
    }

    private void TakeNextFocus() => _focus = Fighters[_focusTurn++ % Fighters.Count];

    // What it does next: by how far its fighter stands and on which side
    private void Plan(float distance, Vector2 to)
    {
        if (++_sinceLeap >= GardenBossConfig.At(GardenBossConfig.LeapEvery, Pace) && PickLeap() is { } prey)
        {
            _focus = prey;
            _planned = AntlerMove.Leap;
        }
        else if (distance <= GardenBossConfig.AntlerReach)
        {
            var before = distance < 0.1f || Vector2.Dot(to / distance, Heading)
                >= MathF.Cos(MathUtils.ToRadians(GardenBossConfig.AntlerAimHalfAngleDegrees));
            _planned = before && ++_nearTurn % NearStompEvery != 0 ? AntlerMove.Antlers : AntlerMove.Stomp;
        }
        else
        {
            // Whoever keeps farthest off is who it charges
            _focus = Farthest();
            _planned = distance >= GardenBossConfig.ChargeMinBlocks && ++_farTurn % FarStompEvery != 0
                ? AntlerMove.Paw
                : AntlerMove.Stomp;
        }
        Stand();
        _stage = Stage.Squaring;
        _timer = GardenBossConfig.SquareSeconds;
    }

    // Counts how long somebody has been behind it, whoever it is after: a short way out of there, by their steps or its own
    // turning, holds the count, a longer one runs it down. Neither its seconds in the stone count nor those of a kick, which
    // leaves it time for another attack before the next. Whether somebody is there now
    private bool WatchItsBack(float deltaTime)
    {
        var camped = AnyoneBehind();
        if (_stag.Stuck || _stage == Stage.Acting && _stag.Move == AntlerMove.Kick) return camped;
        _sinceBehind = camped ? 0f : _sinceBehind + deltaTime;
        if (camped) _behind = MathF.Min(GardenBossConfig.KickPatienceSeconds, _behind + deltaTime);
        else if (_sinceBehind > GardenBossConfig.KickGraceSeconds) _behind = MathF.Max(0f, _behind - deltaTime);
        return camped;
    }

    private bool AnyoneBehind()
    {
        foreach (var fighter in Fighters)
            if (IsBehind(fighter)) return true;
        return false;
    }

    private bool IsBehind(IMobTarget fighter)
    {
        var to = Flat(fighter) - _stag.Ground;
        var distance = to.Length();
        return distance <= GardenBossConfig.BehindBlocks && distance > 0.1f && Vector2.Dot(to / distance, Heading)
            <= -MathF.Cos(MathUtils.ToRadians(GardenBossConfig.KickHalfAngleDegrees));
    }

    // --- Attacks ---

    private void LaunchPlanned()
    {
        if (_planned == AntlerMove.Leap)
        {
            Crouch();
            return;
        }
        if (_planned == AntlerMove.Paw && TryWindCharge()) return;
        Strike(_planned == AntlerMove.Antlers ? AntlerMove.Antlers : AntlerMove.Stomp);
    }

    // A blow struck where it stands, marked from the start of its wind-up
    private void Strike(AntlerMove move)
    {
        Act(move);
        if (Fighters.Count > 0) TakeNextFocus();
        var yaw = AngleOf(Heading);
        var floor = Arena.OnFloor(_stag.Ground);
        var impact = _stag.SecondsTo(move, AntleredOne.ImpactEvent);
        switch (move)
        {
            case AntlerMove.Antlers:
                _stag.Lay(GardenMark.Sector(GardenMarkKind.AntlerSweep, floor, yaw, GardenBossConfig.AntlerReach,
                    MathUtils.ToRadians(GardenBossConfig.AntlerHalfAngleDegrees), impact));
                return;
            case AntlerMove.Kick:
                // Whoever keeps at its back it could turn after for good: the others are next
                for (var skipped = 1; skipped < Fighters.Count && IsBehind(_focus!); skipped++) TakeNextFocus();
                var halfAngle = MathUtils.ToRadians(GardenBossConfig.KickHalfAngleDegrees);
                _stag.Lay(GardenMark.Sector(GardenMarkKind.HindKick, floor, yaw + MathF.PI, GardenBossConfig.KickReach,
                    halfAngle, impact));
                _stag.Lay(GardenMark.Wave(floor, yaw + MathF.PI, halfAngle, GardenBossConfig.KickWaveStart,
                    GardenBossConfig.KickWaveReach, impact));
                return;
            default:
                _stag.Lay(GardenMark.Disc(GardenMarkKind.Slam,
                    Arena.OnFloor(_stag.Ground + Heading * GardenBossConfig.StompAhead), GardenBossConfig.StompRadius, impact));
                LayRoots(yaw, impact);
                if (!_stag.Raging) return;
                LayRoots(yaw - MathUtils.ToRadians(GardenBossConfig.StompFanDegrees), impact);
                LayRoots(yaw + MathUtils.ToRadians(GardenBossConfig.StompFanDegrees), impact);
                return;
        }
    }

    // A line of roots runs out from under its hooves until a pillar or a wall
    private void LayRoots(float yaw, float impact)
    {
        for (var segment = 0; segment < GardenBossConfig.StompSegments; segment++)
        {
            var start = _stag.Ground + Toward(yaw) * (GardenBossConfig.StompAhead + GardenBossConfig.StompRadius
                + segment * GardenBossConfig.SpokeSegmentLength);
            if (!Arena.IsOpen(start + Toward(yaw) * (GardenBossConfig.SpokeSegmentLength * 0.5f), 0.3f)) return;
            _stag.Lay(GardenMark.Spoke(Arena.OnFloor(start), yaw, GardenBossConfig.SpokeSegmentLength,
                GardenBossConfig.SpokeHalfWidth,
                impact + GardenBossConfig.StompRootSeconds + segment * GardenBossConfig.SpokeStepSeconds));
        }
    }

    // --- The leap ---

    // How high it can go under this ceiling
    private float LeapHeight => MathF.Min(GardenBossConfig.LeapHeight, Arena.Height - GardenBossConfig.LeapHeadroom);

    // Somebody at random among those it can come down on; null when a pillar stands before each, or the ceiling is too low
    private IMobTarget? PickLeap()
    {
        if (LeapHeight < GardenBossConfig.LeapLeastHeight) return null;
        var first = Random.Next(Fighters.Count);
        for (var i = 0; i < Fighters.Count; i++)
        {
            var fighter = Fighters[(first + i) % Fighters.Count];
            if (Vector2.Distance(LandingFor(Flat(fighter)), Flat(fighter)) < GardenBossConfig.LeapRadius) return fighter;
        }
        return null;
    }

    // Where a leap at a spot ends: as near it as open floor, its reach and the pillars on the way let it
    private Vector2 LandingFor(Vector2 spot)
    {
        var offset = Arena.Clamp(spot, GardenBossConfig.LeapRoom) - _stag.Ground;
        var distance = offset.Length();
        if (distance < 0.01f) return _stag.Ground;
        return _stag.Ground + offset / distance * Arena.Run(_stag.Ground, offset / distance,
            MathF.Min(distance, GardenBossConfig.LeapMaxBlocks), GardenBossConfig.LeapRoom, out _);
    }

    private void Crouch()
    {
        _sinceLeap = 0;
        Stand();
        _stag.Begin(AntlerMove.Leap);
        _timer = _stag.SecondsTo(AntlerMove.Leap, AntleredOne.LeaveEvent);
        _stage = Stage.Crouching;
    }

    // It leaves the floor: where it lands is settled and marked now, and with it the wave and the boulders its landing
    // brings. Whoever it crouched for may be gone; then it comes down where it stands
    private void Spring()
    {
        var landing = Arena.OnFloor(LandingFor(_focus != null && Holds(_focus) ? Flat(_focus) : _stag.Ground));
        var seconds = _stag.LeapSeconds;
        _flight = (landing - Arena.OnFloor(_stag.Ground)) / seconds;
        _stag.Lay(GardenMark.Landing(landing, LeapHeight, GardenBossConfig.LeapRadius, seconds));
        BoulderFall.Lay(_stag, Arena, Fighters, landing, seconds, GardenBossConfig.At(GardenBossConfig.LeapBoulders, Pace), Random);
        _stage = Stage.Leaping;
        Fly();
    }

    // Along the arc of its mark until that struck; then it stands there while its clip gets up
    private void Fly()
    {
        if (_stag.Landing is { } landing)
        {
            _stag.Carry(landing.LeapPoint(_flight), _flight);
            _from = new Vector2(landing.Origin.X, landing.Origin.Z);
            return;
        }
        _stag.Place(_from, Vector2.Zero);
        if (Fighters.Count > 0) TakeNextFocus();
        _stage = Stage.Acting;
    }

    // --- The charge ---

    // Marks the lane from where it stands along its heading, past its fighter, up to what will stop it; false when there
    // is no room to run
    private bool TryWindCharge()
    {
        if (_focus == null) return false;
        var length = MathF.Min(GardenBossConfig.ChargeMaxBlocks,
            Vector2.Distance(_stag.Ground, Flat(_focus)) + GardenBossConfig.ChargeOvershoot);
        _heading = Heading;
        _run = Arena.Run(_stag.Ground, _heading, length, GardenBossConfig.AntleredClearance, out _crashes);
        if (_run < LeastRun) return false;

        Stand();
        _from = _stag.Ground;
        _traveled = 0f;
        _stag.Begin(AntlerMove.Paw);
        _timer = _stag.SecondsTo(AntlerMove.Paw, AntleredOne.GoEvent);
        _lane = _stag.Lay(GardenMark.Lane(Arena.OnFloor(_from), AngleOf(_heading), _run + GardenBossConfig.ChargeBodyBlocks,
            GardenBossConfig.ChargeHalfWidth, _timer, _run / Speed));
        _stage = Stage.Winding;
        return true;
    }

    private float Speed => GardenBossConfig.At(GardenBossConfig.ChargeSpeed, Pace);

    private void Charge(float deltaTime)
    {
        _traveled = MathF.Min(_run, _traveled + Speed * deltaTime);
        var over = _traveled >= _run;
        _stag.Place(_from + _heading * _traveled, over ? Vector2.Zero : _heading * Speed);
        if (!over) return;

        _stag.Lift(_lane);
        _stag.Charging = false;
        if (Fighters.Count > 0) TakeNextFocus();
        if (!_crashes)
        {
            Act(AntlerMove.Skid);
            return;
        }
        _stag.Stuck = true;
        _stag.Begin(AntlerMove.Crash);
        _stage = Stage.Stuck;
        _timer = GardenBossConfig.At(GardenBossConfig.StuckSeconds, Pace);
        _behind = 0f;
        BoulderFall.Lay(_stag, Arena, Fighters, Arena.OnFloor(_stag.Ground + _heading * GardenBossConfig.ChargeBodyBlocks),
            GardenBossConfig.CrashWaveLeadSeconds, GardenBossConfig.At(GardenBossConfig.CrashBoulders, Pace), Random);
    }
}
