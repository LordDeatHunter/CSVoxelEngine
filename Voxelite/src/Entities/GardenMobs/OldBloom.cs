using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs.Deaths;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The Old Bloom: a giant flower rooted in the middle of the garden dungeon's last hall. It never moves or turns. Its
/// health is three hearts of a third each, set round its stalk a third of a turn apart; nothing else of it can be hurt.
/// Covered by its petals (<see cref="Open"/> false) they cannot either; while it rests with its petals peeled back, a blow
/// lands on the nearest living heart that looks to where the blow came from, and never on more than that one. A heart that
/// dies stays dark, makes it cover itself at once (<see cref="HeartDue"/>) and starts the next <see cref="Phase"/>. A blow
/// on its cover only sets the leaf it fell on swaying (<see cref="Leaves"/>). The
/// hearts' health rides its entry's velocity field, since it has no velocity. Its fight is <see cref="BloomFight"/>'s.
/// </summary>
public sealed class OldBloom : GardenBoss
{
    /// <summary>The entity file name (<c>assets/data/entities/old_bloom.json</c>).</summary>
    public const string EntityName = "old_bloom";

    /// <summary>The loop it rests in with its petals open.</summary>
    public const string OpenClip = "open";

    /// <summary>The loop it cowers in, wrapped tight and shuddering, while it gets over a dead heart.</summary>
    public const string RecoverClip = "recover";

    /// <summary>Timeline events: a quake's shock, the seeds leaving the crown, the hearts bare.</summary>
    public const string ImpactEvent = "impact";
    public const string ReleaseEvent = "release";
    public const string BareEvent = "bare";

    // The part of each heart, and of the dark one that takes its place
    private static readonly string[] HeartParts = ["Heart_1", "Heart_2", "Heart_3"];
    private static readonly string[] DeadHeartParts = ["HeartDead_1", "HeartDead_2", "HeartDead_3"];

    private const int OpenBit = 1;
    private const int RecoveringBit = 2;
    private const int LeafShift = 2;

    // The clip of each move, in BloomMove's order
    private static readonly string[] Clips =
        ["rise", "whip", "sweep", "quake", "seeds", "spokes", "peel", "close", "shriek"];

    private static readonly (string, GardenBossCue)[] Cues =
    [
        ("roar", GardenBossCue.Roar), ("peel", GardenBossCue.Peel), ("lash", GardenBossCue.Lash),
        ("wilt", GardenBossCue.Wilt), ("fall", GardenBossCue.Fall),
    ];

    private readonly int[] _hearts = new int[GardenBossConfig.Hearts];
    private readonly float[] _shares = new float[GardenBossConfig.Hearts];
    private int _struckHeart = -1;
    private bool _heartsKnown;
    private bool _stanceKnown;

    /// <param name="position">The body center, over the floor it is rooted in.</param>
    public OldBloom(EntityType type, Vector3 position) : base(type, position, 1f) => FillHearts();

    /// <summary>Whether its petals are peeled back, its living hearts bare.</summary>
    public bool Open { get; internal set; }

    /// <summary>Whether it is getting over a dead heart, cowering while the rocks it shook loose come down.</summary>
    public bool Recovering { get; internal set; }

    /// <summary>Whether a heart just died and its shriek is still to play.</summary>
    internal bool HeartDue { get; set; }

    /// <summary>The leaves that cover it, and which of them a blow just set swaying.</summary>
    internal BloomLeaves Leaves { get; } = new();

    /// <summary>What is left of heart <paramref name="heart"/> (0..2), in health points.</summary>
    public int HeartHealth(int heart) => _hearts[heart];

    /// <summary>How many of its hearts are dead.</summary>
    public int DeadHearts
    {
        get
        {
            var dead = 0;
            foreach (var heart in _hearts)
                if (heart <= 0) dead++;
            return dead;
        }
    }

    /// <summary>The fight's phase, 1..3: one more than its dead hearts.</summary>
    public int Phase => Math.Min(DeadHearts + 1, GardenBossConfig.Hearts);

    /// <summary>The side of the stalk heart <paramref name="heart"/> looks out of, a unit vector on the ground.</summary>
    public static Vector3 HeartSide(int heart)
    {
        var (sin, cos) = MathF.SinCos(MathF.Tau * heart / GardenBossConfig.Hearts);
        return new Vector3(sin, 0f, -cos);
    }

    /// <summary>The middle of heart <paramref name="heart"/>.</summary>
    public Vector3 HeartPoint(int heart) =>
        Feet + HeartSide(heart) * GardenBossConfig.HeartRadius + new Vector3(0f, GardenBossConfig.HeartHeight, 0f);

    /// <summary>Each heart's share of its own full health: the boss bar shows three bars.</summary>
    public override IReadOnlyList<float> BossBarParts
    {
        get
        {
            for (var i = 0; i < _hearts.Length; i++)
                _shares[i] = Math.Clamp(_hearts[i] / (float)Math.Max(1, FullHeart(i)), 0f, 1f);
            return _shares;
        }
    }

    /// <inheritdoc />
    public override string AttackClip => Clips[0];

    /// <inheritdoc />
    protected override int AttackVariants => Clips.Length;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => Clips[variant];

    /// <summary>The clip of <paramref name="move"/>.</summary>
    public static string ClipOf(BloomMove move) => Clips[(int)move];

    /// <inheritdoc />
    protected override float BaseBodyHeight => GardenBossConfig.BloomHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => GardenBossConfig.BloomHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => 0f;

    /// <inheritdoc />
    public override float DeathSeconds => GardenDeathConfig.BloomDeathSeconds;

    /// <inheritdoc />
    private protected override GardenFight CreateFight(in GardenArena arena) => new BloomFight(this, arena);

    // Each dead heart makes it quicker to strike; what only opens or covers it plays as authored
    /// <inheritdoc />
    protected override float WindupFactorOf(int variant) =>
        (BloomMove)variant is BloomMove.Sweep or BloomMove.Quake or BloomMove.Seeds
            ? GardenBossConfig.At(GardenBossConfig.BloomWindupFactor, Phase - 1)
            : 1f;

    /// <summary>Its petals are off its hearts, and its spores burst out.</summary>
    internal void Bare()
    {
        Open = true;
        Cue(GardenBossCue.Burst);
    }

    /// <summary>Starts <paramref name="move"/>: its clip, counted with the attacks.</summary>
    internal void Begin(BloomMove move) => StartAttack((int)move);

    /// <summary>How long after <paramref name="move"/> starts its clip reaches <paramref name="eventName"/>.</summary>
    internal float SecondsTo(BloomMove move, string eventName) => EventSeconds((int)move, eventName);

    // --- Hearts ---

    // A pool that does not split into three leaves its odd points to the first hearts
    private int FullHeart(int heart) =>
        MaxHealth / GardenBossConfig.Hearts + (heart < MaxHealth % GardenBossConfig.Hearts ? 1 : 0);

    private void FillHearts()
    {
        for (var i = 0; i < _hearts.Length; i++) _hearts[i] = FullHeart(i);
    }

    /// <inheritdoc />
    protected override void Restore()
    {
        base.Restore();
        FillHearts();
        Open = false;
        Recovering = false;
        HeartDue = false;
        _struckHeart = -1;
    }

    /// <inheritdoc />
    private protected override float[] TakeWounds() =>
        [_hearts[0] / (float)FullHeart(0), _hearts[1] / (float)FullHeart(1), _hearts[2] / (float)FullHeart(2)];

    /// <inheritdoc />
    private protected override void ApplyWounds(float[] wounds)
    {
        Health = 0;
        for (var i = 0; i < _hearts.Length; i++) Health += _hearts[i] = ShareOf(FullHeart(i), wounds[i]);
    }

    /// <summary>
    /// The living heart a blow from <paramref name="from"/> lands on, or -1: the one that looks most toward it, of those
    /// that look its way at all, so a dead heart's side stays shut until the striker walks round. A blow from the stalk's
    /// own middle (a burst all round it) finds the first living one.
    /// </summary>
    public int HeartFacing(Vector3 from)
    {
        var to = new Vector3(from.X - Position.X, 0f, from.Z - Position.Z);
        var best = -1;
        var most = to.LengthSquared() < 0.05f ? -1f : 0f;
        if (most == 0f) to = Vector3.Normalize(to);
        for (var i = 0; i < _hearts.Length; i++)
        {
            var toward = Vector3.Dot(HeartSide(i), to);
            if (_hearts[i] <= 0 || toward <= most) continue;
            most = toward;
            best = i;
        }
        return best;
    }

    /// <summary>All of a blow at the bare heart it finds (<see cref="HeartFacing"/>); nothing while its petals cover it,
    /// while it sleeps, or on a side with no living heart. A blow its petals stop sets the one it fell on swaying.</summary>
    public override int ScaleDamage(int amount, Vector3 from)
    {
        _struckHeart = -1;
        if (amount > 0 && !Open && !IsDying) Leaves.Strike(from - Position);
        if (!Counts(amount, from) || !Open) return 0;
        _struckHeart = HeartFacing(from);
        return _struckHeart < 0 ? 0 : base.ScaleDamage(amount, from);
    }

    /// <summary>Takes health off one bare heart, never past that heart: the one the blow found
    /// (<see cref="ScaleDamage"/>), or the first living one for harm with no direction (poison). Covered it takes none.
    /// A heart that dies while others live covers those at once.</summary>
    public override void TakeDamage(int amount)
    {
        var heart = _struckHeart;
        _struckHeart = -1;
        if (amount <= 0 || !Open || IsDying) return;
        if (heart < 0) heart = Array.FindIndex(_hearts, static left => left > 0);
        if (heart < 0) return;

        amount = Math.Min(amount, _hearts[heart]);
        base.TakeDamage(amount);
        _hearts[heart] -= amount;
        if (_hearts[heart] > 0) return;
        Cue(GardenBossCue.HeartLost);
        if (IsDead) return;
        Open = false;
        HeartDue = true;
    }

    /// <summary>Only its hearts bleed, not the leaves over them.</summary>
    public override bool Bleeds => Open || IsDead;

    /// <summary>Its whole body stops a missile while it is covered; bare, only a living heart does, so one that misses
    /// them flies on.</summary>
    public override bool OverlapsBox(Vector3 center, float halfExtent)
    {
        if (!Open) return base.OverlapsBox(center, halfExtent);
        var reach = halfExtent + GardenBossConfig.HeartHalfExtent;
        for (var i = 0; i < _hearts.Length; i++)
        {
            if (_hearts[i] <= 0) continue;
            var d = Vector3.Abs(center - HeartPoint(i));
            if (d.X <= reach && d.Y <= reach && d.Z <= reach) return true;
        }
        return false;
    }

    /// <summary>A swing aims at the bare heart that looks toward <paramref name="from"/>, else at its middle.</summary>
    public override Vector3? AimPointFrom(Vector3 from) =>
        Open && HeartFacing(from) is >= 0 and var heart ? HeartPoint(heart) : Position;

    // --- The wire ---

    /// <inheritdoc />
    protected override int PackStance() =>
        (Open ? OpenBit : 0) | (Recovering ? RecoveringBit : 0) | Leaves.Packed << LeafShift;

    /// <inheritdoc />
    protected override void MirrorStance(int stance)
    {
        var open = (stance & OpenBit) != 0;
        if (_stanceKnown && open && !Open) Cue(GardenBossCue.Burst);
        Open = open;
        Recovering = (stance & RecoveringBit) != 0;
        Leaves.Mirror(stance >> LeafShift, first: !_stanceKnown);
        _stanceKnown = true;
    }

    /// <summary>The health of its three hearts: it never has a velocity to send.</summary>
    public override Vector3 NetVector => new(_hearts[0], _hearts[1], _hearts[2]);

    /// <summary>A mirror takes its hearts' health; one that went dark since the last snapshot is shown bursting.</summary>
    public override Vector3 MirrorVector(Vector3 vector)
    {
        for (var i = 0; i < _hearts.Length; i++)
        {
            var left = Math.Clamp((int)MathF.Round(vector[i]), 0, FullHeart(i));
            if (_heartsKnown && left == 0 && _hearts[i] > 0) Cue(GardenBossCue.HeartLost);
            _hearts[i] = left;
        }
        _heartsKnown = true;
        return Vector3.Zero;
    }

    /// <inheritdoc />
    protected override int StanceShowing(string clip) => clip switch
    {
        OpenClip => OpenBit,
        RecoverClip => RecoveringBit,
        _ => 0,
    };

    // --- Looks ---

    /// <inheritdoc />
    protected override IReadOnlyList<(string Event, GardenBossCue Cue)> CueEvents => Cues;

    /// <inheritdoc />
    protected override void SetGait()
    {
        var clip = Dormant ? DormantClip : Open ? OpenClip : Recovering ? RecoverClip : EntityAnimator.IdleClip;
        Animation.SetGait(clip, clip, 1f);
    }

    /// <inheritdoc />
    private protected override void TickParts(float deltaTime) => Leaves.Tick(deltaTime);

    /// <summary>A heart glows while it lives; dead, the dark one takes its place. A struck leaf sways over its clip.</summary>
    public override void PosePartsAt(RigSkeleton skeleton, in Matrix4x4 root, Span<Matrix4x4> parts)
    {
        base.PosePartsAt(skeleton, root, parts);
        Leaves.Pose(skeleton, root, parts);
        for (var i = 0; i < _hearts.Length; i++)
            // Dying, all three flare up once more, to go out one after another (BloomDecay)
            Hide(skeleton, (_hearts[i] > 0 || IsDying ? DeadHeartParts : HeartParts)[i], parts);
    }

    /// <inheritdoc />
    public override BodyDecay DecayOf(string part) =>
        IsDying ? BloomDecay.Of(part, Array.IndexOf(HeartParts, part), DeathAge, Feet.Y) : default;

    /// <summary>Throws, naming the model file, unless the model holds its hearts, living and dead, every loop, every
    /// move's clip and the events its fight waits for.</summary>
    public static void ValidateContent(EntityType type)
    {
        const string kind = "Old Bloom";
        EntityContract.RequireParts(type, kind,
            [.. HeartParts, .. DeadHeartParts, .. Array.ConvertAll(BloomLeaves.Parts, static part => part.Leaf),
                $"{GardenProps.Root}_1", $"{GardenProps.Thorn}_1",
                $"{GardenProps.Boulder}_1", $"{GardenProps.Seed}_1",
                $"{GardenProps.Vine}_{GardenBossConfig.Hearts * GardenBossConfig.SweepLinks[^1]}"]);
        foreach (var clip in (string[])[EntityAnimator.IdleClip, DormantClip, OpenClip, RecoverClip, DeathClip, .. Clips])
            EntityContract.RequireClip(type, kind, clip);
        RequireMoveEvent(BloomMove.Quake, ImpactEvent);
        RequireMoveEvent(BloomMove.Seeds, ReleaseEvent);
        RequireMoveEvent(BloomMove.Peel, BareEvent);

        void RequireMoveEvent(BloomMove move, string eventName) =>
            EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, ClipOf(move)), eventName);
    }
}
