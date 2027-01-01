using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Core;
using VoxelEngine.Entities.BossMarks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>
/// The pharaoh's fight, on the authoritative side only (singleplayer and the server): who fights him, when he does which of his
/// moves (<see cref="PharaohMoves"/>) to whom, the marks at work (<see cref="PharaohStrikes"/>), the scarabs and the storm's
/// eye as they run, and his ward. In reach he cuts; every so often comes one of his great works, one at a time. Nobody gets
/// to stand off: whoever has kept out of his reach for longer than his patience (<see cref="FighterTrack"/>), be there
/// another at his feet or not, gets a move meant for them, and the longer that goes on the sooner the next. Much damage from
/// afar raises the ward. Each <see cref="Update"/> leaves what it did for the manager: <see cref="Blows"/>, the orbs
/// (<see cref="Shots"/>) and the call for the guards (<see cref="CallsGuards"/>). GL-free.
/// </summary>
internal sealed class PharaohCombat
{
    // The rest after a move in which he only walks: the opening
    private const float ShortRest = 0.45f;
    private const float LongRest = 1f;
    private const float GreatRest = 1.6f;
    // How long scarabs a flame caught still run: long enough that every client sees them burn
    private const float BurnSeconds = 0.25f;

    private static readonly PharaohMove[] Answers =
        [PharaohMove.SandStep, PharaohMove.Pull, PharaohMove.Throw, PharaohMove.Curse, PharaohMove.Scarabs];

    private readonly Pharaoh _body;
    private readonly PharaohArena _arena;
    private readonly MarkLedger<PharaohMark> _marks;
    private readonly PharaohStrikes _strikes;
    private readonly PharaohMoves _moves;
    private readonly PharaohWard _ward;
    private readonly List<FighterTrack> _fighters = [];
    private readonly List<PharaohMove> _works = [];
    private readonly List<PharaohMove> _choices = [];
    private float _rest;
    private float _nextWork = PharaohMovesConfig.FirstWorkSeconds;
    private float _curseCooldown = 1.5f;
    private bool _busy;
    private bool _guardsSleep = true;
    private bool _raged;
    private bool _judges;
    private bool _answeredLast;
    private bool _chained;
    private PharaohMove _lastAnswer;
    private PharaohMove? _ordered;
    private bool _obeys;

    public PharaohCombat(Pharaoh body, PharaohArena arena, MarkLedger<PharaohMark> marks)
    {
        _body = body;
        _arena = arena;
        _marks = marks;
        _strikes = new PharaohStrikes(body, marks);
        _moves = new PharaohMoves(body, arena, marks);
        _ward = new PharaohWard(body);
    }

    /// <summary>The dice of the fight; a test seeds its own.</summary>
    public Random Random
    {
        get => _moves.Random;
        set => _moves.Random = value;
    }

    /// <summary>The blows the most recent <see cref="Update"/> landed, at most one a fighter.</summary>
    public IReadOnlyList<PharaohBlow> Blows => _strikes.Blows;

    /// <summary>The orbs the most recent <see cref="Update"/> let fly.</summary>
    public IReadOnlyList<PharaohShot> Shots => _moves.Shots;

    /// <summary>Whether the most recent <see cref="Update"/> called the chamber's guards.</summary>
    public bool CallsGuards => _moves.CallsGuards;

    /// <summary>Everybody he fights now.</summary>
    public IReadOnlyList<FighterTrack> Fighters => _fighters;

    /// <summary>Makes <paramref name="move"/> his next one; from the first order on he does nothing of his own accord and
    /// his dice fall the same every time (a scenario films one move at a time).</summary>
    public void Order(PharaohMove move)
    {
        _ordered = move;
        _obeys = true;
        Random = new Random(1);
    }

    /// <summary>One frame against <paramref name="targets"/>.</summary>
    public void Update(float deltaTime, IReadOnlyList<IMobTarget> targets, ChunkManager chunks)
    {
        _strikes.Blows.Clear();
        _moves.Shots.Clear();
        _moves.CallsGuards = false;
        if (_body.IsSeated || _body.IsHeld || _body.IsDying) return;
        Gather(deltaTime, targets);
        if (_fighters.Count == 0)
        {
            _moves.Cancel();
            _marks.Clear();
            return;
        }

        _strikes.Run(deltaTime, _fighters);
        Steer(deltaTime, chunks);
        _ward.Update(deltaTime, _fighters, _moves.Shots);
        if (_moves.Update(deltaTime)) _busy = false;
        Choose(deltaTime, chunks);
    }

    /// <summary>The chamber's sarcophagi were called: the crook calls nobody again, and when <paramref name="any"/> did not
    /// answer something else comes at once.</summary>
    public void GuardsCalled(bool any)
    {
        _guardsSleep = false;
        if (!any) _nextWork = 0f;
    }

    // Every living target in the hall, with what is remembered of them; one no blow can hurt only when nobody else is there
    private void Gather(float deltaTime, IReadOnlyList<IMobTarget> targets)
    {
        var mortal = false;
        for (var t = 0; t < targets.Count; t++) mortal |= !targets[t].IsImmune && IsHere(targets[t]);
        _fighters.RemoveAll(track => !Listed(targets, track.Target) || !IsHere(track.Target) || (mortal && track.Target.IsImmune));
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (!IsHere(target) || (mortal && target.IsImmune) || _fighters.Exists(track => ReferenceEquals(track.Target, target))) continue;
            _fighters.Add(new FighterTrack(target, _arena.Door.Y));
        }
        foreach (var track in _fighters) track.Tick(deltaTime, _arena.Door.Y, InReach(track));
    }

    private bool IsHere(IMobTarget target) => target is { IsDead: false, InScene: false } && _arena.Contains(target.Eye);

    private static bool Listed(IReadOnlyList<IMobTarget> targets, IMobTarget target)
    {
        for (var t = 0; t < targets.Count; t++)
            if (ReferenceEquals(targets[t], target)) return true;
        return false;
    }

    private bool InReach(FighterTrack track) =>
        DistanceTo(track) <= PharaohMovesConfig.ReachBlocks
        && MathF.Abs(track.Feet.Y - _body.Feet.Y) <= PharaohMovesConfig.ReachHeight;

    private float DistanceTo(FighterTrack track) =>
        Vector2.Distance(new Vector2(track.Target.Eye.X, track.Target.Eye.Z), new Vector2(_body.Position.X, _body.Position.Z));

    // --- What runs by itself ---

    private void Steer(float deltaTime, ChunkManager chunks)
    {
        for (var i = 0; i < _marks.Live.Count; i++)
        {
            var mark = _marks.Live[i];
            if (mark.Kind == PharaohMarkKind.Swarm) _marks.Replace(Chase(mark, deltaTime, chunks));
            else if (mark is { Kind: PharaohMarkKind.Storm, IsRunning: true }) _marks.Replace(Wander(mark, deltaTime));
        }
    }

    // The scarabs turn slowly after their prey and climb to whatever it stands on; a flame ends them
    private PharaohMark Chase(in PharaohMark mark, float deltaTime, ChunkManager chunks)
    {
        if (!mark.IsRunning) return mark;
        if (Burns(mark.Origin, chunks)) return mark with { Left = MathF.Min(mark.Left, BurnSeconds) };
        var prey = _moves.PreyOf(mark.Id) is { } known && _fighters.Contains(known) ? known : Nearest();
        var to = prey.Ground - mark.Origin;
        var yaw = Turned(mark.Yaw, PharaohMark.YawOf(to), PharaohMovesConfig.SwarmTurnRate * deltaTime);
        var near = new Vector2(to.X, to.Z).Length() < 3f;
        var climb = PharaohMovesConfig.SwarmClimbSpeed * deltaTime;
        var y = mark.Origin.Y + Math.Clamp((near ? prey.GroundY : _arena.Door.Y) - mark.Origin.Y, -climb, climb);
        return mark with { Yaw = yaw, Origin = _arena.Clamp(mark.Origin, 0.6f) with { Y = y } };
    }

    /// <summary>Whether a block that warms (a brazier, a torch, a fire) is near enough to <paramref name="at"/> to set the
    /// scarabs there alight.</summary>
    public static bool Burns(Vector3 at, ChunkManager chunks)
    {
        const float reach = PharaohMovesConfig.SwarmBurnBlocks;
        var (x0, y0, z0) = (at - new Vector3(reach, 0.5f, reach)).BlockCell();
        var (x1, y1, z1) = (at + new Vector3(reach, 1.6f, reach)).BlockCell();
        for (var x = x0; x <= x1; x++)
        for (var y = y0; y <= y1; y++)
        for (var z = z0; z <= z1; z++)
        {
            if (BlockType.ById[chunks.GetBlockGlobal(x, y, z)] is not { WarmRadius: > 0 }) continue;
            var (dx, dz) = (x + 0.5f - at.X, z + 0.5f - at.Z);
            if (dx * dx + dz * dz <= reach * reach) return true;
        }
        return false;
    }

    // The eye drifts to him, over him and on, and turns back from the walls
    private PharaohMark Wander(in PharaohMark mark, float deltaTime)
    {
        const float margin = PharaohMovesConfig.StormEyeRadius + 0.3f;
        var goal = mark.Run01 < 0.55f ? _body.Position : _arena.Center;
        var yaw = Turned(mark.Yaw, PharaohMark.YawOf(goal - mark.Origin), 0.7f * deltaTime);
        return mark with { Yaw = yaw, Origin = _arena.Clamp(mark.Origin, margin) with { Y = mark.Origin.Y } };
    }

    private static float Turned(float from, float to, float most) =>
        from + Math.Clamp(MathF.IEEERemainder(to - from, MathF.Tau), -most, most);

    // --- What he does next ---

    private void Choose(float deltaTime, ChunkManager chunks)
    {
        // His rage hurries everything
        var hurry = _body.Enraged ? deltaTime / PyramidMobConfig.PharaohRageCooldownFactor : deltaTime;
        _nextWork -= hurry;
        _curseCooldown -= hurry;
        if (_body.Enraged && !_raged) _raged = _judges = true;
        if (_moves.IsBusy)
        {
            _busy = true;
            return;
        }
        if (_busy)
        {
            _busy = false;
            _rest = RestOf(_moves.Current);
            if (Chain(chunks)) return;
        }
        if (_ordered is { } ordered)
        {
            _ordered = null;
            _rest = 0f;
            Begin(ordered, Nearest(), chunks);
            return;
        }
        if (_obeys) return;
        _rest -= hurry;
        _body.Holds = _rest > 0f;
        if (_rest > 0f) return;

        var nearest = Nearest();
        var due = MostNeglected();
        var close = InReach(nearest);
        if (_judges && !WorksAreOn())
        {
            _judges = false;
            Work(PharaohMove.Judgment, nearest, chunks);
        }
        else if (_ward.IsDue(_fighters)) Begin(PharaohMove.Ward, nearest, chunks);
        else if (due != null && !(_answeredLast && close)) Answer(due, chunks);
        else if (_nextWork <= 0f && !WorksAreOn()) Work(NextWork(), due ?? nearest, chunks);
        else if (close) Begin(_moves.NextCombo(), nearest, chunks);
        else if (_curseCooldown <= 0f && Sees(nearest, chunks)) Begin(PharaohMove.Curse, nearest, chunks);
    }

    // In his rage one move can run straight into another: a combo into a sand step, a step into one for somebody else
    private bool Chain(ChunkManager chunks)
    {
        var linked = _moves.Current is PharaohMove.Combo or PharaohMove.ComboSpin or PharaohMove.SandStep;
        if (!_body.Enraged || !linked || _chained || Random.NextSingle() >= PharaohMovesConfig.RageFollowChance)
        {
            _chained = false;
            return false;
        }
        var prey = MostNeglected() ?? _fighters[Random.Next(_fighters.Count)];
        Begin(PharaohMove.SandStep, prey, chunks);
        _chained = true;
        return true;
    }

    private void Answer(FighterTrack prey, ChunkManager chunks)
    {
        _choices.Clear();
        var works = WorksAreOn();
        foreach (var move in Answers)
        {
            if (move == _lastAnswer || (move == PharaohMove.Curse && !Sees(prey, chunks))) continue;
            // Nobody is dragged through a beam or into the scarabs, and the scarabs come one stream at a time
            if (works && move is PharaohMove.Pull or PharaohMove.Scarabs) continue;
            _choices.Add(move);
        }
        _lastAnswer = _choices[Random.Next(_choices.Count)];
        Begin(_lastAnswer, prey, chunks);
        _answeredLast = true;
    }

    private void Work(PharaohMove move, FighterTrack prey, ChunkManager chunks)
    {
        _nextWork = _body.Enraged ? PharaohMovesConfig.RageWorkSeconds : PharaohMovesConfig.WorkSeconds;
        Begin(move, prey, chunks);
    }

    // Each of them once before any comes again
    private PharaohMove NextWork()
    {
        if (_works.Count == 0)
        {
            _works.AddRange([PharaohMove.Obelisks, PharaohMove.Scarabs, PharaohMove.Storm]);
            if (_body.Enraged) _works.Add(PharaohMove.Judgment);
            for (var i = _works.Count - 1; i > 0; i--)
            {
                var j = Random.Next(i + 1);
                (_works[i], _works[j]) = (_works[j], _works[i]);
            }
        }
        if (_guardsSleep) return PharaohMove.Summon;
        var next = _works[^1];
        _works.RemoveAt(_works.Count - 1);
        return next;
    }

    private void Begin(PharaohMove move, FighterTrack prey, ChunkManager chunks)
    {
        _answeredLast = false;
        _body.Holds = false;
        if (move == PharaohMove.Curse) _curseCooldown = PyramidMobConfig.PharaohCurseCooldownSeconds;
        prey.Answered();
        _moves.Start(move, prey, _fighters, chunks);
        _busy = true;
    }

    // Something of his that lasts still stands or runs in the hall
    private bool WorksAreOn()
    {
        for (var i = 0; i < _marks.Live.Count; i++)
            if (_marks.Live[i].Kind is PharaohMarkKind.Obelisk or PharaohMarkKind.Beam or PharaohMarkKind.Swarm
                or PharaohMarkKind.Storm or PharaohMarkKind.Judgment) return true;
        return false;
    }

    private static float RestOf(PharaohMove move) => move switch
    {
        PharaohMove.Storm or PharaohMove.Judgment => GreatRest,
        PharaohMove.Combo or PharaohMove.ComboSpin or PharaohMove.SandStep or PharaohMove.Pull or PharaohMove.Throw => LongRest,
        _ => ShortRest,
    };

    private bool Sees(FighterTrack track, ChunkManager chunks) =>
        !BlockRaycaster.SegmentHitsBlock(_body.EyePoint, RealmMob.ChestOf(track.Target.Eye), chunks);

    private FighterTrack Nearest()
    {
        var nearest = _fighters[0];
        foreach (var track in _fighters)
            if (DistanceTo(track) < DistanceTo(nearest)) nearest = track;
        return nearest;
    }

    private FighterTrack? MostNeglected()
    {
        FighterTrack? most = null;
        foreach (var track in _fighters)
            if (track.Neglect >= track.Patience && (most == null || track.Neglect > most.Neglect)) most = track;
        return most;
    }
}
