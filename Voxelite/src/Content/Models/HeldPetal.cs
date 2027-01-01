using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Content.Models;

/// <summary>
/// One petal of a held model's blossom (<see cref="HeldModel.Petals"/>): its elements, closed as authored, and the hinge
/// it opens about, which is its group's origin. It turns outward, away from the model's upright axis. GL-free.
/// </summary>
/// <param name="Part">Its elements in model space (blocks).</param>
/// <param name="Hinge">The point it opens about, in model space.</param>
public sealed record HeldPetal(PlayerRig.RigPart Part, Vector3 Hinge)
{
    /// <summary>How far a fully open petal turns out.</summary>
    public const float OpenDegrees = 24f;

    /// <summary>The matrix, in the sprite's space its mesh is baked into (<see cref="HeldModel.ToSpriteSpace"/>), of the
    /// petal opened by <paramref name="share"/> (0..1, <see cref="PlayerModel.BlossomOpen"/>).</summary>
    public Matrix4x4 Opened(float share)
    {
        var outward = Hinge with { Y = 0f };
        if (outward.LengthSquared() < 1e-8f) return Matrix4x4.Identity;
        // Turning about this axis carries the upright petal's tip away from the model's own axis
        var axis = Vector3.TransformNormal(Vector3.Normalize(Vector3.Cross(Vector3.UnitY, outward)), HeldModel.ToSpriteSpace);
        var hinge = Vector3.Transform(Hinge, HeldModel.ToSpriteSpace);
        return Matrix4x4.CreateTranslation(-hinge)
               * Matrix4x4.CreateFromAxisAngle(axis, share * MathUtils.ToRadians(OpenDegrees))
               * Matrix4x4.CreateTranslation(hinge);
    }
}
