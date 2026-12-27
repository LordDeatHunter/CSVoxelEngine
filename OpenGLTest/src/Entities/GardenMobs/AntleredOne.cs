using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs.Deaths;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The Antlered One: a huge mossy stag with trees for antlers, the garden dungeon's other boss. What a blow does depends
/// on where it comes from (<see cref="ShareFrom"/>): next to nothing on its armored front, half on its flanks, all of it
/// on its back, which shows and sounds (<see cref="GardenBossCue.BackHit"/>, carried to a mirror as a small counter). It turns
/// slowly enough to run round, and after ramming a pillar or a wall it is <see cref="Stuck"/> for some seconds. While it
/// leaps, where it is follows from the mark it will land on (<see cref="GardenMark.LeapPoint"/>), here and on a mirror
/// alike. Its fight is <see cref="AntlerFight"/>'s.
/// </summary>
public sealed class AntleredOne : GardenBoss
{
    /// <summary>The entity file name (<c>assets/data/entities/antlered_one.json</c>).</summary>
    public const string EntityName = "antlered_one";

    /// <summary>The loops of its stances: running down a charge, its antlers stuck.</summary>
    public const string GallopClip = "gallop";
    public const string StuckClip = "stuck";

    /// <summary>Timeline events: a blow landing, a wind-up breaking into the charge, a crouch into the leap, and its
    /// bellow.</summary>
    public const string ImpactEvent = "impact";
    public const string GoEvent = "go";
    public const string LeaveEvent = "leave";
    public const string RoarEvent = "roar";

    private const int StuckBit = 1;
    private const int ChargingBit = 2;
    private const int RagingBit = 4;
    private const int BackHitShift = 3;
    private const int BackHitMask = 0x7;

    // The clip of each move, in AntlerMove's order
    private static readonly string[] Clips =
        ["roar", "paw", "crash", "free", "skid", "antlers", "stomp", "kick", "enrage", "leap"];

    private static readonly (string, GardenBossCue)[] Cues =
    [
        (RoarEvent, GardenBossCue.Roar), ("hoof", GardenBossCue.Hoof), ("ram", GardenBossCue.Ram),
        ("wilt", GardenBossCue.Wilt), ("fall", GardenBossCue.Fall), (LeaveEvent, GardenBossCue.Spring),
    ];

    private static readonly float FrontCos = MathF.Cos(MathUtils.ToRadians(GardenBossConfig.FrontHalfAngleDegrees));
    private static readonly float BackCos = -MathF.Cos(MathUtils.ToRadians(GardenBossConfig.BackHalfAngleDegrees));
    private static readonly Vector3 RageLinear = ColorSpace.SrgbToLinear(JuiceConfig.GardenRageColor);

    private int _backHits;
    private bool _backHitsKnown;
    private bool _mirrorsLeap;
    private Vector3 _leapLag;

    /// <param name="position">The body center.</param>
    public AntleredOne(EntityType type, Vector3 position) : base(type, position, GardenBossConfig.WalkClipSpeed)
    {
    }

    /// <summary>Whether its antlers are stuck in what it ran into: the time to be at its back.</summary>
    public bool Stuck { get; internal set; }

    /// <summary>Whether it runs down a charge's lane.</summary>
    public bool Charging { get; internal set; }

    /// <summary>Whether it rages: under half its health, faster in everything.</summary>
    public bool Raging { get; internal set; }

    /// <inheritdoc />
    public override string AttackClip => Clips[(int)AntlerMove.Antlers];

    /// <inheritdoc />
    protected override int AttackVariants => Clips.Length;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => Clips[variant];

    /// <summary>The clip of <paramref name="move"/>.</summary>
    public static string ClipOf(AntlerMove move) => Clips[(int)move];

    /// <summary>The move the attack count names: the one started last.</summary>
    public AntlerMove Move => (AntlerMove)CurrentVariant;

    /// <inheritdoc />
    protected override float BaseBodyHeight => GardenBossConfig.AntleredHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => GardenBossConfig.AntleredHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => GardenBossConfig.StalkSpeed[0];

    /// <inheritdoc />
    public override float DeathSeconds => GardenDeathConfig.StagDeathSeconds;

    // Before it rages every wind-up plays slower than authored: the tell
    /// <inheritdoc />
    protected override float WindupFactorOf(int variant) =>
        !Raging && (AntlerMove)variant is AntlerMove.Paw or AntlerMove.Antlers or AntlerMove.Stomp or AntlerMove.Kick
            or AntlerMove.Leap
            ? GardenBossConfig.CalmWindupFactor
            : 1f;

    /// <inheritdoc />
    private protected override GardenFight CreateFight(in GardenArena arena) => new AntlerFight(this, arena);

    /// <summary>Starts <paramref name="move"/>: its clip, counted with the attacks.</summary>
    internal void Begin(AntlerMove move) => StartAttack((int)move);

    /// <summary>How long after <paramref name="move"/> starts its clip reaches <paramref name="eventName"/>, never less
    /// than the shortest warning.</summary>
    internal float SecondsTo(AntlerMove move, string eventName) =>
        MathF.Max(GardenBossConfig.MinAnnounceSeconds, EventSeconds((int)move, eventName));

    /// <summary>How long a leap is in the air: from its clip's spring to its landing, never less than the shortest
    /// warning, since its disc is marked as it springs.</summary>
    internal float LeapSeconds => MathF.Max(GardenBossConfig.MinAnnounceSeconds,
        EventSeconds((int)AntlerMove.Leap, ImpactEvent) - EventSeconds((int)AntlerMove.Leap, LeaveEvent));

    /// <summary>The mark it is about to land on, or null with its hooves on the floor.</summary>
    internal GardenMark? Landing
    {
        get
        {
            for (var i = 0; i < Marks.Count; i++)
                if (Marks[i].Kind == GardenMarkKind.Leap) return Marks[i];
            return null;
        }
    }

    /// <summary>Turns toward the ground-plane <paramref name="point"/> at no more than <paramref name="rate"/> radians a
    /// second, and says whether it now faces it.</summary>
    internal bool TurnTo(Vector2 point, float rate, float deltaTime)
    {
        var to = point - Ground;
        if (to.LengthSquared() < 0.01f) return true;
        var off = MathF.IEEERemainder(YawOf(new Vector3(to.X, 0f, to.Y)) - Facing, MathF.Tau);
        Facing += Math.Clamp(off, -rate * deltaTime, rate * deltaTime);
        return MathF.Abs(off) <= GardenBossConfig.FaceToleranceRadians + rate * deltaTime;
    }

    /// <inheritdoc />
    protected override void Restore()
    {
        base.Restore();
        Stuck = false;
        Charging = false;
        Raging = false;
    }

    // --- Damage ---

    /// <summary>The share of a blow that lands when it comes from <paramref name="offset"/> (from its middle toward the
    /// striker) on a body facing <paramref name="heading"/>: little in front, all of it behind, half on the sides. A blow
    /// from its own middle counts as one on a side.</summary>
    public static float ShareFrom(Vector3 offset, Vector3 heading)
    {
        offset.Y = 0f;
        if (offset.LengthSquared() < 0.05f) return GardenBossConfig.SideDamageShare;
        var toward = Vector3.Dot(Vector3.Normalize(offset), heading);
        return toward >= FrontCos ? GardenBossConfig.FrontDamageShare
            : toward <= BackCos ? 1f
            : GardenBossConfig.SideDamageShare;
    }

    /// <summary>The share of a blow its side leaves (<see cref="ShareFrom"/>), never nothing; one on its back is counted
    /// for its burst.</summary>
    public override int ScaleDamage(int amount, Vector3 from)
    {
        if (!Counts(amount, from)) return 0;
        var share = ShareFrom(from - Position, Heading);
        if (share >= 1f)
        {
            _backHits = _backHits + 1 & BackHitMask;
            Cue(GardenBossCue.BackHit);
        }
        return Math.Max(1, (int)MathF.Round(base.ScaleDamage(amount, from) * share));
    }

    /// <summary>Nothing hurts it in its sleep.</summary>
    public override void TakeDamage(int amount)
    {
        if (!Dormant) base.TakeDamage(amount);
    }

    // --- The wire ---

    /// <inheritdoc />
    protected override int PackStance() =>
        (Stuck ? StuckBit : 0) | (Charging ? ChargingBit : 0) | (Raging ? RagingBit : 0) | _backHits << BackHitShift;

    /// <inheritdoc />
    protected override void MirrorStance(int stance)
    {
        Stuck = (stance & StuckBit) != 0;
        Charging = (stance & ChargingBit) != 0;
        Raging = (stance & RagingBit) != 0;
        var hits = stance >> BackHitShift & BackHitMask;
        if (_backHitsKnown && hits != _backHits) Cue(GardenBossCue.BackHit);
        _backHits = hits;
        _backHitsKnown = true;
    }

    /// <inheritdoc />
    protected override int StanceShowing(string clip) =>
        clip == StuckClip ? StuckBit : clip == GallopClip ? ChargingBit : 0;

    /// <summary>A mirror's leap follows its mark's arc, not the glide between snapshots, which lags too far behind for a
    /// landing: whatever it was behind as it first heard of the leap it catches up on the way.</summary>
    public override void AnimateMirror(float deltaTime)
    {
        var stood = Position;
        base.AnimateMirror(deltaTime);
        if (Landing is not { } landing)
        {
            _mirrorsLeap = false;
            return;
        }
        var on = landing.LeapPoint(Velocity) + new Vector3(0f, BodyHalfHeight, 0f);
        if (!_mirrorsLeap) _leapLag = stood - on;
        _mirrorsLeap = true;
        _leapLag *= MathF.Exp(-GardenBossConfig.LeapCatchUpRate * deltaTime);
        Position = on + _leapLag;
    }

    // --- Looks ---

    /// <inheritdoc />
    protected override IReadOnlyList<(string Event, GardenBossCue Cue)> CueEvents => Cues;

    /// <inheritdoc />
    protected override void SetGait()
    {
        if (Dormant) Animation.SetGait(DormantClip, DormantClip, 1f);
        else if (Stuck) Animation.SetGait(StuckClip, StuckClip, 1f);
        else if (Charging) Animation.SetGait(GallopClip, GallopClip, GardenBossConfig.GallopClipSpeed, 0.1f);
        else Animation.SetGait(EntityAnimator.IdleClip, EntityAnimator.WalkClip, GardenBossConfig.WalkClipSpeed);
    }

    /// <summary>A warm flush over its body while it rages.</summary>
    public override Vector4 BodyTint =>
        Raging && !IsDying ? new Vector4(RageLinear, JuiceConfig.GardenRageTint) : Vector4.Zero;

    /// <inheritdoc />
    public override BodyDecay DecayOf(string part) => IsDying ? StagDecay.Of(part, DeathAge, Feet.Y) : default;

    /// <summary>What comes out of its dead body, put on it by the show; null while it lives and on a server.</summary>
    internal StagAfterlife? Afterlife { get; set; }

    /// <summary>Throws, naming the model file, unless the model holds every loop, every move's clip and the events its
    /// fight waits for.</summary>
    public static void ValidateContent(EntityType type)
    {
        const string kind = "Antlered One";
        EntityContract.RequireParts(type, kind, ["Body", "Head", $"{GardenProps.Root}_1", $"{GardenProps.Boulder}_1"]);
        foreach (var clip in (string[])
                 [EntityAnimator.IdleClip, EntityAnimator.WalkClip, DormantClip, GallopClip, StuckClip, DeathClip, .. Clips])
            EntityContract.RequireClip(type, kind, clip);
        RequireMoveEvent(AntlerMove.Paw, GoEvent);
        RequireMoveEvent(AntlerMove.Antlers, ImpactEvent);
        RequireMoveEvent(AntlerMove.Stomp, ImpactEvent);
        RequireMoveEvent(AntlerMove.Kick, ImpactEvent);
        RequireMoveEvent(AntlerMove.Bellow, RoarEvent);
        RequireMoveEvent(AntlerMove.Leap, LeaveEvent);
        RequireMoveEvent(AntlerMove.Leap, ImpactEvent);

        void RequireMoveEvent(AntlerMove move, string eventName) =>
            EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, ClipOf(move)), eventName);
    }
}
