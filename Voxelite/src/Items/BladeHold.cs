using System;
using System.Numerics;

namespace VoxelEngine.Items;

/// <summary>
/// How a blade sits in the fist (an item's <c>blade</c>): <see cref="Grip"/>, the middle of its handle in the sprite's
/// local unit square (the space <c>Primitives.CreateExtrudedSprite</c> builds, image top at +Y), which the held pose
/// turns the sprite about and puts where the item's <c>display.translation</c> says; <see cref="Edge"/>, which side of
/// the blade is sharp, looking from the grip toward the tip in the image (+1 the right side, -1 the left, 0 both); and
/// <see cref="Flipped"/>, the blade turned half round about its own length in the hand, so the side that faced back
/// faces forward. A blade sprite is drawn on its diagonal, tip at the top right, so its length is the sprite's (1, 1)
/// direction and its right side the (1, -1) one.
/// </summary>
public sealed record BladeHold(Vector2 Grip, int Edge, bool Flipped)
{
    /// <summary>The blade's length in sprite space, grip toward tip.</summary>
    public static readonly Vector3 Length = Vector3.Normalize(new Vector3(1f, 1f, 0f));

    /// <summary>The blade's right side in sprite space, across its length in the sprite's plane.</summary>
    public static readonly Vector3 RightSide = Vector3.Normalize(new Vector3(1f, -1f, 0f));

    /// <summary>The sharp side as the blade is held (+1 the sprite's right side faces where its right side would
    /// unturned, -1 the left does, 0 both edges sharp): <see cref="Edge"/>, swapped by a <see cref="Flipped"/> hold.</summary>
    public int HeldEdge => Flipped ? -Edge : Edge;

    /// <summary>
    /// The sprite-space part of the held blade's matrix, drawn before its display transform: the sprite moved so the
    /// grip is at the origin (so every display rotation and every swing turns it about the grip, never off the fist),
    /// then turned about its own length by the hold's half turn (<see cref="Flipped"/>) plus
    /// <paramref name="twistRadians"/> (a swing's wrist turn, <c>HeldItemPose.EdgeTwist</c>).
    /// </summary>
    public Matrix4x4 SpriteSpace(float twistRadians = 0f)
    {
        var turn = (Flipped ? MathF.PI : 0f) + twistRadians;
        var origin = Matrix4x4.CreateTranslation(-Grip.X, -Grip.Y, 0f);
        return turn == 0f ? origin : origin * Matrix4x4.CreateFromAxisAngle(Length, turn);
    }
}
