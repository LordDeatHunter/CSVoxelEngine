using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// What the Lost Garden's two bosses share: the body, the same on the authoritative side and on a client's mirror. Its
/// clips are counted with the attacks, so a mirror plays each; its state rides its entity entry (<see cref="PackNet"/>:
/// the players its pool is scaled to, asleep, its stance); its live ground marks (<see cref="Marks"/>) ride entries of
/// their own and pose everything its attacks raise from the floor or drop from the ceiling (<see cref="GardenProps"/>).
/// What it does when is its <see cref="GardenFight"/>'s, built with its hall (<see cref="Enter"/>) on the authoritative
/// side only. Nothing shoves it and nothing but its fight moves it. Main thread only.
/// </summary>
public abstract class GardenBoss : RealmMob
{
    // A mirror takes a mark that left the wire with at most this long to go as struck, else as called off
    private const float MirrorStruckSeconds = 0.35f;

    // Cues and struck marks nobody takes (a headless server has no show) are dropped past this many
    private const int MaxPending = 64;

    private const int PlayersMask = 0x7;
    private const int DormantBit = 0x8;
    private const int StanceShift = 4;
    private const int MaxMarkId = 0xFFF;

    /// <summary>The loop it sleeps in.</summary>
    public const string DormantClip = "dormant";

    private readonly List<GardenMark> _marks = [];
    private readonly List<GardenMark> _struck = [];
    private readonly List<(GardenMark Mark, float Age)> _bursts = [];
    private readonly List<GardenBossCue> _cues = [];
    private GardenProps? _props;
    private int _nextMarkId = 1;

    protected GardenBoss(EntityType type, Vector3 position, float walkClipSpeed)
        : base(type, position, walkClipSpeed, spawnIn: false)
    {
    }

    /// <summary>The players its health pool is scaled to, set as it wakes.</summary>
    public int Players { get; private set; } = 1;

    /// <summary>Whether it sleeps, with no fight on: before its first and after a reset. Nothing hurts it then.</summary>
    public bool Dormant { get; private set; } = true;

    /// <summary>Whether somebody struck it in its sleep, which wakes it.</summary>
    internal bool Provoked { get; private set; }

    /// <summary>The hall it fights in; null on a client's mirror, and until it entered one.</summary>
    internal GardenArena? Arena { get; private set; }

    /// <summary>Its fight, built with <see cref="Arena"/>; null on a client's mirror.</summary>
    internal GardenFight? Fight { get; private set; }

    /// <summary>Whether its death has been reported (<c>GardenBossManager.Defeated</c>).</summary>
    internal bool DefeatReported { get; set; }

    /// <summary>The floor its attacks are about to strike, laid by the fight or taken from the wire.</summary>
    public IReadOnlyList<GardenMark> Marks => _marks;

    /// <summary>The way it faces, a unit vector on the ground.</summary>
    public Vector3 Heading => Forward;

    /// <summary>The room mobs its fight called that still live, on the authoritative side.</summary>
    internal GardenAdds Adds { get; } = new();

    /// <summary>Its middle on the ground plane (x, z).</summary>
    public Vector2 Ground => new(Position.X, Position.Z);

    /// <inheritdoc />
    protected override int BaseMaxHealth =>
        LayerDifficulty.ScaleBy(Type.MaxHealth, 1f + GardenBossConfig.HealthPerExtraPlayer * (Players - 1));

    /// <inheritdoc />
    public override bool IsBoss => !Dormant;

    /// <inheritdoc />
    public override bool ShowsHealthbar => false;

    /// <inheritdoc />
    public override float BossBarRange => GardenBossConfig.BossBarRangeBlocks;

    /// <inheritdoc />
    protected override bool FacesTarget => false;

    // It stands among roots, leaves and falling rock
    /// <inheritdoc />
    protected override bool Suffocates => false;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    // --- The hall ---

    /// <summary>Takes its place in <paramref name="arena"/>, asleep on the middle of the floor, and starts its fight's
    /// clock (the authoritative side).</summary>
    internal void Enter(in GardenArena arena)
    {
        Arena = arena;
        Fight = CreateFight(arena);
        Rest();
    }

    /// <summary>The fight it fights in <paramref name="arena"/>.</summary>
    private protected abstract GardenFight CreateFight(in GardenArena arena);

    /// <summary>Wakes for a fight against <paramref name="players"/> players, its pool scaled to them and whole but for the
    /// wounds it kept (<see cref="KeepWounds"/>).</summary>
    internal void Wake(int players)
    {
        Players = Math.Clamp(players, 1, GardenBossConfig.MaxScaledPlayers);
        Dormant = false;
        Provoked = false;
        Restore();
        if (_keptWounds is { } wounds) ApplyWounds(wounds);
        _keptWounds = null;
    }

    // Wounds of a fight the world closed on, taken as it wakes
    private float[]? _keptWounds;

    /// <summary>What its fight has left of it, as shares of its full health for a save: one, or one a heart. Asleep, the
    /// wounds it will wake with; null for a whole one.</summary>
    internal float[]? Wounds => Dormant ? _keptWounds : Health < MaxHealth ? TakeWounds() : null;

    /// <summary>Lets it wake with <paramref name="wounds"/> (<see cref="Wounds"/>). Ones that are not its own, or leave it
    /// no life, are ignored.</summary>
    internal void KeepWounds(float[]? wounds)
    {
        if (wounds?.Length != TakeWounds().Length || !Array.TrueForAll(wounds, static w => w is >= 0f and <= 1f)
            || Array.TrueForAll(wounds, static w => w == 0f)) return;
        _keptWounds = wounds;
    }

    /// <summary>The share of its full health left, in the parts it is counted in.</summary>
    private protected virtual float[] TakeWounds() => [Health / (float)MaxHealth];

    /// <summary>Sets its health to <paramref name="wounds"/>, which hold some life.</summary>
    private protected virtual void ApplyWounds(float[] wounds) => Health = ShareOf(MaxHealth, wounds[0]);

    /// <summary>A share of <paramref name="full"/> health points, never none for a share that is some.</summary>
    private protected static int ShareOf(int full, float share) =>
        share <= 0f ? 0 : Math.Clamp((int)MathF.Round(full * share), 1, full);

    /// <summary>Goes back to sleep on the middle of the floor, whole again: a reset.</summary>
    internal void Rest()
    {
        ClearMarks();
        Dormant = true;
        Provoked = false;
        Players = 1;
        Restore();
        if (Arena is { } arena) Place(arena.Center, Vector2.Zero);
    }

    /// <summary>Back to full health, its stance the first one's.</summary>
    protected virtual void Restore() => Health = MaxHealth;

    /// <summary>Stands it at a ground-plane <paramref name="point"/> of the floor, moving at <paramref name="velocity"/>
    /// (which a mirror carries on between two snapshots).</summary>
    internal void Place(Vector2 point, Vector2 velocity)
    {
        if (Arena is not { } arena) return;
        Position = arena.OnFloor(point) + new Vector3(0f, BodyHeight * 0.5f, 0f);
        SetVelocity(new Vector3(velocity.X, 0f, velocity.Y));
    }

    /// <summary>Moves it through the air, its hooves at <paramref name="feet"/>, flying at <paramref name="velocity"/> over
    /// the ground.</summary>
    internal void Carry(Vector3 feet, Vector3 velocity)
    {
        Position = feet + new Vector3(0f, BodyHeight * 0.5f, 0f);
        SetVelocity(velocity);
    }

    // One that dies in the middle of a leap still comes down
    private void ComeDown(float deltaTime)
    {
        SetVelocity(Vector3.Zero);
        if (Arena is not { } arena) return;
        var stands = arena.Floor.Y + BodyHeight * 0.5f;
        Position = Position with { Y = MathF.Max(stands, Position.Y - GardenBossConfig.DeadFallSpeed * deltaTime) };
    }

    // --- Damage ---

    /// <summary>Whether a blow from <paramref name="from"/> can count at all: it is awake, and the blow comes from inside
    /// its hall (nobody wears it down from a doorway it cannot answer into). A blow in its sleep wakes it.</summary>
    protected bool Counts(int amount, Vector3 from)
    {
        if (amount <= 0 || Arena is { } arena && !arena.Contains(from)) return false;
        Provoked |= Dormant;
        return !Dormant;
    }

    // --- The wire ---

    /// <summary>Its stance as a small number for its entity entry, at most 12 bits.</summary>
    protected abstract int PackStance();

    /// <summary>A mirror takes the stance <see cref="PackStance"/> wrote.</summary>
    protected abstract void MirrorStance(int stance);

    /// <summary>Its network item field: the players in the low three bits, asleep, then its stance.</summary>
    public ushort PackNet() =>
        (ushort)(Players & PlayersMask | (Dormant ? DormantBit : 0) | PackStance() << StanceShift);

    /// <summary>A client's mirror takes the state the server packed (<see cref="PackNet"/>), before its health, whose pool
    /// the players scale.</summary>
    public void MirrorNet(ushort packed)
    {
        Players = Math.Clamp(packed & PlayersMask, 1, GardenBossConfig.MaxScaledPlayers);
        Dormant = (packed & DormantBit) != 0;
        MirrorStance(packed >> StanceShift);
    }

    /// <summary>What its entry's velocity field carries: how it moves, or, for one that never does, something else it has
    /// to tell (<see cref="MirrorVector"/>).</summary>
    public virtual Vector3 NetVector => Velocity;

    /// <summary>A client's mirror takes the entry's velocity field (<see cref="NetVector"/>) and returns the velocity to
    /// carry it on with.</summary>
    public virtual Vector3 MirrorVector(Vector3 vector) => vector;

    /// <summary>
    /// A client's mirror takes the server's live marks whole. One it held that is no longer listed has struck when its
    /// clock had all but run out (<see cref="TryTakeStruck"/> then reports it for its burst) and was called off otherwise.
    /// </summary>
    public void MirrorMarks(IReadOnlyList<GardenMark> live)
    {
        foreach (var held in _marks)
        {
            if (held.Left > MirrorStruckSeconds || Listed(live, held.Id)) continue;
            Report(held);
        }
        _marks.Clear();
        _marks.AddRange(live);
    }

    private static bool Listed(IReadOnlyList<GardenMark> marks, int id)
    {
        for (var i = 0; i < marks.Count; i++)
            if (marks[i].Id == id) return true;
        return false;
    }

    // --- Marks ---

    /// <summary>Lays <paramref name="mark"/> down under the next free id and returns that id.</summary>
    internal int Lay(in GardenMark mark)
    {
        var id = _nextMarkId;
        _nextMarkId = _nextMarkId >= MaxMarkId ? 1 : _nextMarkId + 1;
        _marks.Add(mark with { Id = id });
        return id;
    }

    /// <summary>Calls every mark off: nothing strikes and nothing bursts.</summary>
    internal void ClearMarks() => _marks.Clear();

    /// <summary>Calls the mark of <paramref name="id"/> off (a charge that is over).</summary>
    internal void Lift(int id) => _marks.RemoveAll(mark => mark.Id == id);

    /// <summary>Runs every mark's clock on by <paramref name="seconds"/>; the ones that ran out leave the list into
    /// <paramref name="struck"/>, for the fight to bill, and are reported for their burst.</summary>
    internal void RunMarks(float seconds, List<GardenMark> struck)
    {
        for (var i = 0; i < _marks.Count; i++)
        {
            _marks[i] = _marks[i].After(seconds);
            if (_marks[i].Left > 0f) continue;
            struck.Add(_marks[i]);
            Report(_marks[i]);
            _marks.RemoveAt(i--);
        }
    }

    private void Report(in GardenMark mark)
    {
        if (_struck.Count >= MaxPending) _struck.Clear();
        _struck.Add(mark);
        if (_bursts.Count >= MaxPending) _bursts.Clear();
        _bursts.Add((mark, 0f));
    }

    /// <summary>True once per mark that ran out, with the mark: its burst's cue, on the authoritative world and on a
    /// client's mirror alike.</summary>
    public bool TryTakeStruck(out GardenMark mark) => TryTakeLast(_struck, out mark);

    /// <summary>True once per moment the show answers (<see cref="GardenBossCue"/>), on both sides.</summary>
    public bool TryTakeCue(out GardenBossCue cue) => TryTakeLast(_cues, out cue);

    private static bool TryTakeLast<T>(List<T> pending, out T taken) where T : struct
    {
        taken = default;
        if (pending.Count == 0) return false;
        taken = pending[^1];
        pending.RemoveAt(pending.Count - 1);
        return true;
    }

    /// <summary>Raises <paramref name="cue"/> for the show.</summary>
    protected void Cue(GardenBossCue cue)
    {
        if (_cues.Count >= MaxPending) _cues.Clear();
        _cues.Add(cue);
    }

    // --- Looks ---

    /// <summary>The timeline events of its clips the show answers, each with its cue.</summary>
    protected abstract IReadOnlyList<(string Event, GardenBossCue Cue)> CueEvents { get; }

    /// <summary>Picks the loops it rests and moves in from its stance.</summary>
    protected abstract void SetGait();

    /// <summary>Where a thorn seed leaves it.</summary>
    protected virtual Vector3 SeedMouth => Position + new Vector3(0f, BodyHalfHeight, 0f);

    /// <inheritdoc />
    public override void PosePartsAt(RigSkeleton skeleton, in Matrix4x4 root, Span<Matrix4x4> parts)
    {
        base.PosePartsAt(skeleton, root, parts);
        if (!ReferenceEquals(_props?.Skeleton, skeleton)) _props = new GardenProps(skeleton);
        _props!.Pose(_marks, _bursts, SeedMouth, parts);
    }

    /// <summary>Scales the part named <paramref name="name"/> away.</summary>
    protected static void Hide(RigSkeleton skeleton, string name, Span<Matrix4x4> parts)
    {
        var part = skeleton.IndexOf(name);
        if (part >= 0) parts[part] = Matrix4x4.CreateScale(0f) * parts[part];
    }

    // Its props stand all over the hall and fall from its ceiling
    /// <inheritdoc />
    protected override float PoseReach(float rigReach) => MathF.Max(rigReach, GardenBossConfig.ShockwaveReach * 1.5f);

    // The parts of its rig that stand in the hall would lean and shrink with a body effect, so its clips do all of it
    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet) => Matrix4x4.Identity;

    /// <summary>Runs on, each frame on both sides, what moves on it besides its clips; nothing by default.</summary>
    private protected virtual void TickParts(float deltaTime) { }

    // What both sides run each frame: the loops, the cues of its clips, the struck roots sinking back
    private void TickLooks(float deltaTime)
    {
        SetGait();
        TickParts(deltaTime);
        foreach (var (name, cue) in CueEvents)
            if (Animation.ConsumeEvent(name)) Cue(cue);
        for (var i = _bursts.Count - 1; i >= 0; i--)
        {
            var (mark, age) = _bursts[i];
            if (age + deltaTime >= GardenProps.RootSeconds) _bursts.RemoveAt(i);
            else _bursts[i] = (mark, age + deltaTime);
        }
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        TickLooks(deltaTime);
        if (IsDying) _marks.Clear();
        for (var i = 0; i < _marks.Count; i++)
            _marks[i] = _marks[i] with { Left = MathF.Max(0f, _marks[i].Left - deltaTime) };
    }

    /// <summary>How long after its clip started the event named <paramref name="eventName"/> comes; 0 when the clip has
    /// none. Only the stretch before the clip's first event plays slowed (<see cref="EntityAnimator.Play"/>).</summary>
    protected float EventSeconds(int variant, string eventName)
    {
        if (Animation.Find(AttackClipOf(variant)) is not { } clip) return 0f;
        var first = float.MaxValue;
        var named = -1f;
        foreach (var e in clip.Events)
        {
            first = MathF.Min(first, e.Time);
            if (named < 0f && string.Equals(e.Name, eventName, StringComparison.OrdinalIgnoreCase)) named = e.Time;
        }
        return named < 0f ? 0f : named + first * (WindupFactorOf(variant) - 1f);
    }

    /// <summary>Whether no clip of a move is playing: the body rests on its loop.</summary>
    internal bool IsResting => !Animation.IsActionPlaying;

    // --- DevStudio's preview: a mirror told what to show ---

    /// <summary>The packed stance whose loop is <paramref name="clip"/>, 0 for none.</summary>
    protected abstract int StanceShowing(string clip);

    /// <summary>Takes the state in which it rests in <paramref name="clip"/>, or stands awake for any other clip. Whether
    /// the clip is the loop of a state.</summary>
    public bool PreviewStance(string clip)
    {
        var asleep = clip == DormantClip;
        var stance = StanceShowing(clip);
        MirrorNet((ushort)(1 | (asleep ? DormantBit : 0) | stance << StanceShift));
        return asleep || stance != 0;
    }

    /// <summary>Is told the move whose clip is <paramref name="clip"/> started, as the next attack count that names it
    /// would tell a mirror.</summary>
    public void PreviewMove(string clip)
    {
        for (var variant = 0; variant < AttackVariants; variant++)
        {
            if (AttackClipOf(variant) != clip) continue;
            var step = ((variant - AttackCount) % AttackVariants + AttackVariants) % AttackVariants;
            MirrorAttackCount(AttackCount + (step == 0 ? AttackVariants : step));
            return;
        }
    }

    // --- The authoritative frame ---

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        TickLooks(scaledDelta);
        if (IsDying || IsDead) ClearMarks();
    }

    // Its fight moves it (Place); the shared frame only runs its clips. One that was placed by hand finds its hall first
    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime, ChunkManager chunks)
    {
        if (Arena == null) Enter(GardenArenaSurvey.At(chunks, Feet));
        if (IsDying) ComeDown(deltaTime);
        Animation.Update(deltaTime, Velocity.Length());
    }

    /// <inheritdoc />
    public override void Shove(Vector3 direction, float speed) { }

    /// <inheritdoc />
    internal override void Nudge(Vector3 delta, ChunkManager chunks) { }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target) => Vector3.Zero;
}
