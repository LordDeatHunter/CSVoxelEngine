using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.BossMarks;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>
/// How each of the pharaoh's moves goes, on the authoritative side: his clip, and on its beats the marks it lays and where his
/// body goes. Every blow is a mark laid at least <see cref="PharaohMovesConfig.LeastLead"/> before it lands. A move that is
/// broken off (a stagger, the crack of the mask) takes back what it had only announced. When to use which is
/// <see cref="PharaohCombat"/>'s. GL-free.
/// </summary>
internal sealed class PharaohMoves(Pharaoh body, PharaohArena arena, MarkLedger<PharaohMark> marks)
{
    private const float BodyMargin = 0.9f;

    private readonly List<(float At, Action Do)> _beats = [];
    private readonly List<int> _laid = [];
    private readonly List<Vector3> _spots = [];
    private readonly List<(int Mark, FighterTrack Prey)> _hunts = [];
    private float _clock;
    private int _count;
    private bool _orb;
    private bool _spin;

    /// <summary>The dice of the fight; a test seeds its own.</summary>
    public Random Random { get; set; } = Random.Shared;

    /// <summary>The orbs let fly since they were last taken.</summary>
    public List<PharaohShot> Shots { get; } = [];

    /// <summary>Whether the crook just called the guards.</summary>
    public bool CallsGuards { get; set; }

    /// <summary>The move under way, or the last one.</summary>
    public PharaohMove Current { get; private set; } = PharaohMove.Stand;

    /// <summary>Whether a move is under way.</summary>
    public bool IsBusy => _beats.Count > 0 || body.Animation.IsActionPlaying;

    /// <summary>Whom the scarabs of a mark run after, or null.</summary>
    public FighterTrack? PreyOf(int mark)
    {
        foreach (var (id, prey) in _hunts)
            if (id == mark) return prey;
        return null;
    }

    /// <summary>One frame of the move under way. True when something else (a stagger, the rage's start) broke it off.</summary>
    public bool Update(float deltaTime)
    {
        _hunts.RemoveAll(hunt => !IsLive(hunt.Mark));
        if (_count != 0 && body.AttackCount != _count)
        {
            Cancel();
            return true;
        }
        _clock += deltaTime;
        while (_beats.Count > 0 && _beats[0].At <= _clock)
        {
            var beat = _beats[0].Do;
            _beats.RemoveAt(0);
            beat();
        }
        if (!IsBusy) body.Settle();
        return false;
    }

    /// <summary>Breaks the move under way off, with everything it only announced and what hangs on him holding it (the storm,
    /// the khopesh in the air).</summary>
    public void Cancel()
    {
        _beats.Clear();
        foreach (var id in _laid)
            if (Find(id) is { } mark && (!mark.IsRunning || mark.Kind is PharaohMarkKind.Storm or PharaohMarkKind.Blade))
                marks.Lift(id);
        _laid.Clear();
        _count = 0;
        body.Settle();
    }

    /// <summary>Starts <paramref name="move"/>, meant for <paramref name="prey"/>.</summary>
    public void Start(PharaohMove move, FighterTrack prey, IReadOnlyList<FighterTrack> fighters, ChunkManager chunks)
    {
        _laid.Clear();
        _beats.Clear();
        _clock = 0f;
        Current = move;
        body.Begin(move);
        _count = body.AttackCount;
        Face(prey.Target.Eye);
        switch (move)
        {
            case PharaohMove.Combo or PharaohMove.ComboSpin: Cuts(prey); break;
            case PharaohMove.Curse: Curse(prey, fighters); break;
            case PharaohMove.Summon: At(Beat(Pharaoh.SummonEvent), () => CallsGuards = true); break;
            case PharaohMove.SandStep: SandStep(prey, chunks); break;
            case PharaohMove.Pull: Pull(prey); break;
            case PharaohMove.Throw: Throw(prey); break;
            case PharaohMove.Obelisks: Obelisks(); break;
            case PharaohMove.Scarabs: Scarabs(prey, fighters); break;
            case PharaohMove.Storm: Storm(fighters); break;
            case PharaohMove.Judgment: Judgment(); break;
            case PharaohMove.Ward: At(Beat(Pharaoh.RaiseEvent), body.RaiseWard); break;
        }
    }

    /// <summary>The combo's two endings, by turns.</summary>
    public PharaohMove NextCombo() => (_spin = !_spin) ? PharaohMove.Combo : PharaohMove.ComboSpin;

    // --- The moves ---

    private void Cuts(FighterTrack prey)
    {
        var first = Beat(Pharaoh.ImpactEvent);
        var second = Beat(Pharaoh.ImpactEvent, 1);
        var third = Beat(Pharaoh.ImpactEvent, 2);
        Cut(prey, first);
        At(first, () => Cut(prey, second - first));
        At(second, () =>
        {
            var yaw = Face(prey.Target.Eye);
            if (Current == PharaohMove.ComboSpin)
                Lay(PharaohMark.Disc(PharaohMarkKind.Spin, body.Feet, PharaohMovesConfig.SpinRadius, third - second));
            else
                Lay(PharaohMark.Strip(PharaohMarkKind.Cleave, body.Feet, yaw, PharaohMovesConfig.CleaveLength,
                    PharaohMovesConfig.CleaveHalfWidth, third - second));
        });
    }

    // A step toward them, and the fan of floor the blade goes over from there
    private void Cut(FighterTrack prey, float lead)
    {
        var yaw = Face(prey.Target.Eye);
        var gap = Flat(prey.Target.Eye - body.Position).Length() - 1.7f;
        var step = Math.Clamp(gap, 0f, PharaohMovesConfig.CutStepSpeed * lead);
        body.Stride(PharaohMark.DirectionOf(yaw) * (step / lead), lead);
        Lay(PharaohMark.Sector(PharaohMarkKind.Cut, body.Feet + PharaohMark.DirectionOf(yaw) * (step * 0.8f), yaw,
            PharaohMovesConfig.CutReach, PharaohMovesConfig.CutHalfAngle, lead));
    }

    private void Curse(FighterTrack prey, IReadOnlyList<FighterTrack> fighters)
    {
        var orb = _orb;
        _orb = !_orb;
        At(Beat(Pharaoh.ReleaseEvent), () =>
        {
            var from = body.CrookPoint;
            Face(prey.Target.Eye);
            if (orb)
            {
                Hunt(from, prey);
                // In his rage a second one, for somebody else if there is anybody
                if (body.Enraged && fighters.Count > 1) Hunt(from, Other(prey, fighters));
                return;
            }
            var to = Vector3.Normalize(RealmMob.ChestOf(prey.Target.Eye) - from + new Vector3(0f, 1e-3f, 0f));
            var count = body.Enraged ? PharaohMovesConfig.RageCurseFan : PharaohMovesConfig.CurseFan;
            for (var i = 0; i < count; i++)
            {
                var aside = Matrix4x4.CreateRotationY((i - (count - 1) * 0.5f) * PharaohMovesConfig.CurseFanStep);
                Shots.Add(new PharaohShot(from, Vector3.TransformNormal(to, aside) * PharaohMovesConfig.CurseSpeed,
                    body.CurseDamage, 4f, null));
            }
        });
    }

    private void Hunt(Vector3 from, FighterTrack prey)
    {
        var to = Vector3.Normalize(RealmMob.ChestOf(prey.Target.Eye) - from + new Vector3(0f, 1e-3f, 0f));
        Shots.Add(new PharaohShot(from, to * PharaohMovesConfig.OrbSpeed, body.CurseDamage, PharaohMovesConfig.OrbSeconds,
            prey.Target));
    }

    // Down into the sand, over the floor as sand, and up out of it beside them, his blade already going round
    private void SandStep(FighterTrack prey, ChunkManager chunks)
    {
        var falls = Beat(Pharaoh.DissolveEvent);
        var forms = Beat(Pharaoh.FormEvent);
        var strikes = Beat(Pharaoh.ImpactEvent);
        At(falls, () =>
        {
            var lead = strikes - falls;
            var landing = LandingBeside(Ahead(prey, lead), chunks);
            Lay(PharaohMark.Disc(PharaohMarkKind.Landing, landing, PharaohMovesConfig.LandingRadius, lead));
            body.RunAsSand(landing, forms - falls);
        });
        At(forms, () =>
        {
            body.TakeForm();
            Face(prey.Target.Eye);
        });
    }

    // The free place for his body nearest his way there; over their head when they left him none
    private Vector3 LandingBeside(Vector3 at, ChunkManager chunks)
    {
        var half = new Vector3(PyramidMobConfig.PharaohHalfExtent, PyramidMobConfig.PharaohHeight * 0.5f,
            PyramidMobConfig.PharaohHalfExtent);
        var start = PharaohMark.YawOf(body.Position - at);
        for (var turn = 0; turn < 8; turn++)
        {
            var angle = start + (turn % 2 == 0 ? 1f : -1f) * ((turn + 1) / 2) * MathF.Tau / 8f;
            var spot = arena.Clamp(at + PharaohMark.DirectionOf(angle) * PharaohMovesConfig.LandingBeside, BodyMargin) with { Y = at.Y };
            if (!BoxSweep.IsColliding(spot + new Vector3(0f, half.Y + 0.02f, 0f), half, chunks)) return spot;
        }
        return at;
    }

    private void Pull(FighterTrack prey)
    {
        var lead = Beat(Pharaoh.ImpactEvent);
        var yaw = Face(Ahead(prey, lead));
        var length = MathF.Max(3f, arena.ToWall(body.Position, PharaohMark.DirectionOf(yaw)));
        Lay(PharaohMark.Strip(PharaohMarkKind.Crook, body.Feet with { Y = prey.GroundY }, yaw, length,
            PharaohMovesConfig.CrookHalfWidth, lead));
    }

    private void Throw(FighterTrack prey)
    {
        var lead = Beat(Pharaoh.ReleaseEvent);
        var yaw = Face(Ahead(prey, lead + 0.3f));
        var forward = PharaohMark.DirectionOf(yaw);
        var length = Math.Clamp(arena.ToWall(body.Position, forward) - 0.6f, 4f, PharaohMovesConfig.BladeReach);
        // Back round the side with more room
        var middle = body.Position + forward * (length * 0.5f);
        var side = new Vector3(-forward.Z, 0f, forward.X);
        var (right, left) = (arena.ToWall(middle, side), arena.ToWall(middle, -side));
        var bow = MathF.Min(PharaohMovesConfig.BladeBow, MathF.Max(right, left) - 1f);
        Lay(PharaohMark.Blade(body.Feet with { Y = prey.GroundY }, yaw, length, right >= left ? bow : -bow, lead));
    }

    private void Obelisks()
    {
        var lead = Beat(Pharaoh.ImpactEvent) + 0.2f;
        const float light = 0.35f;
        const float stands = light + PharaohMovesConfig.BeamLead + PharaohMovesConfig.BeamSeconds + PharaohMovesConfig.ObeliskSinkSeconds;
        PickSpots(body.Enraged ? PharaohMovesConfig.RageObelisks : PharaohMovesConfig.Obelisks);
        var spots = _spots.ToArray();
        foreach (var spot in spots) Lay(PharaohMark.Obelisk(spot, lead, stands));
        var turning = body.Enraged;
        At(lead + light, () =>
        {
            var turn = Random.Next(2) == 0 ? PharaohMovesConfig.RayTurn : -PharaohMovesConfig.RayTurn;
            for (var i = 0; i < spots.Length; i++)
            {
                var across = Flat(spots[(i + 1) % spots.Length] - spots[i]);
                if (turning) Lay(PharaohMark.Beam(spots[i], Random.NextSingle() * MathF.Tau, PharaohMovesConfig.RayLength, turn));
                else Lay(PharaohMark.Beam(spots[i], PharaohMark.YawOf(across), across.Length(), 0f));
            }
        });
    }

    // Places for so many obelisks on the open floor between the pillars, apart from each other and from him
    private void PickSpots(int count)
    {
        _spots.Clear();
        for (var tries = 0; tries < 200 && _spots.Count < count; tries++)
        {
            var spot = arena.PointAt(MathUtils.Lerp(3f, arena.Length - 7f, Random.NextSingle()), MathUtils.Lerp(-4.3f, 4.3f, Random.NextSingle()));
            // Later tries make do with less room, so there are always as many as called for
            var apart = PharaohMovesConfig.ObeliskSpacing * (1f - tries / 400f);
            if (Flat(spot - body.Position).Length() < 2f || _spots.Exists(other => Vector3.Distance(other, spot) < apart)) continue;
            _spots.Add(spot);
        }
    }

    private void Scarabs(FighterTrack prey, IReadOnlyList<FighterTrack> fighters)
    {
        Pour(prey, 1f);
        if (body.Enraged) Pour(Other(prey, fighters), -1f);
    }

    // Out of the side wall far from them, some way up or down the hall
    private void Pour(FighterTrack prey, float side)
    {
        var (along, across) = arena.Locate(prey.Ground);
        var wall = (across > 0f ? -1f : 1f) * side * (arena.HalfWidth - 0.8f);
        var from = arena.PointAt(Math.Clamp(along + (Random.NextSingle() - 0.5f) * 8f, 2f, arena.Length - 2f), wall);
        // Never right beside somebody
        if (Flat(from - prey.Ground).Length() < 5f) from = arena.PointAt(along > arena.Length * 0.5f ? 2f : arena.Length - 2f, wall);
        _hunts.Add((Lay(PharaohMark.Swarm(from, PharaohMark.YawOf(prey.Ground - from))), prey));
    }

    // The eye opens between the middle of the hall and the fighters, and wanders to him
    private void Storm(IReadOnlyList<FighterTrack> fighters)
    {
        var middle = Vector3.Zero;
        foreach (var fighter in fighters) middle += fighter.Ground / fighters.Count;
        var eye = arena.Clamp(Vector3.Lerp(arena.Center, middle, 0.45f), PharaohMovesConfig.StormEyeRadius + 0.6f);
        Lay(PharaohMark.Storm(eye, PharaohMark.YawOf(body.Position - eye)));
    }

    private void Judgment()
    {
        var rises = Beat(Pharaoh.ImpactEvent) + 0.2f;
        const float flares = PharaohMovesConfig.JudgmentFirstLead
            + (PharaohMovesConfig.JudgmentFlares - 1) * PharaohMovesConfig.JudgmentNextLead;
        PickSpots(PharaohMovesConfig.RageObelisks);
        foreach (var spot in _spots) Lay(PharaohMark.Obelisk(spot, rises, flares - rises + PharaohMovesConfig.ObeliskSinkSeconds + 0.4f));
        var spots = _spots.ToArray();
        Vector3? before = null;
        for (var flare = 0; flare < PharaohMovesConfig.JudgmentFlares; flare++)
        {
            var under = PickSun(spots, before);
            before = under;
            var lead = flare == 0 ? PharaohMovesConfig.JudgmentFirstLead : PharaohMovesConfig.JudgmentNextLead;
            At(flare == 0 ? 0f : PharaohMovesConfig.JudgmentFirstLead + (flare - 1) * PharaohMovesConfig.JudgmentNextLead,
                () => Lay(PharaohMark.Judgment(under, arena.Height - 0.5f, arena.Length + arena.HalfWidth, lead)));
        }
    }

    // Under the ceiling where every obelisk throws a shadow of its own, and somewhere else than the last time
    private Vector3 PickSun(Vector3[] spots, Vector3? before)
    {
        var best = arena.Center;
        var bestApart = -1f;
        for (var tries = 0; tries < 60; tries++)
        {
            var sun = arena.PointAt(MathUtils.Lerp(3f, arena.Length - 3f, Random.NextSingle()),
                (Random.NextSingle() * 2f - 1f) * (arena.HalfWidth - 3f));
            if (before is { } last && Vector3.Distance(last, sun) < 4f) continue;
            if (Array.Exists(spots, spot => Vector3.Distance(spot, sun) < PharaohMovesConfig.JudgmentSunClear)) continue;
            var apart = MathF.PI;
            for (var a = 0; a < spots.Length; a++)
            for (var b = a + 1; b < spots.Length; b++)
                apart = MathF.Min(apart, MathF.Abs(MathF.IEEERemainder(
                    PharaohMark.YawOf(spots[a] - sun) - PharaohMark.YawOf(spots[b] - sun), MathF.Tau)));
            if (apart <= bestApart) continue;
            bestApart = apart;
            best = sun;
        }
        return best;
    }

    // --- Helpers ---

    // Where they will be in so many seconds if they go on, or somewhere on the way: who only runs straight is met, who
    // turns is not, and he does not always guess alike
    private Vector3 Ahead(FighterTrack prey, float seconds)
    {
        var velocity = Flat(prey.Target.Velocity);
        var speed = velocity.Length();
        if (speed > 12f) velocity *= 12f / speed;
        var at = prey.Ground + velocity * (seconds * MathUtils.Lerp(0.35f, 1f, Random.NextSingle()));
        return arena.Contains(at) ? at : arena.Clamp(at, 0.4f) with { Y = prey.GroundY };
    }

    private FighterTrack Other(FighterTrack prey, IReadOnlyList<FighterTrack> fighters)
    {
        if (fighters.Count < 2) return prey;
        var other = fighters[Random.Next(fighters.Count)];
        return ReferenceEquals(other, prey) ? fighters[(IndexOf(fighters, prey) + 1) % fighters.Count] : other;
    }

    private static int IndexOf(IReadOnlyList<FighterTrack> fighters, FighterTrack one)
    {
        for (var i = 0; i < fighters.Count; i++)
            if (ReferenceEquals(fighters[i], one)) return i;
        return 0;
    }

    private float Face(Vector3 at)
    {
        var to = Flat(at - body.Position);
        var yaw = to.LengthSquared() > 1e-4f ? PharaohMark.YawOf(to) : PharaohMark.YawOf(body.Heading);
        body.Aim = PharaohMark.DirectionOf(yaw);
        return yaw;
    }

    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };

    private int Lay(in PharaohMark mark)
    {
        var id = marks.Lay(mark);
        _laid.Add(id);
        return id;
    }

    private PharaohMark? Find(int id)
    {
        for (var i = 0; i < marks.Live.Count; i++)
            if (marks.Live[i].Id == id) return marks.Live[i];
        return null;
    }

    private bool IsLive(int id) => Find(id) != null;

    private float Beat(string eventName, int nth = 0) => body.EventSeconds(Current, eventName, nth);

    private void At(float seconds, Action act) => _beats.Add((seconds, act));
}
