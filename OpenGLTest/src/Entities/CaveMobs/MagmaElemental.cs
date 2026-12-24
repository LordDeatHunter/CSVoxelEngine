using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The Magma Elemental: the volcano dungeon's boss, a legless column of living magma that lives in the chamber's lava
/// pool (summoned by <c>VolcanoBoss</c>). This class is the body, the same on the authoritative side and on a client's
/// mirror: its clips (every one counted with the attacks, <see cref="MagmaMove"/>, so the count alone says whether it
/// is down, <see cref="IsSubmerged"/>), its state byte (<see cref="PackNet"/>: the phase, spent, shielded, dormant),
/// the live ground marks of its attacks (<see cref="Marks"/>), what a blow does to it (nothing while it is down or
/// shielded, a share through its crust, all of it while spent, never past the next phase's threshold before the
/// transition has played) and its glide under the lava toward <see cref="Destination"/>. The fight itself, what it
/// does when, is <see cref="MagmaFight"/>'s, built on its first own frame on the authoritative side and ticked by the
/// cave manager with every target; a mirror only takes what the wire says (<see cref="MirrorNet"/>,
/// <see cref="MirrorMarks"/>). Its feet stay on the lava's surface, where the model's y = 0 is. Main thread only.
/// </summary>
public sealed class MagmaElemental : CaveMob
{
    /// <summary>The entity file name (<c>assets/data/entities/magma_elemental.json</c>).</summary>
    public const string EntityName = "magma_elemental";

    /// <summary>The loop it rests on while down: all of it under the lava, so nothing of the body shows.</summary>
    public const string UnderClip = "under";

    /// <summary>The loop it holds while spent.</summary>
    public const string SpentClip = "spent";

    /// <summary>Timeline event on the strike clips at which the blow lands.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>Timeline events on the spit clip at which each bomb leaves the mouth, in order.</summary>
    public static readonly string[] ReleaseEvents = ["release", "release2", "release3"];

    /// <summary>The events of the barrage clip at which a bomb leaves, in order: the spit's three and two more.</summary>
    public static readonly string[] BarrageEvents = [.. ReleaseEvents, "release4", "release5"];

    private const string SurfaceEvent = "surface";
    private const string RoarEvent = "roar";
    private static readonly string[] MeltEvents = ["melt", "melt2"];
    private const string SinkEvent = "sink";

    // The clip of each move, in MagmaMove's order
    private static readonly string[] Clips =
    [
        "submerge", "emerge", "entrance", "slam_r", "slam_l", "crush", "sweep_r", "sweep_l", "smash", "surge", "erupt",
        "spit", "slump", "enrage", "lance", "barrage", "geyser",
    ];

    // A mirror takes a mark that left the wire with at most this long to run as struck, else as called off
    private const float MirrorStruckSeconds = 0.35f;

    // Cues and struck marks nobody takes (a headless server has no show) are dropped past this many
    private const int MaxPending = 64;

    private readonly List<MagmaMark> _marks = [];
    private readonly List<MagmaMark> _struck = [];
    private readonly List<MagmaCue> _cues = [];
    private float _surface;
    private bool _arenaKnown;
    private int _nextMarkId = 1;
    private float _windupTotal;
    private float _windupLeft;
    private float? _mirrorCenterY;
    private float _pulse;

    /// <param name="position">The body center; its feet are the lava's surface it stands in for life. It always starts
    /// down and asleep, with no spawn clip: it rises with its entrance.</param>
    public MagmaElemental(EntityType type, Vector3 position, int tier)
        : base(type, position, tier, 1f, spawnIn: false)
    {
        _surface = position.Y - BodyHeight * 0.5f;
        Destination = new Vector2(position.X, position.Z);
        Position = new Vector3(position.X, _surface + BodyHeight * 0.5f, position.Z);
        SetGait();
    }

    /// <summary>The fight's phase, 1..3.</summary>
    public int Phase { get; internal set; } = 1;

    /// <summary>Whether it is slumped after a heavy attack: its crust is dark and a blow lands whole.</summary>
    public bool Spent { get; internal set; }

    /// <summary>Whether nothing can hurt it right now: its entrance, or the roar between two phases.</summary>
    public bool Shielded { get; internal set; }

    /// <summary>Whether it sleeps in the lava with no fight on (before its entrance, or after a reset).</summary>
    public bool Dormant { get; internal set; } = true;

    /// <summary>Whether its health has reached the next phase's threshold and the transition is still to play.</summary>
    public bool PhaseDue { get; internal set; }

    /// <summary>Where it glides to while down.</summary>
    internal Vector2 Destination { get; set; }

    /// <summary>Its arena, known from its first own frame on the authoritative side; null on a client's mirror.</summary>
    internal MagmaArena? Arena { get; private set; }

    /// <summary>Its fight, built with <see cref="Arena"/>; null on a client's mirror.</summary>
    internal MagmaFight? Fight { get; private set; }

    /// <summary>The ground its attacks are about to strike, laid by the fight or taken from the wire.</summary>
    public IReadOnlyList<MagmaMark> Marks => _marks;

    /// <inheritdoc />
    public override bool IsBoss => !Dormant;

    /// <inheritdoc />
    public override bool ShowsHealthbar => false;

    /// <inheritdoc />
    public override float BossBarRange => MagmaElementalConfig.BossBarRangeBlocks;

    /// <inheritdoc />
    public override string AttackClip => Clips[0];

    /// <inheritdoc />
    protected override int AttackVariants => Clips.Length;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => Clips[variant];

    /// <summary>The clip of <paramref name="move"/>.</summary>
    public static string ClipOf(MagmaMove move) => Clips[(int)move];

    /// <summary>The move the attack count names: the one started last.</summary>
    public MagmaMove Move => (MagmaMove)CurrentVariant;

    /// <summary>Whether the body is down in the lava (sinking, gliding under the surface, not yet risen): the last clip the attack
    /// count names is the melt. A down body is short and takes no damage. A fresh one starts down.</summary>
    public bool IsSubmerged => Move == MagmaMove.Submerge;

    /// <inheritdoc />
    protected override float BaseBodyHeight =>
        IsSubmerged ? MagmaElementalConfig.SubmergedHeight : MagmaElementalConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => MagmaElementalConfig.HalfExtent;

    /// <summary>The rig stands <see cref="MagmaElementalConfig.StandRise"/> over the lava the body's feet are on: its
    /// foot reaches down into it.</summary>
    public override void PoseParts(RigSkeleton skeleton, Span<Matrix4x4> parts) =>
        PosePartsAt(skeleton, Matrix4x4.CreateRotationY(Facing)
                              * Matrix4x4.CreateTranslation(Feet + new Vector3(0f, MagmaElementalConfig.StandRise, 0f)), parts);

    /// <inheritdoc />
    protected override float PoseReach(float rigReach) => rigReach + MagmaElementalConfig.StandRise;

    // Its death is its clip's alone (it melts where it stands): no toppling over and no shrinking away on top of it
    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet) => IsDying ? Matrix4x4.Identity : base.ShapeEffect(feet);

    /// <inheritdoc />
    public override float DeathSeconds => 4f;

    /// <inheritdoc />
    protected override float WalkSpeed => 0f;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    // The fight turns it (TurnTo); the chase frame's own turn toward the noticed target would fight that
    /// <inheritdoc />
    protected override bool FacesTarget => false;

    /// <summary>It rises out of the magma and the rock around it.</summary>
    protected override bool Suffocates => false;

    /// <summary>The way it faces, a unit vector on the ground.</summary>
    public Vector3 Heading => Forward;

    /// <summary>To its right, a unit vector on the ground.</summary>
    public Vector3 Side => Right;

    /// <summary>Where a lobbed bomb leaves: the mouth, in front of the head.</summary>
    public Vector3 SpitOrigin => Feet + Forward * 1.6f + new Vector3(0f, MagmaElementalConfig.Height * 0.75f, 0f);

    /// <summary>Throws, naming the model file, unless the model holds the base and the head, the three loops, every
    /// move's clip, each strike with its impact event, the spit with its three releases and the barrage with its five.</summary>
    public static void ValidateContent(EntityType type)
    {
        const string kind = "Magma Elemental";
        EntityContract.RequireParts(type, kind, ["Base", "Head"]);
        EntityContract.RequireClip(type, kind, EntityAnimator.IdleClip);
        EntityContract.RequireClip(type, kind, UnderClip);
        EntityContract.RequireClip(type, kind, SpentClip);
        for (var move = 0; move < Clips.Length; move++)
        {
            var clip = EntityContract.RequireClip(type, kind, Clips[move]);
            if (IsStrike((MagmaMove)move)) EntityContract.RequireEvent(type, kind, clip, ImpactEvent);
            var releases = (MagmaMove)move switch
            {
                MagmaMove.Spit => ReleaseEvents,
                MagmaMove.Barrage => BarrageEvents,
                _ => [],
            };
            foreach (var release in releases) EntityContract.RequireEvent(type, kind, clip, release);
        }
    }

    // The moves whose clip lands a blow at its impact event
    private static bool IsStrike(MagmaMove move) =>
        move is MagmaMove.SlamRight or MagmaMove.SlamLeft or MagmaMove.Crush or MagmaMove.SweepRight
            or MagmaMove.SweepLeft or MagmaMove.Smash or MagmaMove.Surge or MagmaMove.Erupt or MagmaMove.Lance
            or MagmaMove.Geyser;

    // --- Damage ---

    /// <summary>The share of its health under which <paramref name="phase"/> ends (0 for the last).</summary>
    public static float PhaseFloorShare(int phase) => phase switch
    {
        <= 1 => MagmaElementalConfig.Phase2Share,
        2 => MagmaElementalConfig.Phase3Share,
        _ => 0f,
    };

    /// <summary>The phase a body with <paramref name="health"/> of <paramref name="maxHealth"/> is in.</summary>
    public static int PhaseFor(int health, int maxHealth)
    {
        var share = health / (float)Math.Max(1, maxHealth);
        return share > MagmaElementalConfig.Phase2Share ? 1 : share > MagmaElementalConfig.Phase3Share ? 2 : 3;
    }

    // The health the current phase cannot be taken under before its transition plays
    private int PhaseFloor => (int)MathF.Ceiling(MaxHealth * PhaseFloorShare(Phase));

    /// <summary>Whether a blow can hurt it now: up, awake and not shielded.</summary>
    public bool IsVulnerable => !IsSubmerged && !Shielded && !Dormant;

    /// <summary>Its crust turns part of a blow unless it is spent, and all of one struck from where it cannot answer:
    /// outside its arena (the gate's tunnel, the shaft over the chamber), where none of its attacks reach. Whoever
    /// can hurt it stands where it can hit back.</summary>
    public override int ScaleDamage(int amount, Vector3 from)
    {
        if (Arena is { } arena && !arena.InFight(from)) return 0;
        amount = base.ScaleDamage(amount, from);
        return Spent ? amount : Math.Max(1, (int)MathF.Round(amount * MagmaElementalConfig.CrustDamageShare));
    }

    /// <summary>A blow does nothing while it is down or shielded, and never takes it past its phase's threshold: there
    /// its health stops, it is shielded at once and the transition is due (<see cref="PhaseDue"/>).</summary>
    public override void TakeDamage(int amount)
    {
        if (!IsVulnerable || amount <= 0) return;
        var floor = PhaseFloor;
        if (Health - amount > floor || floor <= 0)
        {
            base.TakeDamage(amount);
            return;
        }
        base.TakeDamage(Health - floor);
        PhaseDue = true;
        Shielded = true;
        Spent = false;
    }

    /// <summary>Heals to full and returns to phase 1, down and asleep: the fight starts over.</summary>
    internal void Restore()
    {
        Health = MaxHealth;
        Phase = 1;
        PhaseDue = false;
        Spent = false;
        Shielded = false;
        Dormant = true;
    }

    // --- The wire ---

    private const ushort SpentBit = 0x4;
    private const ushort ShieldedBit = 0x8;
    private const ushort DormantBit = 0x10;

    /// <summary>Its network item field: the phase in the low two bits, then spent, shielded and dormant.</summary>
    public ushort PackNet() =>
        (ushort)(Math.Clamp(Phase, 1, 3) | (Spent ? SpentBit : 0) | (Shielded ? ShieldedBit : 0) | (Dormant ? DormantBit : 0));

    /// <summary>The packed state (<see cref="PackNet"/>) in which a mirror shows <paramref name="clip"/> as the fight
    /// does: down for its under loop, spent for its spent loop, up and whole for every other (DevStudio's preview).</summary>
    public static ushort StateShowing(string clip) =>
        (ushort)(1 | (clip == UnderClip ? DormantBit : 0) | (clip == SpentClip ? SpentBit : 0));

    /// <summary>The move whose clip is <paramref name="clip"/>, if it is one the attack count plays.</summary>
    public static bool TryMoveOf(string clip, out MagmaMove move)
    {
        var index = Array.IndexOf(Clips, clip);
        move = (MagmaMove)Math.Max(0, index);
        return index >= 0;
    }

    /// <summary>A mirror is told <paramref name="move"/> started, as the next attack count that names it would
    /// (DevStudio's preview; the first call only sets it, like a mirror's first snapshot).</summary>
    public void MirrorMove(MagmaMove move)
    {
        var step = (((int)move - AttackCount) % Clips.Length + Clips.Length) % Clips.Length;
        MirrorAttackCount(AttackCount + (step == 0 ? Clips.Length : step));
    }

    /// <summary>A client's mirror takes the state the server packed (<see cref="PackNet"/>; the phase is clamped) and
    /// the height of the server's body center, from which it keeps its own feet on the lava as the body rises and melts.</summary>
    public void MirrorNet(ushort packed, float centerY)
    {
        _mirrorCenterY = centerY;
        Phase = Math.Clamp(packed & 0x3, 1, 3);
        Spent = (packed & SpentBit) != 0;
        Shielded = (packed & ShieldedBit) != 0;
        Dormant = (packed & DormantBit) != 0;
    }

    /// <summary>
    /// A client's mirror takes the server's live marks whole. One it held that is no longer listed has struck when its
    /// clock had all but run out (<see cref="TryTakeStruck"/> then reports it for its burst) and was called off otherwise.
    /// </summary>
    public void MirrorMarks(IReadOnlyList<MagmaMark> live)
    {
        foreach (var held in _marks)
        {
            if (held.Left > MirrorStruckSeconds || Listed(live, held.Id)) continue;
            Report(held);
        }
        _marks.Clear();
        _marks.AddRange(live);
    }

    private static bool Listed(IReadOnlyList<MagmaMark> marks, int id)
    {
        for (var i = 0; i < marks.Count; i++)
            if (marks[i].Id == id) return true;
        return false;
    }

    // --- Marks ---

    /// <summary>Lays <paramref name="mark"/> down under the next free id and returns that id.</summary>
    internal int Lay(MagmaMark mark)
    {
        var id = _nextMarkId;
        _nextMarkId = _nextMarkId >= 0xFFF ? 1 : _nextMarkId + 1;
        _marks.Add(mark with { Id = id });
        return id;
    }

    /// <summary>Calls every mark off: nothing strikes and nothing bursts.</summary>
    internal void ClearMarks() => _marks.Clear();

    /// <summary>Runs every mark's clock on by <paramref name="seconds"/>; the ones that ran out leave the list into
    /// <paramref name="struck"/>, for the fight to bill, and are reported for their burst.</summary>
    internal void RunMarks(float seconds, List<MagmaMark> struck)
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

    private void Report(MagmaMark mark)
    {
        if (_struck.Count >= MaxPending) _struck.Clear();
        _struck.Add(mark);
    }

    /// <summary>True once per mark that struck, with the mark: its burst's cue, on the authoritative world and on a
    /// client's mirror alike.</summary>
    public bool TryTakeStruck(out MagmaMark mark)
    {
        mark = default;
        if (_struck.Count == 0) return false;
        mark = _struck[^1];
        _struck.RemoveAt(_struck.Count - 1);
        return true;
    }

    /// <summary>True once per moment of its clips the show answers (<see cref="MagmaCue"/>), on both sides.</summary>
    public bool TryTakeCue(out MagmaCue cue)
    {
        cue = default;
        if (_cues.Count == 0) return false;
        cue = _cues[^1];
        _cues.RemoveAt(_cues.Count - 1);
        return true;
    }

    private void Cue(MagmaCue cue)
    {
        if (_cues.Count >= MaxPending) _cues.Clear();
        _cues.Add(cue);
    }

    // --- Looks ---

    /// <summary>How far the wind-up of the attack under way has run, 0..1; 0 with none. Its body glows with it.</summary>
    public float Windup01 => _windupLeft > 0f && _windupTotal > 0f ? 1f - _windupLeft / _windupTotal : 0f;

    private static readonly Vector3 HotLinear = ColorSpace.SrgbToLinear(JuiceConfig.MagmaHotColor);
    private static readonly Vector3 CrustLinear = ColorSpace.SrgbToLinear(JuiceConfig.MagmaCrustColor);

    /// <summary>Its state, shown on its body: a dark crust while spent, a hot pulse while shielded, a glow that grows
    /// as a wind-up runs.</summary>
    public override Vector4 BodyTint
    {
        get
        {
            if (IsSubmerged) return Vector4.Zero;
            if (Spent) return new Vector4(CrustLinear, JuiceConfig.MagmaSpentTint);
            if (Shielded) return new Vector4(HotLinear, JuiceConfig.MagmaShieldTint * (0.6f + 0.4f * MathF.Sin(_pulse * 14f)));
            var windup = Windup01;
            return windup > 0f ? new Vector4(HotLinear, JuiceConfig.MagmaWindupTint * windup * windup) : Vector4.Zero;
        }
    }

    /// <inheritdoc />
    protected override float WindupFactorOf(int variant) =>
        IsStrike((MagmaMove)variant) || (MagmaMove)variant == MagmaMove.Spit
            ? MagmaElementalConfig.WindupFactor[MagmaElementalConfig.PhaseIndex(Phase)]
            : 1f;

    /// <summary>How long after <paramref name="move"/> starts its clip reaches <paramref name="eventName"/>, in this
    /// phase (its wind-up stretched as it plays); 0 when the clip has no such event.</summary>
    public float EventSeconds(MagmaMove move, string eventName)
    {
        var clip = Animation.Find(ClipOf(move));
        if (clip == null) return 0f;
        var first = float.MaxValue;
        var named = -1f;
        foreach (var e in clip.Events)
        {
            first = MathF.Min(first, e.Time);
            if (named < 0f && string.Equals(e.Name, eventName, StringComparison.OrdinalIgnoreCase)) named = e.Time;
        }
        // Only the stretch before the clip's first event plays slowed (EntityAnimator.Play)
        return named < 0f ? 0f : named + first * (WindupFactorOf((int)move) - 1f);
    }

    /// <inheritdoc />
    protected override void OnAttackStarted(int variant)
    {
        var move = (MagmaMove)variant;
        _windupTotal = _windupLeft = IsStrike(move) ? EventSeconds(move, ImpactEvent) : 0f;
        // Rising or melting changes the body's height: keep the feet on the lava
        if (Arena != null) Position = new Vector3(Position.X, _surface + BodyHeight * 0.5f, Position.Z);
    }

    // Down, the loop under the lava is the resting pose; spent, the slump; else the idle
    private void SetGait()
    {
        var clip = IsSubmerged ? UnderClip : Spent ? SpentClip : EntityAnimator.IdleClip;
        Animation.SetGait(clip, clip, 1f);
    }

    // The clip moments the show answers, on both sides
    private void RaiseCues()
    {
        if (Animation.ConsumeEvent(SurfaceEvent)) Cue(MagmaCue.Surface);
        if (Animation.ConsumeEvent(RoarEvent)) Cue(MagmaCue.Roar);
        foreach (var melt in MeltEvents)
            if (Animation.ConsumeEvent(melt)) Cue(MagmaCue.Melt);
        if (Animation.ConsumeEvent(SinkEvent)) Cue(MagmaCue.Sink);
    }

    private void TickLooks(float deltaTime)
    {
        _windupLeft = MathF.Max(0f, _windupLeft - deltaTime);
        _pulse += deltaTime;
        SetGait();
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        TickLooks(deltaTime);
        base.AnimateMirror(deltaTime);
        RaiseCues();
        // The last snapshot's center and attack count are of one moment: together they say where the lava is
        if (_mirrorCenterY is { } centerY)
        {
            _surface = centerY - BodyHeight * 0.5f;
            _mirrorCenterY = null;
        }
        Position = new Vector3(Position.X, _surface + BodyHeight * 0.5f, Position.Z);
        if (IsDying) _marks.Clear();
        for (var i = 0; i < _marks.Count; i++)
            _marks[i] = _marks[i] with { Left = MathF.Max(0f, _marks[i].Left - deltaTime) };
    }

    // --- The authoritative frame ---

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        KnowArena();
        TickLooks(scaledDelta);
        if (IsDying || IsDead) _marks.Clear();
    }

    // Its arena and its fight, on its first own frame (only the authoritative side runs one). A body restored from a
    // save wakes in the phase its health says, down in the opening
    private void KnowArena()
    {
        if (_arenaKnown) return;
        _arenaKnown = true;
        Arena = MagmaArena.At(Position, _surface);
        _surface = Arena.LavaTop;
        Phase = PhaseFor(Health, MaxHealth);
        Destination = Arena.Center;
        Position = new Vector3(Arena.Center.X, _surface + BodyHeight * 0.5f, Arena.Center.Y);
        Fight = new MagmaFight(this, Arena);
    }

    /// <summary>Starts <paramref name="move"/>: its clip, counted with the attacks.</summary>
    internal void Begin(MagmaMove move) => StartAttack((int)move);

    /// <summary>Whether no clip of a move is playing: the body rests on its loop.</summary>
    internal bool IsResting => !Animation.IsActionPlaying;

    /// <summary>Whether a down body has reached <see cref="Destination"/>.</summary>
    internal bool Arrived => Vector2.DistanceSquared(new Vector2(Position.X, Position.Z), Destination) < 0.01f;

    /// <summary>Turns toward <paramref name="point"/> and reports whether it now faces it.</summary>
    internal bool TurnTo(Vector3 point, float deltaTime)
    {
        var to = new Vector3(point.X - Position.X, 0f, point.Z - Position.Z);
        if (to.LengthSquared() < 1e-4f) return true;
        var yaw = YawOf(to);
        TurnToward(yaw, MagmaElementalConfig.TurnRate, deltaTime);
        return MathF.Abs(MathF.IEEERemainder(Facing - yaw, MathF.Tau)) <= MagmaElementalConfig.FaceToleranceRadians;
    }

    /// <summary>Never walks: down it glides toward its destination, its feet always on the lava's surface.</summary>
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        var at = new Vector2(Position.X, Position.Z);
        var velocity = Vector3.Zero;
        if (IsSubmerged && !Animation.IsActionPlaying && !IsDying)
        {
            var to = Destination - at;
            var step = MagmaElementalConfig.TravelSpeed * deltaTime;
            if (to.LengthSquared() <= step * step) at = Destination;
            else
            {
                var heading = Vector2.Normalize(to);
                at += heading * step;
                // A mirror carries the glide on between two snapshots
                velocity = new Vector3(heading.X, 0f, heading.Y) * MagmaElementalConfig.TravelSpeed;
            }
        }
        Position = new Vector3(at.X, _surface + BodyHeight * 0.5f, at.Y);
        SetVelocity(velocity);
        Animation.Update(deltaTime, 0f);
        RaiseCues();
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target) => Vector3.Zero;
}
