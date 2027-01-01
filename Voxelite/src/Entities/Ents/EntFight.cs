using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Particles.Heave;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.Ents;

/// <summary>
/// The <see cref="ForestEnt"/>'s fight, on the authoritative side only (singleplayer and the server), out in the open: it
/// sleeps until somebody strikes it, then follows whoever is within <see cref="ForestEntConfig.FightRadius"/> of its place,
/// never farther from it than its leash. Somebody near gets an arm, brought down or swung round, or a stomp that sends root
/// lines out, or both fists in the ground and two waves to jump; somebody who keeps away, and now and then everybody, gets
/// roots under their feet, acorns on their heads or, within its length, the whole trunk, after which it lies open a moment.
/// Under half its health it rages: faster, with more of everything, and a slam is followed by the other arm. Nobody left, it walks back, roots itself and is whole
/// again. Every blow is a <see cref="GardenMark"/> on the ground as it lies there, announced before it strikes; no attack
/// starts while one of another still waits. It bills nothing itself: each <see cref="Update"/> leaves the frame's
/// <see cref="Blows"/> for the manager, at most one a fighter. GL-free.
/// </summary>
internal sealed class EntFight(ForestEnt ent)
{
    private enum Stage { Stalking, Squaring, Acting, Returning, Settling }

    // How near its place it has to come before it turns and roots itself
    private const float ArrivedBlocks = 0.5f;
    // How far past the walking distance a fighter must be for it to set out again
    private const float SetOutSlack = 0.6f;
    // A wave this near its start, in seconds, belongs to the blow that just landed
    private const float WaveStartSlack = 0.1f;

    private readonly List<IMobTarget> _fighters = [];
    private readonly List<GardenMark> _struck = [];
    // Whom each running wave has already caught
    private readonly List<(int Mark, IMobTarget Target)> _caught = [];
    private Stage _stage;
    private EntMove _planned;
    private IMobTarget? _focus;
    private int _focusTurn;
    private int _nearTurn;
    private int _farTurn;
    private float _timer;
    private float _empty;
    private float _detour;
    private float _detourSide = 1f;
    private int _wavesLeft;
    private float _nextWave;

    /// <summary>The dice of the fight; a test seeds its own.</summary>
    public Random Random { get; set; } = Random.Shared;

    /// <summary>The blows the most recent <see cref="Update"/> landed, for the manager to bill.</summary>
    public List<GardenBlow> Blows { get; } = [];

    // The calm or the raging pace, as an index into the paired tuning
    private int Pace => ent.Raging ? 1 : 0;

    private Vector2 Home => ent.Home is { } home ? new Vector2(home.X, home.Z) : ent.Ground;

    /// <summary>Whether <paramref name="point"/> is near enough to an ent's place at <paramref name="home"/> to fight it from.</summary>
    internal static bool InReach(Vector3 home, Vector3 point) =>
        Vector3.DistanceSquared(home, point) <= ForestEntConfig.FightRadius * ForestEntConfig.FightRadius;

    /// <summary>One frame of the fight against <paramref name="targets"/> on the ground of <paramref name="chunks"/>.</summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        Blows.Clear();
        // Slain in its sleep it only stands up to die
        if (ent.IsDoomed) return;
        Gather(targets);
        RunMarks(deltaTime, chunks);

        if (ent.Dormant)
        {
            if (ent.Sprouting ? ent.Grown < 1f : !ent.Provoked) return;
            ent.FinishSprouting();
            ent.Wake(Math.Max(1, _fighters.Count));
            _empty = 0f;
            _wavesLeft = 0;
            _focus = null;
            Act(EntMove.Rise);
            return;
        }

        _timer -= deltaTime;
        _empty = _fighters.Count > 0 ? 0f : _empty + deltaTime;
        RunWaves(deltaTime, chunks);
        switch (_stage)
        {
            case Stage.Stalking or Stage.Squaring when _fighters.Count == 0:
                ent.Stride = Vector2.Zero;
                if (_empty < ForestEntConfig.ResetSeconds) return;
                ent.ClearMarks();
                _stage = Stage.Returning;
                _timer = ForestEntConfig.ReturnSeconds;
                return;

            case Stage.Stalking or Stage.Squaring when !ent.Raging
                    && ent.Health <= ent.MaxHealth * ForestEntConfig.RageShare:
                ent.Raging = true;
                Act(EntMove.Rage);
                return;

            case Stage.Stalking:
                Stalk(deltaTime);
                return;

            case Stage.Squaring:
                var faces = _focus == null || ent.TurnTo(ent.YawTo(Flat(_focus)), deltaTime);
                if ((faces || _timer <= 0f) && ent.Marks.Count == 0) Strike(_planned, chunks);
                return;

            case Stage.Acting:
                if (!ent.IsResting || _wavesLeft > 0) return;
                if (ent is { Raging: true, Move: EntMove.Slam } && _fighters.Count > 0)
                {
                    // The other arm, at whoever got round the first
                    Aim(EntMove.Backhand, ForestEntConfig.FollowUpSquareSeconds);
                    return;
                }
                _stage = Stage.Stalking;
                _timer = ForestEntConfig.AttackGapSeconds[Pace];
                return;

            case Stage.Returning:
                Return(deltaTime);
                return;

            case Stage.Settling:
                if (!ent.IsResting) return;
                ent.Rest();
                ent.Effects.Clear();
                return;
        }
    }

    // Plays a move, standing still
    private void Act(EntMove move)
    {
        ent.Begin(move);
        _stage = Stage.Acting;
    }

    // --- Who fights ---

    private void Gather(IReadOnlyList<IMobTarget> targets)
    {
        _fighters.Clear();
        if (ent.Home is not { } home) return;
        var mortal = false;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsDead || !InReach(home, FeetOf(target))) continue;
            _fighters.Add(target);
            mortal |= !target.IsImmune;
        }
        // An immune one (a hovering camera) only when nobody else is there
        if (mortal) _fighters.RemoveAll(static target => target.IsImmune);
    }

    private static Vector3 FeetOf(IMobTarget target) => target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);

    private static Vector2 Flat(IMobTarget target) => new(target.Eye.X, target.Eye.Z);

    private static Vector2 Toward(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));

    private void TakeNextFocus() => _focus = _fighters.Count == 0 ? null : _fighters[_focusTurn++ % _fighters.Count];

    // --- Moving ---

    private void Stalk(float deltaTime)
    {
        if (_focus == null || !_fighters.Contains(_focus)) TakeNextFocus();
        var at = Flat(_focus!);
        var distance = Vector2.Distance(at, ent.Ground);
        if (_timer <= 0f && ent.Marks.Count == 0)
        {
            Plan(at, distance);
            return;
        }

        var standing = ent.Stride == Vector2.Zero;
        var near = ForestEntConfig.StalkBlocks + (standing ? SetOutSlack : 0f);
        // No farther from its place than the leash, whoever calls
        var goal = at;
        var away = goal - Home;
        if (away.Length() > ForestEntConfig.LeashRadius) goal = Home + Vector2.Normalize(away) * ForestEntConfig.LeashRadius;
        if (distance <= near || Vector2.Distance(goal, ent.Ground) <= ArrivedBlocks)
        {
            ent.Stride = Vector2.Zero;
            ent.TurnTo(ent.YawTo(at), deltaTime);
            return;
        }
        WalkTo(goal, deltaTime);
    }

    // It walks where it faces, slower the more it still has to turn, and for a while to one side of what it ran into
    private void WalkTo(Vector2 goal, float deltaTime)
    {
        _detour -= deltaTime;
        if (ent.Blocked)
        {
            // Stopped again on its way round: the other side
            if (_detour > 0f) _detourSide = -_detourSide;
            _detour = ForestEntConfig.DetourSeconds;
        }
        var yaw = ent.YawTo(goal);
        if (_detour > 0f) yaw += _detourSide * MathUtils.ToRadians(ForestEntConfig.DetourDegrees);
        ent.TurnTo(yaw, deltaTime);
        var way = new Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw));
        var heading = new Vector2(ent.Heading.X, ent.Heading.Z);
        ent.Stride = heading * MathUtils.Clamp01(Vector2.Dot(way, heading));
    }

    // Back to its place; somebody who comes after it has the fight on again
    private void Return(float deltaTime)
    {
        if (_fighters.Count > 0)
        {
            _stage = Stage.Stalking;
            return;
        }
        if (_timer > 0f && Vector2.Distance(Home, ent.Ground) > ArrivedBlocks)
        {
            WalkTo(Home, deltaTime);
            return;
        }
        ent.Stride = Vector2.Zero;
        if (_timer > 0f && !ent.TurnTo(ent.HomeYaw, deltaTime)) return;
        ent.GoHome();
        ent.Begin(EntMove.Settle);
        _stage = Stage.Settling;
    }

    // --- Attacks ---

    // What it does next, by how far its fighter stands and on which side
    private void Plan(Vector2 at, float distance)
    {
        var far = distance > ForestEntConfig.ArmReach || ++_nearTurn % ForestEntConfig.NearCycle == 0;
        var off = MathF.Abs(MathF.IEEERemainder(ent.YawTo(at) - ent.Facing, MathF.Tau));
        EntMove next;
        if (far)
            next = (_farTurn++ % 3) switch
            {
                0 => EntMove.Grasp,
                1 when distance <= ForestEntConfig.ToppleReach => EntMove.Topple,
                _ => EntMove.Shake,
            };
        else if (off > MathUtils.ToRadians(ForestEntConfig.BehindDegrees)) next = EntMove.Stomp;
        else
            next = (_nearTurn % ForestEntConfig.NearCycle) switch
            {
                1 => EntMove.Slam,
                2 => EntMove.Sweep,
                3 => EntMove.Quake,
                _ => EntMove.Stomp,
            };
        // Only its arms and its fall need it to face anybody
        Aim(next, next is EntMove.Slam or EntMove.Sweep or EntMove.Topple ? ForestEntConfig.SquareSeconds : 0f);
    }

    // Turns toward its fighter for at most so long, then does it
    private void Aim(EntMove move, float seconds)
    {
        _planned = move;
        ent.Stride = Vector2.Zero;
        _stage = Stage.Squaring;
        _timer = seconds;
    }

    // Struck where it stands, marked from the start of its wind-up
    private void Strike(EntMove move, ChunkManager chunks)
    {
        Act(move);
        TakeNextFocus();
        var heading = new Vector2(ent.Heading.X, ent.Heading.Z);
        var yaw = MathF.Atan2(heading.Y, heading.X);
        var impact = ent.SecondsTo(move, move == EntMove.Shake ? ForestEnt.RustleEvent : ForestEnt.ImpactEvent);
        switch (move)
        {
            case EntMove.Slam:
                var under = ent.Ground + heading * ForestEntConfig.SlamAhead;
                ent.Lay(GardenMark.Disc(GardenMarkKind.Slam, GroundAt(under, ent.Feet.Y, chunks) ?? At(under, ent.Feet.Y),
                    ForestEntConfig.SlamRadius, impact));
                return;
            case EntMove.Sweep or EntMove.Backhand:
                ent.Lay(GardenMark.Sector(GardenMarkKind.AntlerSweep, ent.Feet, yaw, ForestEntConfig.SweepReach,
                    MathUtils.ToRadians(ForestEntConfig.SweepHalfAngleDegrees), impact));
                return;
            case EntMove.Stomp:
                ent.Lay(GardenMark.Disc(GardenMarkKind.Slam, ent.Feet, ForestEntConfig.StompRadius, impact));
                var lines = ForestEntConfig.StompLines[Pace];
                for (var line = 0; line < lines; line++) LayRootLine(yaw + MathF.Tau * line / lines, impact, chunks);
                return;
            case EntMove.Topple:
                ent.Lay(GardenMark.Topple(ent.Feet, yaw, ForestEntConfig.ToppleLength, ForestEntConfig.ToppleHalfWidth, impact));
                return;
            case EntMove.Quake:
                var pounded = ent.Ground + heading * ForestEntConfig.QuakeAhead;
                var floor = GroundAt(pounded, ent.Feet.Y, chunks) ?? At(pounded, ent.Feet.Y);
                foreach (var pound in (ReadOnlySpan<float>)[impact, ent.SecondsTo(move, ForestEnt.PoundEvent)])
                {
                    ent.Lay(GardenMark.Disc(GardenMarkKind.Slam, floor, ForestEntConfig.QuakeRadius, pound));
                    ent.Lay(GardenMark.Wave(floor, 0f, MathF.PI, ForestEntConfig.QuakeRadius, ForestEntConfig.QuakeReach[Pace], pound));
                }
                return;
            case EntMove.Grasp:
                _wavesLeft = ForestEntConfig.GraspWaves[Pace];
                _nextWave = MathF.Max(0f, impact - ForestEntConfig.GraspAnnounceSeconds[Pace]);
                return;
            case EntMove.Shake:
                LayAcorns(impact + ForestEntConfig.AcornLeadSeconds, chunks);
                return;
        }
    }

    // A line of roots runs out from under it until something stands in its way
    private void LayRootLine(float yaw, float impact, ChunkManager chunks)
    {
        const float length = ForestEntConfig.StompSegmentLength;
        for (var segment = 0; segment < ForestEntConfig.StompSegments; segment++)
        {
            var start = ent.Ground + Toward(yaw) * (ForestEntConfig.StompRadius + segment * length);
            if (GroundAt(start + Toward(yaw) * (length * 0.5f), ent.Feet.Y, chunks) is not { } ground) return;
            ent.Lay(GardenMark.Spoke(At(start, ground.Y), yaw, length, ForestEntConfig.StompSegmentHalfWidth,
                impact + ForestEntConfig.StompRootSeconds + segment * ForestEntConfig.StompStepSeconds));
        }
    }

    // While its hands are in the ground a root comes up under every fighter, wave after wave
    private void RunWaves(float deltaTime, ChunkManager chunks)
    {
        if (_wavesLeft == 0 || (_nextWave -= deltaTime) > 0f) return;
        _wavesLeft--;
        _nextWave = ForestEntConfig.GraspGapSeconds[Pace];
        foreach (var fighter in _fighters)
            if (GroundAt(Flat(fighter), FeetOf(fighter).Y, chunks) is { } ground)
                ent.Lay(GardenMark.Disc(GardenMarkKind.RootWhip, ground, ForestEntConfig.GraspRadius,
                    ForestEntConfig.GraspAnnounceSeconds[Pace]));
    }

    // The first acorns on fighters, at the most half of them, the others anywhere round it
    private void LayAcorns(float first, ChunkManager chunks)
    {
        var count = ForestEntConfig.Acorns[Pace];
        for (var i = 0; i < count; i++)
        {
            var aimed = i < Math.Min(_fighters.Count, count / 2);
            var at = aimed
                ? Flat(_fighters[i])
                : ent.Ground + Toward(Random.NextSingle() * MathF.Tau) * (ForestEntConfig.AcornSpread * MathF.Sqrt(Random.NextSingle()));
            if (GroundAt(at, aimed ? FeetOf(_fighters[i]).Y : ent.Feet.Y, chunks) is { } ground)
                ent.Lay(GardenMark.Boulder(ground, ForestEntConfig.AcornDrop, first + i * ForestEntConfig.AcornGapSeconds));
        }
    }

    private static Vector3 At(Vector2 point, float height) => new(point.X, height, point.Y);

    // The top of the ground at a point, near the height of somebody's feet; null where a wall or a drop is
    private static Vector3? GroundAt(Vector2 point, float feet, ChunkManager chunks) =>
        GroundHeave.TryFindGround(chunks, MathUtils.FloorToInt(point.X), MathUtils.FloorToInt(point.Y),
            MathUtils.FloorToInt(feet + 1.05f), out var y, out _)
            ? At(point, y + 1f)
            : null;

    // --- Strikes ---

    private void RunMarks(float deltaTime, ChunkManager chunks)
    {
        foreach (var mark in ent.Marks)
            if (mark.Kind == GardenMarkKind.Shockwave && mark.Left - deltaTime < mark.Run) Pass(mark, mark.After(deltaTime), chunks);

        _struck.Clear();
        ent.RunMarks(deltaTime, _struck);
        foreach (var mark in _struck)
        {
            _caught.RemoveAll(caught => caught.Mark == mark.Id);
            if (!mark.StrikesAtEnd) continue;
            foreach (var fighter in _fighters)
                if (mark.Covers(fighter.Eye) && InBand(mark, fighter))
                {
                    Land(mark, fighter);
                    if (mark.Kind == GardenMarkKind.Slam) SpareStartingWaves(fighter);
                }
        }
    }

    // Whoever the fists themselves hit does not get the wave they start on top
    private void SpareStartingWaves(IMobTarget fighter)
    {
        foreach (var mark in ent.Marks)
            if (mark.Kind == GardenMarkKind.Shockwave && mark.Left <= mark.Run + WaveStartSlack) _caught.Add((mark.Id, fighter));
    }

    // A wave catches each fighter once, by the ground they stand on: out here it is not level
    private void Pass(in GardenMark was, in GardenMark now, ChunkManager chunks)
    {
        foreach (var fighter in _fighters)
        {
            var feet = FeetOf(fighter);
            var floor = GroundAt(Flat(fighter), feet.Y, chunks)?.Y ?? now.Origin.Y;
            var id = now.Id;
            if (!InBand(now, fighter) || !now.WaveCaught(was, feet, floor, fighter.IsGrounded)
                || _caught.Exists(caught => caught.Mark == id && ReferenceEquals(caught.Target, fighter))) continue;
            _caught.Add((id, fighter));
            Land(now, fighter);
        }
    }

    // Whether a fighter's feet are near enough the height of the marked ground
    private static bool InBand(in GardenMark mark, IMobTarget fighter)
    {
        var height = FeetOf(fighter).Y - mark.Origin.Y;
        return height >= -GardenBossConfig.BandBelow && height <= GardenBossConfig.BandAbove;
    }

    // Of several marks that catch a fighter in one frame only the hardest lands
    private void Land(in GardenMark mark, IMobTarget fighter)
    {
        var (damage, kind, speed, lift) = EntBlows.Of(mark.Kind);
        var from = mark.Kind is GardenMarkKind.AntlerSweep or GardenMarkKind.Topple ? ent.Position : mark.Center;
        var blow = new GardenBlow(fighter, damage, kind, from, speed, lift);
        var landed = Blows.FindIndex(other => ReferenceEquals(other.Target, fighter));
        if (landed < 0) Blows.Add(blow);
        else if (damage > Blows[landed].Damage) Blows[landed] = blow;
    }
}
