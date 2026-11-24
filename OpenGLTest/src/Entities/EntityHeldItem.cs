using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Entities;

/// <summary>
/// An item every spawn of a kind carries in one hand (the entity file's <c>held</c> or <c>offhand</c>: a skeleton
/// warrior's dagger, a goblin chieftain's shield), drawn from its own sprite at that hand by the entity, shadow and
/// dev-studio passes.
/// </summary>
/// <param name="ItemId">The pure item drawn.</param>
/// <param name="Part">The rig group whose hand holds it.</param>
/// <param name="Transform">Its transform in the hand anchor's space (the file's <c>display</c>).</param>
public sealed record EntityHeldItem(ushort ItemId, string Part, Matrix4x4 Transform)
{
    /// <summary>
    /// The world matrix of the item's sprite: <see cref="Transform"/> under the hand anchor of <see cref="Part"/>, posed
    /// by <paramref name="animator"/>, so the item swings with that limb. The caller multiplies its body effect on, like
    /// the parts.
    /// </summary>
    public Matrix4x4 Matrix(EntityAnimator animator, PlayerRig rig, Vector3 feet, float facingYaw) =>
        Transform * animator.HandAnchor(Part, rig, feet, facingYaw);
}
