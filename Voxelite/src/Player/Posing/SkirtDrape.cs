using System;
using System.Numerics;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// How a skirt hangs over the legs, GL-free: <see cref="Place"/> carries every point of the cloth from where it was modeled to
/// where the pose puts it. The front lies over the leg that is forward, the back over the one behind, and the cloth between
/// them is stretched from one to the other, so no leg goes through and no gap opens at the sides. Below the knees it does the
/// same over the shins, for a long skirt. Where no leg pushes it, it hangs straight down. Angles are in radians in the body's
/// own space, a leg's forward swing positive.
/// </summary>
/// <param name="LeftHip">The left thigh's swing.</param>
/// <param name="RightHip">The right thigh's swing.</param>
/// <param name="LeftShin">The left shin's swing, its knee's bend included.</param>
/// <param name="RightShin">The right shin's swing, its knee's bend included.</param>
/// <param name="Spread">How far each thigh is turned out to its side (<see cref="RidePose.LegSpread"/>).</param>
/// <param name="LegYaw">How far the legs are turned about their own length.</param>
/// <param name="Seat">How far the wearer is seated on a mount, 0..1: the back then lies spread over it.</param>
/// <param name="Billow">How far the air of a fall lifts the hem, all round.</param>
internal readonly record struct SkirtDrape(float LeftHip, float RightHip, float LeftShin, float RightShin, float Spread,
    float LegYaw, float Seat, float Billow, float Splay)
{
    /// <summary>The body part a skirt's cloth is modeled in. The player's own body has no such part.</summary>
    public const string Part = "Skirt";

    // Cloth this far before or behind the body's middle, in blocks, goes with the front or the back alone
    private const float SideDepth = 1.9f / 16f;
    // How much of the way the cloth over one leg gives way to it from the outermost leg
    private const float Sag = 0.5f;
    // The cloth turns round the knee over this length above it, and stands off it at most this much farther than elsewhere
    private const float KneeSoftness = 1.2f / 16f;
    private const float KneeReach = 1.6f;
    // A calf folded up past this lifts the back of the skirt with it
    private const float CalfFold = -1.25f;
    private const float CalfLift = 0.75f;
    // The cloth never stands up past this
    private const float Highest = -1.55f;
    // How far back a seated wearer's skirt lies
    private const float SeatAngle = -0.6f;
    // A fall at this speed (blocks per second) lifts the hem the most
    private const float FullFall = 14f;
    private const float MostBillow = 0.3f;

    /// <summary>The cloth over a body in <paramref name="pose"/>, falling at <paramref name="fall"/> blocks per second.</summary>
    internal static SkirtDrape Over(in PlayerModel.Pose pose, float spread, float legYaw, float seat, float fall, float splay = 0f) =>
        new(pose.LeftHip, pose.RightHip, pose.LeftHip + pose.LeftKnee, pose.RightHip + pose.RightKnee, spread, legYaw, seat,
            MathUtils.SmoothStep(MathUtils.Clamp01(fall / FullFall)) * MostBillow, splay);

    /// <summary>Where <paramref name="rest"/>, a point of the cloth modeled over straight legs, is now. Both are in blocks from the
    /// middle of the hips. <paramref name="hipX"/> is how far each leg's joint is to its side of it, and
    /// <paramref name="thigh"/> and <paramref name="shin"/> are the lengths of the leg.</summary>
    internal Vector3 Place(Vector3 rest, float hipX, float thigh, float shin)
    {
        var right = rest.X > 0f;
        var own = MathUtils.Clamp01(MathF.Abs(rest.X) / hipX) * Sag;
        var (hip, calf) = right ? (RightHip, RightShin) : (LeftHip, LeftShin);

        var front = MathUtils.Lerp(MathF.Max(LeftHip, RightHip), hip, own);
        var frontLow = MathF.Max(MathUtils.Lerp(MathF.Max(LeftShin, RightShin), calf, own), MathF.Min(0f, front));
        var folded = MathUtils.Lerp(MathF.Min(LeftShin, RightShin), calf, own);
        var back = MathF.Min(MathUtils.Lerp(MathF.Min(LeftHip, RightHip), hip, own), SeatAngle * Seat)
                   - MathF.Max(0f, CalfFold - folded) * CalfLift;
        var backLow = MathF.Max(MathF.Min(folded, SeatAngle * Seat), Highest);

        var down = -rest.Y;
        var toFront = MathUtils.Clamp01(0.5f - rest.Z / (2f * SideDepth));
        var place = Vector2.Lerp(Hang(down, rest.Z, back - Billow, backLow - Billow, thigh, shin),
            Hang(down, rest.Z, front + Billow, frontLow + Billow, thigh, shin), toFront);
        var aside = Billow * MathF.Max(0f, down) * (1f - MathF.Abs(2f * toFront - 1f));
        var point = new Vector3(rest.X + (right ? aside : -aside), place.X, place.Y);

        // Turned out and round with the leg it lies over, and half way between them over the middle
        if (Spread == 0f && LegYaw == 0f && Splay == 0f) return point;
        var toRight = MathUtils.Clamp01(0.5f + rest.X / (2f * hipX));
        point = Vector3.Lerp(WithLeg(point, -hipX), WithLeg(point, hipX), toRight);
        // Turned legs stand one before the other in the middle: the cloth clears the outer one
        point.Z += (1f - 2f * toFront) * (1f - MathF.Abs(2f * toRight - 1f)) * hipX * MathF.Abs(MathF.Sin(LegYaw));
        return point;
    }

    private Vector3 WithLeg(Vector3 point, float hipX)
    {
        var joint = new Vector3(hipX, 0f, 0f);
        var turn = Matrix4x4.CreateRotationZ(MathF.Sign(hipX) * Spread) * Matrix4x4.CreateRotationY(LegYaw - MathF.Sign(hipX) * Splay);
        return Vector3.Transform(point - joint, turn) + joint;
    }

    // A point this far down a sheet that hangs off the hips at one angle and from the knee on at another, standing off the leg's
    // middle by depth (forward negative): its height and depth
    private static Vector2 Hang(float down, float depth, float upper, float lower, float thigh, float shin)
    {
        if (down <= thigh - KneeSoftness) return Along(upper, down, depth);
        var knee = Along(upper, thigh, 0f);
        var bend = MathF.Max(MathF.Cos((upper - lower) / 2f), 1f / KneeReach);
        var turn = knee + Along((upper + lower) / 2f, 0f, depth / bend);
        return down < thigh
            ? Vector2.Lerp(Along(upper, thigh - KneeSoftness, depth), turn, (down - thigh + KneeSoftness) / KneeSoftness)
            : Vector2.Lerp(turn, knee + Along(lower, shin, depth), (down - thigh) / shin);
    }

    private static Vector2 Along(float angle, float down, float depth)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new Vector2(-down * cos - depth * sin, -down * sin + depth * cos);
    }
}
