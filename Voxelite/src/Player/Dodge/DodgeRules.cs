using System;
using System.Numerics;

namespace VoxelEngine.Player.Dodge;

/// <summary>
/// GL-free rules of the dodge: which held movement keys make a jump press a dodge, where it carries the body and how
/// fast, and how the view leans with it. <see cref="PlayerPhysics"/> moves the body by them and
/// <see cref="HeadMotion"/> the view.
/// </summary>
public static class DodgeRules
{
    /// <summary>
    /// The dodge a jump press starts with these movement keys held, or null for an ordinary jump. Back alone (the
    /// two side keys cancel each other) always slides back, <paramref name="sprinting"/> or not. The rest take the
    /// sprint: exactly one side key slides to that side, and with back held too it slides back and to that side.
    /// Forward held is always an ordinary jump.
    /// </summary>
    public static DodgeDirection? DirectionOf(bool forward, bool back, bool left, bool right, bool sprinting)
    {
        if (forward) return null;
        if (left == right) return back ? DodgeDirection.Back : null;
        if (!sprinting) return null;
        if (back) return left ? DodgeDirection.BackLeft : DodgeDirection.BackRight;
        return left ? DodgeDirection.Left : DodgeDirection.Right;
    }

    /// <summary>The unit horizontal heading (x, z) a dodge carries a body along, given its horizontal
    /// <paramref name="forward"/> and <paramref name="right"/> axes.</summary>
    public static Vector2 Heading(DodgeDirection direction, Vector3 forward, Vector3 right)
    {
        var heading = direction switch
        {
            DodgeDirection.Left => -right,
            DodgeDirection.Right => right,
            DodgeDirection.BackLeft => -forward - right,
            DodgeDirection.BackRight => -forward + right,
            _ => -forward,
        };
        var flat = new Vector2(heading.X, heading.Z);
        return flat.LengthSquared() > 1e-8f ? Vector2.Normalize(flat) : Vector2.Zero;
    }

    /// <summary>The horizontal speed in blocks/s at <paramref name="progress"/> (0..1) through a dodge: a burst at
    /// <see cref="CombatConfig.DodgeStartSpeed"/> that eases off to <see cref="CombatConfig.DodgeEndSpeed"/>.</summary>
    public static float SpeedAt(float progress) =>
        MathUtils.Lerp(CombatConfig.DodgeStartSpeed, CombatConfig.DodgeEndSpeed, MathUtils.SmoothStep(MathUtils.Clamp01(progress)));

    /// <summary>The roll in radians the view takes at <paramref name="progress"/> through a dodge: in a side slide the
    /// head leans over with the body, away from where it slides (the feet lead), level again at both ends (positive
    /// leans right, <see cref="Juice.StrafeTilt"/>'s sign), a diagonal like its side; a slide straight back never
    /// rolls the view.</summary>
    public static float ViewRoll(DodgeDirection direction, float progress)
    {
        if (direction == DodgeDirection.Back) return 0f;
        var side = direction is DodgeDirection.Right or DodgeDirection.BackRight ? -1f : 1f;
        return side * MathUtils.ToRadians(PlayerConfig.DodgeViewRollDegrees) * Arc(progress);
    }

    /// <summary>How far the eye sinks at <paramref name="progress"/> through a dodge, in blocks (the body low in its
    /// slide), 0 at both ends.</summary>
    public static float ViewDip(float progress) => PlayerConfig.DodgeViewDipBlocks * Arc(progress);

    private static float Arc(float progress) => MathF.Sin(MathUtils.Clamp01(progress) * MathF.PI);
}
