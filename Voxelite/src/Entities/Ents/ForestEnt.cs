using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.Entities.Ents;

/// <summary>
/// The forest ent: a surface boss that passes for one of the forest's oaks until somebody strikes it. Asleep it is a tree
/// (<see cref="IsConcealed"/>), drawn as a real one (<see cref="EntOak"/>) with only its tells added: it stands on the
/// block grid, nothing names it or shows it on a map, and it neither moves nor is hurt. A blow wakes it: it tears itself
/// out of the ground (<see cref="EntMove.Rise"/>), and from then on it has a boss bar, walks on its roots and fights
/// (<see cref="EntFight"/>) round the place it grew at (<see cref="Home"/>), where it roots itself again, whole, once
/// everybody left. A <see cref="GardenBoss"/> without a hall: the ground marks, their wire and their roots and boulders are
/// that body's. Main thread only.
/// </summary>
public sealed class ForestEnt : GardenBoss
{
    /// <summary>The entity file name (<c>assets/data/entities/forest_ent.json</c>).</summary>
    public const string EntityName = "forest_ent";

    /// <summary>Timeline events: a blow landing, its fists' second one, its crown rustling and its roar.</summary>
    public const string ImpactEvent = "impact";
    public const string PoundEvent = "pound";
    public const string RustleEvent = "rustle";
    public const string RoarEvent = "roar";

    // The groups of its rig that lie on the oak it passes for: the knots and the split, and the root too many
    private const string TellFacePart = "TellFace";
    private const string TellRootPart = "TellRoot";

    // The loop under a waking or settling clip changes this long into it, while the clip hides all of it
    private const float GaitSwitchSeconds = 0.5f;

    private const int RagingBit = 1;
    private const int SproutingBit = 2;

    // The clip of each move, in EntMove's order
    private static readonly string[] Clips = ["rise", "settle", "slam", "sweep", "grasp", "shake", "stomp", "rage", "topple", "quake", "backhand"];

    private static readonly (string, GardenBossCue)[] Cues =
    [
        ("split", GardenBossCue.Peel), ("tear", GardenBossCue.Burst), (RoarEvent, GardenBossCue.Roar),
        ("lash", GardenBossCue.Lash), (RustleEvent, GardenBossCue.Hoof), ("wilt", GardenBossCue.Wilt),
        ("fall", GardenBossCue.Fall), ("knee", GardenBossCue.Ram),
    ];

    private static readonly Vector3 RageLinear = ColorSpace.SrgbToLinear(JuiceConfig.GardenRageColor);

    // Seconds until one slain in its sleep dies; null for any other
    private float? _doomed;

    private IReadOnlyList<TreeCell>? _crown;
    private (int X, int Y, int Z) _crownFoot;

    // How long it has been growing out of the acorn it was planted as
    private float _sprouted;

    // Long past, for a mirror that first sees it in the middle of a fight
    private float _sinceMove = float.MaxValue;

    /// <param name="position">The body center.</param>
    public ForestEnt(EntityType type, Vector3 position) : base(type, position, ForestEntConfig.WalkClipSpeed)
    {
        Fighting = new EntFight(this);
    }

    /// <summary>What it does when, on the authoritative side.</summary>
    internal EntFight Fighting { get; }

    /// <summary>The foot of the tree it is, where it wakes and roots itself again: null until it was rooted.</summary>
    public Vector3? Home { get; private set; }

    /// <summary>The yaw it sleeps at.</summary>
    internal float HomeYaw { get; private set; }

    /// <summary>The site cell it stands for, remembered once it is slain; null for one placed by hand.</summary>
    internal (int X, int Z)? Cell { get; set; }

    /// <summary>Whether it rages: under half its health, faster in everything.</summary>
    public bool Raging { get; internal set; }

    /// <summary>The way it walks on the ground plane (x, z), at most 1 long; its fight sets it.</summary>
    internal Vector2 Stride { get; set; }

    /// <summary>Whether something it cannot step onto stopped it last frame.</summary>
    internal bool Blocked { get; private set; }

    /// <summary>The move started last.</summary>
    public EntMove Move => (EntMove)CurrentVariant;

    /// <summary>Whether it is on its way out of the ground, or back into it for good: nothing hurts it, and it has no boss
    /// bar.</summary>
    public bool IsChanging => Animation.IsPlaying(ClipOf(EntMove.Rise)) || Move == EntMove.Settle;

    /// <summary>Whether it is still growing out of the ground, from an acorn somebody planted (<see cref="Sprout"/>). It is
    /// asleep meanwhile, but nothing wakes it before it is grown; then it wakes by itself.</summary>
    public bool Sprouting { get; private set; }

    /// <summary>How much of its oak has grown, 0 to 1; 1 for one nobody planted.</summary>
    public float Grown => Sprouting ? MathUtils.Clamp01(_sprouted / ForestEntConfig.SproutSeconds) : 1f;

    /// <summary>Whether it is drawn as the oak it passes for rather than as itself.</summary>
    public bool StandsAsOak => Dormant;

    /// <summary>Whether it was slain in its sleep and stands up only to die.</summary>
    internal bool IsDoomed => _doomed != null;

    /// <summary>The foot cell of the oak it passes for.</summary>
    internal (int X, int Y, int Z) OakFoot
    {
        get
        {
            var feet = Feet;
            return ((int)MathF.Floor(feet.X), (int)MathF.Round(feet.Y), (int)MathF.Floor(feet.Z));
        }
    }

    /// <summary>The blocks that come off that oak as it wakes, the first to go first (<see cref="EntOak.ShedOrder"/>).</summary>
    internal IReadOnlyList<TreeCell> Crown
    {
        get
        {
            var foot = OakFoot;
            if (_crown == null || _crownFoot != foot) _crown = EntOak.ShedOrder(EntOak.Grow(foot.X, foot.Y, foot.Z), foot);
            _crownFoot = foot;
            return _crown;
        }
    }

    /// <summary>How many of the <see cref="ForestEntConfig.ShedStages"/> steps its crown has come off in: none (0) asleep.</summary>
    internal int ShedStage => (int)MathF.Round((1f - CrownShare) * ForestEntConfig.ShedStages);

    /// <summary>How much of that oak's crown there is: all of it (1) while it sleeps, none (0) while it is up. In between
    /// its blocks come off one after another as it wakes, and close round it again as it settles.</summary>
    public float CrownShare
    {
        get
        {
            if (Dormant) return 1f;
            if (IsDying) return 0f;
            if (Animation.IsPlaying(ClipOf(EntMove.Rise))) return CrownLeft(Animation.ActionProgress);
            if (Move != EntMove.Settle) return 0f;
            // Settled but not asleep yet: a client has the clip's end before the server's word
            return Animation.IsPlaying(ClipOf(EntMove.Settle)) ? CrownLeft(1f - Animation.ActionProgress) : 1f;
        }
    }

    // What is left of the oak's crown this far through its waking
    private static float CrownLeft(float risen) =>
        1f - MathUtils.SmoothStep(ForestEntConfig.CrownFallFrom, ForestEntConfig.CrownFallTo, risen);

    /// <summary>As an oak it shows only what gives it away; the tree itself is drawn from blocks.</summary>
    public override bool ShowsPart(string part) => !StandsAsOak || (!Sprouting && part is TellFacePart or TellRootPart);

    /// <summary>The clip of <paramref name="move"/>.</summary>
    public static string ClipOf(EntMove move) => Clips[(int)move];

    /// <inheritdoc />
    public override string AttackClip => ClipOf(EntMove.Slam);

    /// <inheritdoc />
    protected override int AttackVariants => Clips.Length;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => Clips[variant];

    /// <inheritdoc />
    protected override float BaseBodyHeight => ForestEntConfig.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => ForestEntConfig.HalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => ForestEntConfig.WalkSpeed[Raging ? 1 : 0];

    /// <inheritdoc />
    protected override float JumpSpeed => MobConfig.StepJumpSpeed;

    // One set aside asleep (or taken off a client's list) is gone at once: a tree does not die of nobody looking
    /// <inheritdoc />
    public override float DeathSeconds => Dormant ? 0.01f : EntDeathConfig.Seconds;

    /// <inheritdoc />
    public override bool IsBoss => !Dormant && !IsChanging;

    /// <inheritdoc />
    public override bool IsConcealed => Dormant;

    /// <summary>Asleep it is set aside once nobody is near rather than simulated (<c>ForestEntManager.Park</c>).</summary>
    public override bool IsKept => Dormant;

    // Before it rages every wind-up plays slower than authored: the tell
    /// <inheritdoc />
    protected override float WindupFactorOf(int variant) =>
        !Raging && (EntMove)variant is EntMove.Slam or EntMove.Sweep or EntMove.Grasp or EntMove.Shake or EntMove.Stomp or EntMove.Topple or EntMove.Quake
            ? ForestEntConfig.CalmWindupFactor
            : 1f;

    /// <inheritdoc />
    private protected override GardenFight CreateFight(in GardenArena arena) =>
        throw new NotSupportedException("A forest ent fights in the open (EntFight), never in a hall.");

    // --- Its place ---

    /// <summary>Makes <paramref name="feet"/> its place and stands it there at <paramref name="yaw"/>.</summary>
    internal void Root(Vector3 feet, float yaw)
    {
        Home = feet;
        HomeYaw = yaw;
        GoHome();
    }

    /// <summary>Has it grow from nothing on its place, to wake as soon as it is a whole tree.</summary>
    internal void Sprout()
    {
        Sprouting = true;
        _sprouted = 0f;
        Cue(GardenBossCue.Sprout);
    }

    /// <summary>Ends its growing, for its fight to wake it.</summary>
    internal void FinishSprouting() => Sprouting = false;

    /// <summary>Stands it on its place as it sleeps there.</summary>
    internal void GoHome()
    {
        if (Home is not { } home) return;
        Position = home + new Vector3(0f, BodyHeight * 0.5f, 0f);
        Facing = HomeYaw;
        Stride = Vector2.Zero;
        SetVelocity(Vector3.Zero);
    }

    /// <summary>Starts <paramref name="move"/>, standing still: its clip, counted with the attacks.</summary>
    internal void Begin(EntMove move)
    {
        Stride = Vector2.Zero;
        StartAttack((int)move);
    }

    /// <inheritdoc />
    protected override void OnAttackStarted(int variant) => _sinceMove = 0f;

    /// <summary>How long after <paramref name="move"/> starts its clip reaches <paramref name="eventName"/>, never less
    /// than the shortest warning.</summary>
    internal float SecondsTo(EntMove move, string eventName) =>
        MathF.Max(GardenBossConfig.MinAnnounceSeconds, EventSeconds((int)move, eventName));

    /// <summary>Turns toward <paramref name="yaw"/> at its pace, and says whether it now faces it.</summary>
    internal bool TurnTo(float yaw, float deltaTime)
    {
        var step = ForestEntConfig.TurnRate[Raging ? 1 : 0] * deltaTime;
        var off = MathF.IEEERemainder(yaw - Facing, MathF.Tau);
        Facing += Math.Clamp(off, -step, step);
        return MathF.Abs(off) <= GardenBossConfig.FaceToleranceRadians + step;
    }

    /// <summary>The yaw that faces the ground-plane <paramref name="point"/>.</summary>
    internal float YawTo(Vector2 point)
    {
        var to = point - Ground;
        return to.LengthSquared() < 0.01f ? Facing : YawOf(new Vector3(to.X, 0f, to.Y));
    }

    // It walks as any mob does, but a tree does not even fall
    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime, ChunkManager chunks)
    {
        if (Home == null) Root(Feet, Facing);
        var (x, y, z) = Position.BlockCell();
        if (Dormant || chunks.ChunkAt(x, y, z) == null)
        {
            SetVelocity(Vector3.Zero);
            Animation.Update(deltaTime, 0f);
            return;
        }
        var stride = IsDying ? Vector3.Zero : new Vector3(Stride.X, 0f, Stride.Y);
        Blocked = HitWall && stride != Vector3.Zero && WallAhead(stride, chunks);
        Walk(stride, null, WalkSpeed * MoveFactor, WalkSpeed * MoveFactor, Blocked ? 0f : JumpSpeed, deltaTime, chunks);
    }

    // Whether what stands before it is higher than the step it can take
    private bool WallAhead(Vector3 way, ChunkManager chunks)
    {
        var ahead = Feet + Vector3.Normalize(way) * (BodyHalfWidth + 0.6f);
        for (var height = 1; height < ForestEntConfig.Height; height++)
        {
            var (x, y, z) = (ahead + new Vector3(0f, height + 0.1f, 0f)).BlockCell();
            if (chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsSolid(id)) return true;
        }
        return false;
    }

    /// <inheritdoc />
    protected override void Restore()
    {
        base.Restore();
        Raging = false;
    }

    // --- Damage ---

    /// <summary>A blow counts while it is awake and out of the ground, from anywhere it could answer to; one in its sleep
    /// wakes it.</summary>
    public override int ScaleDamage(int amount, Vector3 from)
    {
        if (!Counts(amount, from) || IsChanging) return 0;
        return Home is { } home && !EntFight.InReach(home, from) ? 0 : base.ScaleDamage(amount, from);
    }

    /// <summary>Nothing hurts it in its sleep, but whatever would (a fire) wakes it.</summary>
    public override void TakeDamage(int amount)
    {
        if (Counts(amount, Position) && !IsChanging) base.TakeDamage(amount);
    }

    /// <summary>Slain in its sleep it falls as itself, not as the oak it passes for, which would only be gone: it wakes, and dies
    /// a moment later. A client takes one that leaves the server's list asleep for one set aside, so it has to hear that it
    /// woke first.</summary>
    public override void Slay()
    {
        if (Dormant)
        {
            FinishSprouting();
            Wake(1);
            _doomed = ForestEntConfig.SlainAsleepSeconds;
        }
        else if (_doomed is null or <= 0f) base.Slay();
    }

    // --- The wire ---

    /// <inheritdoc />
    protected override int PackStance() => (Raging ? RagingBit : 0) | (Sprouting ? SproutingBit : 0);

    /// <inheritdoc />
    protected override void MirrorStance(int stance)
    {
        Raging = (stance & RagingBit) != 0;
        var sprouting = (stance & SproutingBit) != 0;
        if (sprouting && !Sprouting) Sprout();
        else if (!sprouting) FinishSprouting();
    }

    /// <inheritdoc />
    protected override int StanceShowing(string clip) => 0;

    // --- Looks ---

    /// <inheritdoc />
    protected override IReadOnlyList<(string Event, GardenBossCue Cue)> CueEvents => Cues;

    /// <inheritdoc />
    protected override void SetGait()
    {
        var changed = _sinceMove >= GaitSwitchSeconds;
        var asleep = Dormant || Move == EntMove.Rise && !changed || Move == EntMove.Settle && changed;
        // One nobody woke yet stands as a tree from its first frame
        if (asleep) Animation.SetGait(DormantClip, DormantClip, 1f, _sinceMove == float.MaxValue ? 0f : EntityAnimator.GaitBlendSeconds);
        else Animation.SetGait(EntityAnimator.IdleClip, EntityAnimator.WalkClip, ForestEntConfig.WalkClipSpeed);
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _sinceMove += scaledDelta;
        _sprouted += scaledDelta;
        if (_doomed is > 0f && (_doomed -= scaledDelta) <= 0f) Slay();
        base.TickCooldowns(scaledDelta);
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        _sinceMove += deltaTime;
        _sprouted += deltaTime;
        base.AnimateMirror(deltaTime);
    }

    /// <summary>A warm flush over its body while it rages.</summary>
    public override Vector4 BodyTint =>
        Raging && !IsDying ? new Vector4(RageLinear, JuiceConfig.GardenRageTint) : Vector4.Zero;

    /// <inheritdoc />
    public override BodyDecay DecayOf(string part) => IsDying ? EntDecay.Of(part, DeathAge, Feet.Y) : default;

    /// <summary>Throws, naming the model file, unless the model holds both loops, every move's clip and the events its
    /// fight waits for.</summary>
    public static void ValidateContent(EntityType type)
    {
        const string kind = "Forest Ent";
        EntityContract.RequireParts(type, kind,
            ["Body", "Crown", TellFacePart, TellRootPart, $"{GardenProps.Root}_1", $"{GardenProps.Boulder}_1"]);
        foreach (var clip in (string[]) [EntityAnimator.IdleClip, EntityAnimator.WalkClip, DormantClip, DeathClip, .. Clips])
            EntityContract.RequireClip(type, kind, clip);
        RequireMoveEvent(EntMove.Slam, ImpactEvent);
        RequireMoveEvent(EntMove.Sweep, ImpactEvent);
        RequireMoveEvent(EntMove.Grasp, ImpactEvent);
        RequireMoveEvent(EntMove.Stomp, ImpactEvent);
        RequireMoveEvent(EntMove.Shake, RustleEvent);
        RequireMoveEvent(EntMove.Topple, ImpactEvent);
        RequireMoveEvent(EntMove.Quake, ImpactEvent);
        RequireMoveEvent(EntMove.Quake, PoundEvent);
        RequireMoveEvent(EntMove.Backhand, ImpactEvent);

        void RequireMoveEvent(EntMove move, string eventName) =>
            EntityContract.RequireEvent(type, kind, EntityContract.RequireClip(type, kind, ClipOf(move)), eventName);
    }
}
