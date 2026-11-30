using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The critters that carry a shell and withdraw into it, four species of one habit: the <b>snail</b> of the damp
/// ground, the <b>crystal snail</b> of the crystal caves (its shell a glowing shard), the <b>hermit crab</b> of the
/// beaches and the <b>skull crab</b> of hell's ashlands, which wears a skull. One strolls about until somebody a hit
/// could hurt comes within <see cref="WildlifeConfig.ShellWithdrawRangeBlocks"/>; then it stops and holds its
/// <see cref="HideClip"/> pose, and comes out again <see cref="WildlifeConfig.ShellHideSeconds"/> after the last
/// moment anybody was that near. Still a critter of one hit point (<see cref="Critter"/>): the shell saves it from
/// nothing. Whether it is withdrawn rides its <see cref="Posture"/>, so a client's mirror hides with it.
/// Main thread only.
/// </summary>
public sealed class ShellCritter(EntityType type, Vector3 position, WildlifeKind kind, bool spawnIn = true)
    : Critter(type, position, WalkSpeedOf(kind), spawnIn)
{
    /// <summary>The entity file names (<c>assets/data/entities/&lt;name&gt;.json</c>).</summary>
    public const string SnailName = "snail";

    /// <inheritdoc cref="SnailName" />
    public const string CrystalSnailName = "crystal_snail";

    /// <inheritdoc cref="SnailName" />
    public const string HermitCrabName = "hermit_crab";

    /// <inheritdoc cref="SnailName" />
    public const string SkullCrabName = "skull_crab";

    /// <summary>The looping pose it holds withdrawn into its shell.</summary>
    public const string HideClip = "hide";

    private const byte WithdrawnBit = 1;

    private float _hideSeconds;
    private bool _withdrawn;

    /// <summary>Whether <paramref name="kind"/> is one of the two snails (the slow ones) rather than a crab.</summary>
    public static bool IsSnail(WildlifeKind kind) => kind is WildlifeKind.Snail or WildlifeKind.CrystalSnail;

    /// <summary>The drawn body height of <paramref name="kind"/>.</summary>
    public static float HeightOf(WildlifeKind kind) =>
        IsSnail(kind) ? WildlifeConfig.SnailHeight : WildlifeConfig.HermitCrabHeight;

    /// <summary>Half the drawn body's horizontal edge for <paramref name="kind"/>.</summary>
    public static float HalfExtentOf(WildlifeKind kind) =>
        IsSnail(kind) ? WildlifeConfig.SnailHalfExtent : WildlifeConfig.HermitCrabHalfExtent;

    private static float WalkSpeedOf(WildlifeKind kind) =>
        IsSnail(kind) ? WildlifeConfig.SnailWalkSpeed : WildlifeConfig.HermitCrabWalkSpeed;

    /// <inheritdoc />
    public override WildlifeKind Kind => kind;

    /// <summary>Whether it is hidden in its shell right now.</summary>
    public bool IsWithdrawn => _withdrawn;

    /// <inheritdoc />
    protected override float DrawnHeight => HeightOf(kind);

    /// <inheritdoc />
    protected override float DrawnHalfWidth => HalfExtentOf(kind);

    /// <inheritdoc />
    protected override float WalkSpeed => WalkSpeedOf(kind);

    // Nothing in a shell jumps: it only climbs the single steps the walk takes by itself
    /// <inheritdoc />
    protected override float JumpSpeed => WildlifeConfig.BeetleJumpSpeed;

    /// <inheritdoc />
    protected override bool FacesTarget => false;

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) =>
        NearestThreatSquared(targets)
        <= WildlifeConfig.ShellWithdrawRangeBlocks * WildlifeConfig.ShellWithdrawRangeBlocks;

    /// <inheritdoc />
    public override bool Ignores(IMobTarget target) => target.IsImmune;

    /// <inheritdoc />
    public override byte Posture => _withdrawn ? WithdrawnBit : (byte)0;

    /// <inheritdoc />
    public override void MirrorPosture(byte posture) => SetWithdrawn((posture & WithdrawnBit) != 0);

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and its idle, walk and
    /// hide clips.</summary>
    public static void ValidateContent(EntityType type)
    {
        ValidateWalker(type, "ShellCritter");
        EntityContract.RequireClip(type, "ShellCritter", HideClip);
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        if (_hideSeconds <= 0f) return;
        _hideSeconds -= scaledDelta;
        if (_hideSeconds <= 0f) SetWithdrawn(false);
    }

    // Somebody is near: into the shell, and the wait to come out starts over
    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        _hideSeconds = WildlifeConfig.ShellHideSeconds;
        SetWithdrawn(true);
        return Vector3.Zero;
    }

    // Withdrawn it stays where it is, whatever it would have strolled to
    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks) =>
        base.Locomote(_withdrawn ? Vector3.Zero : move, target, _withdrawn ? null : wander, deltaTime, chunks);

    private void SetWithdrawn(bool withdrawn)
    {
        if (withdrawn == _withdrawn) return;
        _withdrawn = withdrawn;
        Animation.SetGait(withdrawn ? HideClip : EntityAnimator.IdleClip,
            withdrawn ? HideClip : EntityAnimator.WalkClip, WalkSpeed);
    }
}
