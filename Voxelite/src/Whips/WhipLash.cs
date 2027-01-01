using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Whips;

/// <summary>One player's whip as it is seen: the item, its lash and where the lash last let go ends.</summary>
internal sealed class WhipLash
{
    private WhipPhase _phase;

    /// <summary>The whip in hand.</summary>
    public required WhipProfile Whip { get; init; }

    /// <summary>The lash as it hangs, swings or flies.</summary>
    public WhipChain Chain { get; } = new();

    /// <summary>Where the lash in flight, or the last one, ends.</summary>
    public WhipEnd End { get; set; }

    /// <summary>The eye of the player holding it, whose light it is drawn in.</summary>
    public Vector3 Eye { get; private set; }

    /// <summary>Whether <see cref="End"/> has to be found this update: a lash is on its way out, or just got there.</summary>
    public bool Seeks(WhipPose pose) =>
        pose.Phase == WhipPhase.Lashing || (pose.Phase == WhipPhase.Returning && _phase != WhipPhase.Returning);

    /// <summary>Moves the lash on by <paramref name="deltaTime"/> seconds in the hand of the body <paramref name="model"/>
    /// stands with its eye at <paramref name="eye"/>, and returns what is heard of it.</summary>
    public WhipCue Update(float deltaTime, PlayerModel model, Item held, Vector3 eye, float yawDeg, float pitchDeg,
        float backOffset, ChunkManager? chunks)
    {
        Eye = eye;
        _phase = model.Whip.Phase;
        var sprite = HeldItemPose.SpriteMatrix(model, held, eye, yawDeg, pitchDeg, backOffset);
        var fist = model.GetHandAnchorMatrix(eye, yawDeg, backOffset, pitchDeg).Translation;
        return Chain.Update(deltaTime, model.Whip, Whip, HoldOf(held, sprite, fist, eye, model.DrawnBodyYaw(yawDeg),
            backOffset / PlayerModel.FirstPersonBodyBack), End.Tip, chunks);
    }

    /// <summary>How the whip <paramref name="held"/>, drawn with <paramref name="sprite"/>, is held by a fist at
    /// <paramref name="fist"/> of a body facing <paramref name="bodyYawDeg"/>, seen through its own eyes by the share
    /// <paramref name="firstPerson"/>.</summary>
    public static WhipHold HoldOf(Item held, in Matrix4x4 sprite, Vector3 fist, Vector3 eye, float bodyYawDeg,
        float firstPerson)
    {
        var facing = Vector3Utils.FromYawPitch(bodyYawDeg, 0f);
        var root = held.HeldModel is { } handle ? Vector3.Transform(handle.TipInSpriteSpace, sprite) : fist;
        var way = Vector3.TransformNormal(new Vector3(1f, 1f, 0f), sprite);
        return new WhipHold(fist, root, way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : facing, facing, eye,
            MathUtils.Clamp01(firstPerson));
    }
}
