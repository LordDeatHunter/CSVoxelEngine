using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.CaveMobs;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>
/// The mummy: the desert pyramid's undead, a slow, tough <see cref="MeleeBrute"/> that hits hard. In reach it swings
/// (the <c>melee</c> clip); a target a few blocks off draws its lunge (the <c>lunge</c> clip), a leap at the clip's
/// <c>leap</c> event and a heavier blow at its <c>impact</c>. It rises from its sarcophagus (<c>rise</c>) when a body comes
/// near or a trap or the pharaoh wakes it, and on the desert's sand it climbs out of the ground (<c>spawn</c>), mostly at
/// night; such a surface mummy sinks back by day (<see cref="BeginSink"/>), one that rose by day only once its leave
/// (<see cref="DayLeave"/>) is spent. Undead, and weak to fire (its entity file's
/// <c>weakTo</c>). Main thread only.
/// </summary>
public sealed class Mummy : MeleeBrute
{
    /// <summary>The entity file name (<c>assets/data/entities/mummy.json</c>).</summary>
    public const string EntityName = "mummy";

    public const string LungeClip = "lunge";
    public const string RiseClip = "rise";

    /// <summary>Timeline event on the lunge clip at which the body leaves the ground.</summary>
    public const string LeapEvent = "leap";

    // The attack variants: the swing and the lunge
    private const int MeleeVariant = 0;
    private const int LungeVariant = 1;

    // The item field's bit that says the mummy is sinking back into the sand
    private const byte SinkingNetBit = 0x80;

    private static readonly BruteTuning Tune = new(PyramidMobConfig.MummyHeight, PyramidMobConfig.MummyHalfExtent,
        PyramidMobConfig.MummyWalkSpeed, PyramidMobConfig.MummyJumpSpeed, PyramidMobConfig.MummyShoveSpeed,
        PyramidMobConfig.MummyMeleeReach, PyramidMobConfig.MummyStandoffBlocks, PyramidMobConfig.MummyMeleeDamage,
        PyramidMobConfig.MummyMeleeCooldownSeconds, PyramidMobConfig.MummyKnockbackSpeed,
        PyramidMobConfig.MummyKnockbackLift, 0f);

    private float _lungeCooldown;
    private float _sinkTime = -1f;
    private float _dayLeave;

    /// <param name="type">The kind, with its model and clips.</param>
    /// <param name="position">The body center it stands at.</param>
    /// <param name="entrance">The clip it opens with.</param>
    public Mummy(EntityType type, Vector3 position, MummyEntrance entrance)
        : base(type, position, 0, PyramidMobConfig.MummyWalkClipSpeed, spawnIn: false)
    {
        Entrance = entrance;
        GuardsPyramid = entrance == MummyEntrance.Rise;
        if (entrance == MummyEntrance.Sand) Animation.Play(SpawnClip);
        else if (entrance == MummyEntrance.Rise) Animation.Play(RiseClip);
    }

    /// <summary>How this mummy came into the world.</summary>
    public MummyEntrance Entrance { get; }

    /// <inheritdoc />
    public override BruteTuning Tuning => Tune;

    /// <inheritdoc />
    public override bool IsUndead => true;

    /// <inheritdoc />
    public override float DeathSeconds => PyramidMobConfig.MummyDeathSeconds;

    /// <inheritdoc />
    protected override int AttackVariants => 2;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant == LungeVariant ? LungeClip : MeleeClip;

    /// <summary>Whether its entrance clip (out of the sand or the sarcophagus) still plays.</summary>
    public bool IsEntering => Animation.IsPlaying(SpawnClip) || Animation.IsPlaying(RiseClip);

    /// <summary>Whether it is sinking back into the sand.</summary>
    public bool IsSinking => _sinkTime >= 0f;

    /// <summary>Whether it has sunk all the way: the manager lets it go, dropping nothing.</summary>
    public bool HasSunk => _sinkTime >= PyramidMobConfig.SinkSeconds;

    /// <summary>Whether it guards a pyramid, where players come in metal, and so hits harder than one out on the sand
    /// (<see cref="GuardPyramid"/>). Authoritative state only: a client never bills a blow.</summary>
    public bool GuardsPyramid { get; private set; }

    /// <summary>Makes it one of a pyramid's own: risen from a sarcophagus, or restored from a save inside one.</summary>
    public void GuardPyramid() => GuardsPyramid = true;

    /// <summary>The hit of the blow under way: the lunge's or the swing's.</summary>
    public int StrikeDamage => (CurrentVariant == LungeVariant, GuardsPyramid) switch
    {
        (true, true) => PyramidMobConfig.PyramidMummyLungeDamage,
        (true, false) => PyramidMobConfig.MummyLungeDamage,
        (false, true) => PyramidMobConfig.PyramidMummyMeleeDamage,
        _ => MeleeDamage,
    };

    /// <summary>The reach of the blow under way.</summary>
    public float StrikeReach => CurrentVariant == LungeVariant ? PyramidMobConfig.MummyLungeReach : Tuning.MeleeReach;

    /// <summary>Whether the blow under way lands on a player whose eye is at <paramref name="eye"/>.</summary>
    public bool StrikeReaches(Vector3 eye) => MobTargets.InMeleeReach(Position, eye, StrikeReach);

    /// <summary>Seconds it may still stay out under the sun before the day takes it (a mummy that rose from the sand by day,
    /// <see cref="KeepOutFor"/>); 0 for every other, which the day takes at once. Authoritative state, saved with the
    /// mob; a client never needs it (it mirrors the sinking bit).</summary>
    public float DayLeave => _dayLeave;

    /// <summary>Gives it <paramref name="seconds"/> of leave to stay out by day (a fresh day riser, or one restored from a
    /// save).</summary>
    public void KeepOutFor(float seconds) => _dayLeave = MathF.Max(0f, seconds);

    /// <summary>Spends <paramref name="deltaTime"/> of its leave.</summary>
    public void SpendLeave(float deltaTime) => _dayLeave = MathF.Max(0f, _dayLeave - deltaTime);

    /// <summary>Starts the slow sink back into the sand (a surface mummy caught by the day); a sinking mummy neither
    /// moves nor attacks.</summary>
    public void BeginSink()
    {
        if (IsSinking || IsDying) return;
        _sinkTime = 0f;
        Animation.CutAction();
    }

    /// <summary>The item field a server sends: its entrance while that clip plays, and the sinking bit.</summary>
    public ushort PackNet() =>
        (ushort)((IsEntering ? (byte)Entrance : (byte)0) | (IsSinking ? SinkingNetBit : 0));

    /// <summary>The entrance a packed item field names (<see cref="PackNet"/>).</summary>
    public static MummyEntrance EntranceOf(ushort packed) =>
        (MummyEntrance)Math.Min((byte)(packed & 0x7F), (byte)MummyEntrance.Rise);

    /// <summary>A client's mirror takes the sinking bit the server packed (<see cref="PackNet"/>).</summary>
    public void MirrorNet(ushort packed)
    {
        if ((packed & SinkingNetBit) != 0) BeginSink();
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        base.TickCooldowns(scaledDelta);
        _lungeCooldown = MathF.Max(0f, _lungeCooldown - scaledDelta);
    }

    /// <inheritdoc />
    protected override void React(IMobTarget? target, float dist, float deltaTime)
    {
        base.React(target, dist, deltaTime);
        if (IsSinking) _sinkTime += deltaTime;
        // The leap of the lunge: off the ground toward the target
        if (!Animation.ConsumeEvent(LeapEvent) || target == null) return;
        var to = new Vector3(target.Eye.X - Position.X, 0f, target.Eye.Z - Position.Z);
        if (to.LengthSquared() < 1e-4f) return;
        var dir = Vector3.Normalize(to);
        SetVelocity(dir * PyramidMobConfig.MummyLungeSpeed + new Vector3(0f, PyramidMobConfig.MummyLungeLift, 0f));
    }

    /// <inheritdoc />
    public override void AnimateMirror(float deltaTime)
    {
        base.AnimateMirror(deltaTime);
        if (IsSinking) _sinkTime += deltaTime;
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (IsSinking) return Vector3.Zero;
        if (!InMeleeReach(Position, target.Eye) && _lungeCooldown <= 0f
            && dist >= PyramidMobConfig.MummyLungeMinBlocks && dist <= PyramidMobConfig.MummyLungeMaxBlocks
            && SeesTarget(EyePoint, target, chunks))
        {
            StartAttack(LungeVariant);
            _lungeCooldown = PyramidMobConfig.MummyLungeCooldownSeconds;
            return Vector3.Zero;
        }
        return base.Decide(dist, toward, chunks, target);
    }

    /// <inheritdoc />
    protected override Matrix4x4 ShapeEffect(Vector3 feet)
    {
        // The death clip plays whole; a sinking body goes down into the sand and stays down while it fades
        var shape = IsDying ? Matrix4x4.Identity : base.ShapeEffect(feet);
        if (!IsSinking) return shape;
        var sunk = MathUtils.EaseInCubic(MathUtils.Clamp01(_sinkTime / PyramidMobConfig.SinkSeconds));
        return shape * Matrix4x4.CreateTranslation(0f, -sunk * PyramidMobConfig.SinkDepthBlocks, 0f);
    }

    /// <summary>Throws, naming the model file, unless the model is a humanoid rig with idle, walk, a melee clip carrying
    /// the impact event, a lunge carrying the leap and impact events, and the spawn and rise clips.</summary>
    public static void ValidateContent(EntityType type)
    {
        ValidateRig(type, "Mummy");
        var lunge = EntityContract.RequireClip(type, "Mummy", LungeClip);
        EntityContract.RequireEvent(type, "Mummy", lunge, LeapEvent);
        EntityContract.RequireEvent(type, "Mummy", lunge, ImpactEvent);
        EntityContract.RequireClip(type, "Mummy", RiseClip);
        EntityContract.RequireClip(type, "Mummy", SpawnClip);
    }
}
