using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The squirrel of the forest and the taiga days: it forages about the ground, and whoever a hit could hurt coming
/// within <see cref="WildlifeConfig.SquirrelSpookRangeBlocks"/> spooks it. Spooked it runs for the nearest trunk
/// (<see cref="TrunkClimb.FindTrunk"/>; with no tree about it just bolts), goes up it out of reach, clings there
/// until things have been quiet a while, and comes back down. A fright now and then shakes an acorn out of it
/// (<see cref="TakeAcorn"/>, the manager drops the item; at most one per
/// <see cref="WildlifeConfig.SquirrelAcornCooldownSeconds"/>). On the trunk it is off the physics: it is moved
/// along the bark, in its <see cref="ClimbClip"/>, and falls only if the trunk goes. On the trunk is bit 0 of its
/// <see cref="Posture"/>, so a client's mirror climbs with it. A critter of one hit point (<see cref="Critter"/>).
/// Main thread only.
/// </summary>
public sealed class Squirrel(EntityType type, Vector3 position, bool spawnIn = true)
    : Critter(type, position, WildlifeConfig.SquirrelWalkSpeed, spawnIn)
{
    /// <summary>The entity file name (<c>assets/data/entities/squirrel.json</c>).</summary>
    public const string EntityName = "squirrel";

    /// <summary>The looping clip it holds and moves in on a trunk, nose up.</summary>
    public const string ClimbClip = "climb";

    /// <summary>The item a fright shakes out of it.</summary>
    public const string AcornItem = "acorn";

    /// <summary>What <see cref="WildlifeConfig.SquirrelSuspiciousShare"/> of those acorns are instead: one that grows a
    /// forest ent.</summary>
    public const string SuspiciousAcornItem = "suspicious_acorn";

    private const byte OnTrunkBit = 1;

    private enum Stage : byte
    {
        Ground,
        Rising,
        Clinging,
        Descending,
    }

    private Stage _stage;
    private (int X, int Y, int Z)? _trunk;
    private Vector3 _side;
    private float _spookLeft;
    private float _clingLeft;
    private float _acornCooldown;
    private bool _acornPending;
    private bool _mirrorOnTrunk;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.Squirrel;

    /// <summary>Whether a fright still has it running or up a tree.</summary>
    public bool IsSpooked => _spookLeft > 0f;

    /// <summary>Whether it is on a trunk (going up, clinging or coming down) rather than on the ground.</summary>
    public bool IsOnTrunk => _stage != Stage.Ground || _mirrorOnTrunk;

    /// <inheritdoc />
    protected override float DrawnHeight => WildlifeConfig.SquirrelHeight;

    /// <inheritdoc />
    protected override float DrawnHalfWidth => WildlifeConfig.SquirrelHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => WildlifeConfig.SquirrelWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => MobConfig.StepJumpSpeed;

    /// <inheritdoc />
    protected override float GroundSpeedFactor => IsSpooked ? WildlifeConfig.SquirrelDartFactor : 1f;

    /// <inheritdoc />
    protected override bool FacesTarget => false;

    /// <inheritdoc />
    public override byte Posture => _stage != Stage.Ground ? OnTrunkBit : (byte)0;

    /// <inheritdoc />
    public override void MirrorPosture(byte posture)
    {
        var onTrunk = (posture & OnTrunkBit) != 0;
        if (onTrunk == _mirrorOnTrunk) return;
        _mirrorOnTrunk = onTrunk;
        ApplyGait(onTrunk);
    }

    /// <summary>Throws, naming the model file, unless the model has the humanoid groups and idle, walk and climb
    /// clips.</summary>
    public static void ValidateContent(EntityType type)
    {
        ValidateWalker(type, "Squirrel");
        EntityContract.RequireClip(type, "Squirrel", ClimbClip);
    }

    /// <summary>Whether a fright shook an acorn out of it since the manager last asked. Reading it clears it.</summary>
    public bool TakeAcorn()
    {
        var pending = _acornPending;
        _acornPending = false;
        return pending;
    }

    /// <summary>Whether a fright shakes an acorn loose for <paramref name="roll"/> (uniform in [0, 1)):
    /// <see cref="WildlifeConfig.SquirrelAcornChance"/> of them do.</summary>
    public static bool ShakesAcorn(float roll) => roll < WildlifeConfig.SquirrelAcornChance;

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) =>
        NearestThreatSquared(targets)
        <= WildlifeConfig.SquirrelSpookRangeBlocks * WildlifeConfig.SquirrelSpookRangeBlocks;

    /// <inheritdoc />
    public override bool Ignores(IMobTarget target) => target.IsImmune;

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _spookLeft = MathF.Max(0f, _spookLeft - scaledDelta);
        _acornCooldown = MathF.Max(0f, _acornCooldown - scaledDelta);
    }

    // A fresh fright rolls for the acorn and picks the tree; frightened on the ground it runs for the trunk, or
    // with none about straight away from them
    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (dist > WildlifeConfig.SquirrelSpookRangeBlocks) return Vector3.Zero;
        if (!IsSpooked)
        {
            if (_acornCooldown <= 0f)
            {
                _acornCooldown = WildlifeConfig.SquirrelAcornCooldownSeconds;
                _acornPending = ShakesAcorn(Random.Shared.NextSingle());
            }
            if (_stage == Stage.Ground) _trunk = TrunkClimb.FindTrunk(chunks, Position);
        }
        _spookLeft = WildlifeConfig.SquirrelSpookSeconds;

        if (_stage != Stage.Ground) return Vector3.Zero;
        if (_trunk is not { } trunk) return -toward;
        var to = new Vector3(trunk.X + 0.5f - Position.X, 0f, trunk.Z + 0.5f - Position.Z);
        return to.LengthSquared() > 1e-6f ? Vector3.Normalize(to) : Vector3.Zero;
    }

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (_stage == Stage.Ground)
        {
            if (!IsDying && IsSpooked && _trunk is { } foot && ReachesTrunk(chunks, foot))
            {
                _side = TrunkClimb.SideOf(foot.X, foot.Z, Position);
                SetStage(Stage.Rising);
            }
            else
            {
                base.Locomote(move, target, wander, deltaTime, chunks);
                return;
            }
        }

        // The trunk gone from behind it (felled, mined), or dying, it drops
        var trunk = _trunk!.Value;
        if (IsDying || !TrunkClimb.Holds(chunks, trunk.X, trunk.Z, Position))
        {
            SetStage(Stage.Ground);
            base.Locomote(Vector3.Zero, target, wander, deltaTime, chunks);
            return;
        }

        var step = WildlifeConfig.SquirrelClimbSpeed * MoveFactor * deltaTime;
        var y = Position.Y;
        switch (_stage)
        {
            case Stage.Rising:
                if (y - (trunk.Y + BodyHalfHeight) < WildlifeConfig.SquirrelClimbBlocks
                    && TrunkClimb.CanRise(chunks, trunk.X, trunk.Z, Position, BodyHalfHeight, step))
                    y += step;
                else
                {
                    _clingLeft = Roll(WildlifeConfig.SquirrelClingMinSeconds, WildlifeConfig.SquirrelClingMaxSeconds);
                    SetStage(Stage.Clinging);
                }
                break;
            case Stage.Clinging:
                if (!IsSpooked) _clingLeft -= deltaTime;
                if (_clingLeft <= 0f) SetStage(Stage.Descending);
                break;
            case Stage.Descending:
                if (IsSpooked) SetStage(Stage.Rising);
                else if (TrunkClimb.AtFoot(chunks, Position, BodyHalfHeight)) SetStage(Stage.Ground);
                else y -= step;
                break;
        }

        if (_stage == Stage.Ground)
        {
            base.Locomote(Vector3.Zero, target, wander, deltaTime, chunks);
            return;
        }

        var moved = y != Position.Y;
        var bark = TrunkClimb.BarkHalfWidth(chunks, trunk.X, MathUtils.FloorToInt(y), trunk.Z);
        Position = TrunkClimb.ClingPoint(trunk.X, trunk.Z, _side, bark, BodyHalfWidth, y);
        SetVelocity(Vector3.Zero);
        FaceYaw(YawOf(-_side), deltaTime);
        Animation.Update(deltaTime, moved ? WalkSpeed : 0f);
    }

    // Close enough to the foot of the trunk, and on the ground, to start up it
    private bool ReachesTrunk(ChunkManager chunks, (int X, int Y, int Z) foot)
    {
        if (!IsGrounded) return false;
        var reach = TrunkClimb.BarkHalfWidth(chunks, foot.X, foot.Y, foot.Z) + BodyHalfWidth
                    + WildlifeConfig.SquirrelTrunkReachBlocks;
        return MathF.Abs(Position.X - (foot.X + 0.5f)) <= reach && MathF.Abs(Position.Z - (foot.Z + 0.5f)) <= reach;
    }

    private void SetStage(Stage stage)
    {
        var wasOnTrunk = _stage != Stage.Ground;
        _stage = stage;
        var onTrunk = stage != Stage.Ground;
        if (onTrunk != wasOnTrunk) ApplyGait(onTrunk);
    }

    private void ApplyGait(bool onTrunk)
    {
        if (onTrunk) Animation.SetGait(ClimbClip, ClimbClip, WalkSpeed);
        else Animation.SetGait(EntityAnimator.IdleClip, EntityAnimator.WalkClip, WalkSpeed);
    }
}
