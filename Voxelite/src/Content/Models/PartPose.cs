using System;
using System.Numerics;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Content.Models;

/// <summary>
/// Where a model's moving parts (<see cref="ModelPart"/>) stand: the matrix that moves a part from its authored pose
/// to its pose at a turn of the power network and a point of the machine's work cycle, and the matrix that sets the
/// authored model into a cell by its state byte, exactly as the chunk mesher's pre-turned models stand
/// (<see cref="HorizontalFacing"/>). GL-free and pure: the part pass, DevStudio and the tests share it.
/// </summary>
public static class PartPose
{
    /// <summary>
    /// The height of <paramref name="curve"/> at <paramref name="cycle"/> (any number; only its fraction counts): 0 at
    /// rest and 1 at the top of the motion (<see cref="PartCurve.Sine"/> swings between -1 and 1). Every curve is
    /// continuous across the end of the cycle, so a part never jumps as its cycle starts over.
    /// </summary>
    public static float Curve(PartCurve curve, float cycle)
    {
        var c = cycle - MathF.Floor(cycle);
        return curve switch
        {
            PartCurve.Sine => MathF.Sin(c * MathF.Tau),
            PartCurve.Hammer => Hammer(c),
            PartCurve.Stamp => Stamp(c),
            PartCurve.Puff => Stroke(c, MachineMotionConfig.PuffSqueezeEnd, MachineMotionConfig.PuffHoldEnd,
                MachineMotionConfig.PuffFillEnd, MathUtils.EaseOutCubic(c / MachineMotionConfig.PuffSqueezeEnd)),
            PartCurve.Press => Stroke(c, MachineMotionConfig.PressDownEnd, MachineMotionConfig.PressDwellEnd,
                MachineMotionConfig.PressUpEnd, MathUtils.EaseInQuad(c / MachineMotionConfig.PressDownEnd)),
            _ => (1f - MathF.Cos(c * MathF.Tau)) * 0.5f,
        };
    }

    // The head bounces a little off the work, settles, is lifted slowly, hangs and falls faster and faster onto the
    // work, which it reaches as the cycle ends
    private static float Hammer(float c)
    {
        if (c < MachineMotionConfig.HammerReboundShare)
            return MachineMotionConfig.HammerReboundHeight * MathF.Sin(MathF.PI * c / MachineMotionConfig.HammerReboundShare);
        if (c < MachineMotionConfig.HammerLiftStart) return 0f;
        if (c < MachineMotionConfig.HammerLiftEnd)
            return MathUtils.EaseInOutCubic(MathUtils.InverseLerp(MachineMotionConfig.HammerLiftStart,
                MachineMotionConfig.HammerLiftEnd, c));
        if (c < MachineMotionConfig.HammerFallStart) return 1f;
        return 1f - MathUtils.EaseInCubic(MathUtils.InverseLerp(MachineMotionConfig.HammerFallStart, 1f, c));
    }

    // The cam lifts the stamp evenly, lets go, and the stamp falls onto the bed and rests there
    private static float Stamp(float c)
    {
        if (c < MachineMotionConfig.StampLiftEnd) return c / MachineMotionConfig.StampLiftEnd;
        if (c >= MachineMotionConfig.StampFallEnd) return 0f;
        return 1f - MathUtils.EaseInQuad(MathUtils.InverseLerp(MachineMotionConfig.StampLiftEnd,
            MachineMotionConfig.StampFallEnd, c));
    }

    // Out by outEnd along the eased share out01, held until holdEnd, back by backEnd, then at rest
    private static float Stroke(float c, float outEnd, float holdEnd, float backEnd, float out01)
    {
        if (c < outEnd) return out01;
        if (c < holdEnd) return 1f;
        return c < backEnd ? 1f - MathUtils.SmoothStep(holdEnd, backEnd, c) : 0f;
    }

    /// <summary>
    /// How far <paramref name="part"/> stands from its authored pose after <paramref name="cycles"/> of its drive, in
    /// its own unit (<see cref="ModelPart.Travel"/>): its curve measured from where the authored pose stands on it
    /// (<see cref="ModelPart.Rest"/>), so it is 0 whenever the drive's cycle comes round to that point.
    /// </summary>
    public static float Displacement(ModelPart part, float cycles) =>
        part.Travel * (Curve(part.Curve, cycles * part.Ratio + part.Offset)
                       - Curve(part.Curve, part.Rest * part.Ratio + part.Offset));

    /// <summary>
    /// The matrix that moves <paramref name="part"/> from its authored pose, in the model's own space.
    /// <paramref name="turn"/> is how far the block's cell has turned, in radians, and <paramref name="work"/> how far
    /// the machine is through its work cycle, 0..1 (for a part that grows, its share: <see cref="ModelPart.DriveAt"/>). <paramref name="senses"/> is <see cref="Senses"/> of the block's
    /// placement: a part the network turns goes round the same way in the world whichever way its block faces, so two
    /// blocks end to end never turn against each other, and a part that swings with the network follows the block's
    /// own shaft (its z axis).
    /// </summary>
    public static Matrix4x4 Local(ModelPart part, float turn, float work, Vector3 senses)
    {
        var networked = part.Drive == PartDrive.Network;
        if (part.Motion == PartMotion.Turn)
        {
            var angle = networked ? turn * SenseOf(senses, part.Axis) * part.Ratio : (work - part.Rest) * MathF.Tau * part.Ratio;
            return About(part.Origin, Rotation(part.Axis, angle));
        }

        if (part.Motion == PartMotion.Grow)
            return About(part.Origin, Matrix4x4.CreateScale(Vector3.One + AxisVector(part.Axis) * (work - 1f)));

        var moved = Displacement(part, networked ? turn * senses.Z / MathF.Tau : work);
        return part.Motion switch
        {
            PartMotion.Slide => Matrix4x4.CreateTranslation(AxisVector(part.Axis) * (moved / 16f)),
            PartMotion.Rock => About(part.Origin, Rotation(part.Axis, MathUtils.ToRadians(moved))),
            _ => About(part.Origin, Matrix4x4.CreateScale(Vector3.One - AxisVector(part.Axis) * moved)),
        };
    }

    /// <summary>The placement of <paramref name="type"/>'s model in the cell that draws it: a structure's anchor may stand
    /// away from the low corner of its volume.</summary>
    public static Matrix4x4 Placement(BlockType type, int shape)
    {
        if (type.Multiblock is not { } pattern) return Placement(shape, VolumeSize.Cube(1));
        return Placement(shape, pattern.Size) * Matrix4x4.CreateTranslation(pattern.OriginOf(Vector3.Zero, shape & 3));
    }

    /// <summary>
    /// The matrix that sets a model authored facing north into its cell (or, for a structure, its volume of
    /// <paramref name="size"/>) as shape <paramref name="shape"/> of its block: 0..3 the four facings
    /// (<see cref="HorizontalFacing.RotatePoint"/>), 4..7 stood upright (<see cref="HorizontalFacing.UprightPoint"/>).
    /// The chunk mesher's pre-turned models are these same maps, so a part set by it meets the standing part of its
    /// block exactly.
    /// </summary>
    public static Matrix4x4 Placement(int shape, VolumeSize size)
    {
        var origin = Place(Vector3.Zero, shape, size);
        var x = Place(Vector3.UnitX, shape, size) - origin;
        var y = Place(Vector3.UnitY, shape, size) - origin;
        var z = Place(Vector3.UnitZ, shape, size) - origin;
        return new Matrix4x4(
            x.X, x.Y, x.Z, 0f,
            y.X, y.Y, y.Z, 0f,
            z.X, z.Y, z.Z, 0f,
            origin.X, origin.Y, origin.Z, 1f);
    }

    /// <summary>For each model axis, +1 when <paramref name="placement"/> lays it along a world axis and -1 when
    /// against one: what <see cref="Local"/> turns a networked part by.</summary>
    public static Vector3 Senses(in Matrix4x4 placement) => new(
        placement.M11 + placement.M12 + placement.M13,
        placement.M21 + placement.M22 + placement.M23,
        placement.M31 + placement.M32 + placement.M33);

    private static Vector3 Place(Vector3 point, int shape, VolumeSize size) =>
        shape >= 4 ? HorizontalFacing.UprightPoint(point) : MultiblockShape.RotatePoint(point, shape, size);

    private static float SenseOf(Vector3 senses, int axis) => axis switch
    {
        0 => senses.X,
        1 => senses.Y,
        _ => senses.Z,
    };

    private static Vector3 AxisVector(int axis) => axis switch
    {
        0 => Vector3.UnitX,
        1 => Vector3.UnitY,
        _ => Vector3.UnitZ,
    };

    private static Matrix4x4 Rotation(int axis, float angle) => axis switch
    {
        0 => Matrix4x4.CreateRotationX(angle),
        1 => Matrix4x4.CreateRotationY(angle),
        _ => Matrix4x4.CreateRotationZ(angle),
    };

    // The transform applied about a point instead of the origin
    private static Matrix4x4 About(Vector3 point, in Matrix4x4 transform) =>
        Matrix4x4.CreateTranslation(-point) * transform * Matrix4x4.CreateTranslation(point);
}
