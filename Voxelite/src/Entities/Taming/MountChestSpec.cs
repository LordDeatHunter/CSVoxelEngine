using System;
using System.Numerics;
using VoxelEngine.Interaction;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// The pair of chests a kind of mount can carry (the entity file's <c>mount.chests</c>): one chest block puts both on.
/// GL-free.
/// </summary>
/// <param name="Item">The chest block they are made from, given back when they come off.</param>
/// <param name="Slots">How many slots the two hold between them.</param>
/// <param name="At">The middle of the one on its right side in the unanimated model, in blocks from its feet, the model's
/// front toward -Z; the other hangs mirrored on its left.</param>
/// <param name="Half">Half the size of each.</param>
public sealed record MountChestSpec(ushort Item, int Slots, Vector3 At, Vector3 Half)
{
    /// <summary>
    /// Whether a look from <paramref name="eye"/> along the unit <paramref name="direction"/> rests on one of the chests of a
    /// mount standing at <paramref name="feet"/> and facing <paramref name="facing"/>, within <paramref name="reach"/>. Only
    /// the chest on the looker's side counts, since the body hides the other.
    /// </summary>
    public bool AimedAt(Vector3 feet, float facing, Vector3 eye, Vector3 direction, float reach)
    {
        // The look in the mount's own space, where the chests are straight boxes
        var turn = Matrix4x4.CreateRotationY(-facing);
        var from = Vector3.Transform(eye - feet, turn);
        var along = Vector3.TransformNormal(direction, turn);
        var center = At with { X = from.X < 0f ? -At.X : At.X };
        return BlockRaycaster.RayIntersectsBox(from, along, center - Half, center + Half, reach, out _, out _);
    }
}
