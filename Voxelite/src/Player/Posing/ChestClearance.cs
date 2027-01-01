using System;
using System.Numerics;
using VoxelEngine.Player.Look;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// Keeps a forearm held across the body before the chest it crosses. The arms are posed for the torso that was modeled; where
/// another figure's chest (<see cref="TorsoShape"/>) stands out into the forearm, the arm turns forward about its shoulder until
/// it is no deeper in it than it was in the flat one. GL-free.
/// </summary>
internal static class ChestClearance
{
    private const float ChestZ = PlayerRig.TorsoDepth / 2f;
    // A point this far before the body's middle (blocks) is before the body; nearer it counts less, and behind it not at all
    private const float InFront = 0.5f / 16f;
    // Places looked at along each of the forearm's long edges, from the elbow to the fingertips
    private const int Samples = 5;
    // Turning moves the arm along the chest too, to where that may stand out more: so it is measured again from there
    private const int Turns = 6;
    private const float MaxTurn = 0.6f;
    // A point that comes forward less than this for a turn (blocks per radian: it is near the shoulder, or straight before it) counts
    // less and less, for turning the arm does not help it
    private const float Reach = 1.5f / 16f;

    /// <summary>Turns the upper arm's frame <paramref name="upper"/> of an arm from <paramref name="shoulder"/>, in the space of
    /// the torso, whose hips are <see cref="PlayerRig.HipY"/> up. <paramref name="elbow"/> is where the forearm hangs in the upper
    /// arm's frame, <paramref name="fore"/> how it is bent there, <paramref name="handDepth"/> how low it reaches and
    /// <paramref name="halfWidth"/> how far its faces are from its bone. It turns by <paramref name="share"/> of what it takes (0..1).</summary>
    internal static void Apply(in TorsoShape shape, Vector3 shoulder, Vector3 elbow, Quaternion fore, float handDepth, float halfWidth,
        float share, ref Quaternion upper)
    {
        if (shape.ChestDepth == 0f || share <= 0f) return;
        // The way forward, square to the arm; one held straight out has none, nor a need for it
        var hand = Vector3.Transform(elbow + Vector3.Transform(new Vector3(0f, handDepth, 0f), fore), upper);
        var axis = Vector3.Cross(hand, -Vector3.UnitZ);
        if (axis.LengthSquared() < 1e-6f) return;
        axis = Vector3.Normalize(axis);

        Span<Vector3> arm = stackalloc Vector3[4 * Samples];
        for (var i = 0; i < arm.Length; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? -halfWidth : halfWidth,
                MathUtils.Lerp(halfWidth, handDepth, i / 4 / (Samples - 1f)), (i & 2) == 0 ? -halfWidth : halfWidth);
            arm[i] = Vector3.Transform(elbow + Vector3.Transform(corner, fore), upper);
        }

        var angle = 0f;
        for (var i = 0; i < Turns; i++) angle = MathF.Min(MaxTurn, angle + Missing(shape, shoulder, arm, axis, angle));
        upper = Quaternion.Concatenate(upper, Quaternion.CreateFromAxisAngle(axis, angle * share));
    }

    // How much farther an arm that is already turned by an angle has to turn, going by where its points are now
    private static float Missing(in TorsoShape shape, Vector3 shoulder, ReadOnlySpan<Vector3> arm, Vector3 axis, float angle)
    {
        var turn = Quaternion.CreateFromAxisAngle(axis, angle);
        var missing = 0f;
        foreach (var point in arm)
        {
            var posed = shoulder.Z + point.Z;
            var turned = Vector3.Transform(point, turn);
            var at = shoulder + turned;
            var chest = ChestZ + shape.SwellAt(at.X, at.Y + PlayerRig.HipY) * MathUtils.Clamp01(-posed / InFront);
            // What only grazes the torso's side is no deeper in it than that
            var tooDeep = MathF.Min(at.Z + chest - MathF.Max(0f, posed + ChestZ), PlayerRig.TorsoWidth / 2f - MathF.Abs(at.X));
            var reach = MathF.Max(0f, -Vector3.Cross(axis, turned).Z);
            missing = MathF.Max(missing, tooDeep * reach / (reach * reach + Reach * Reach));
        }
        return missing;
    }
}
