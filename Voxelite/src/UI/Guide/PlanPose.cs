using System;
using System.Numerics;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.UI.Guide;

/// <summary>
/// How a structure's plan is turned toward the reader, and where its blocks lie then. The structure stands in its own
/// space, one unit a block, about its middle: x to the right of a builder in front of it, y up and z toward them, so
/// with no turn the front faces the reader. GL-free.
/// </summary>
/// <param name="Yaw">The turn about the upright axis, in radians; a positive one takes the front to the right.</param>
/// <param name="Pitch">How far it is seen from above, in radians.</param>
internal readonly record struct PlanPose(float Yaw, float Pitch)
{
    private const float MinPitch = 0.15f;
    private const float MaxPitch = 0.8f;
    private const float RadiansPerTexel = 0.03f;

    // The mark on the ground before the front: its gap to the blocks, its depth and its share of their width
    private const float MarkGap = 0.2f;
    private const float MarkDepth = 0.2f;
    private const float MarkWidth = 0.7f;

    /// <summary>What a page opens with: the front, one side and the top.</summary>
    public static readonly PlanPose Start = new(0.5f, 0.45f);

    /// <summary>Whether the front looks toward the reader.</summary>
    public bool ShowsFront => MathF.Cos(Yaw) > 0f;

    /// <summary>The pose after a drag of <paramref name="texels"/> of the book: sideways turns it, down shows more of its
    /// top, never past a view from the ground or from right above.</summary>
    public PlanPose Dragged(Vector2 texels) => new(MathF.IEEERemainder(Yaw + texels.X * RadiansPerTexel, MathF.Tau),
        Math.Clamp(Pitch + texels.Y * RadiansPerTexel, MinPitch, MaxPitch));

    /// <summary>The structure's space to a plan of size <paramref name="room"/> about its middle, y still up. The scale is
    /// the same for every pose, and no pose takes a block out of the room.</summary>
    public Matrix4x4 Fit(Vector2 room, VolumeSize size) =>
        Matrix4x4.CreateScale(MathF.Min(room.X, room.Y) / size.Extent.Length())
        * Matrix4x4.CreateRotationY(Yaw) * Matrix4x4.CreateRotationX(Pitch);

    /// <summary>The middle of the cell that many steps right, up and back from the front bottom left corner.</summary>
    public static Vector3 CellCenter(int right, int up, int back, VolumeSize size)
    {
        var middle = (size.Extent - Vector3.One) * 0.5f;
        return new Vector3(right - middle.X, up - middle.Y, middle.Z - back);
    }

    /// <summary>A unit square laid on the ground along the front, as its mark.</summary>
    public static Matrix4x4 FrontMark(VolumeSize size) =>
        Matrix4x4.CreateScale(size.X * MarkWidth, MarkDepth, 1f) * Matrix4x4.CreateRotationX(-MathF.PI * 0.5f)
        * Matrix4x4.CreateTranslation(0f, -size.Y * 0.5f, size.Z * 0.5f + MarkGap + MarkDepth * 0.5f);

    /// <summary>The middle of the mark's outer edge, which its name is written under.</summary>
    public static Vector3 FrontFoot(VolumeSize size) => new(0f, -size.Y * 0.5f, size.Z * 0.5f + MarkGap + MarkDepth);
}
