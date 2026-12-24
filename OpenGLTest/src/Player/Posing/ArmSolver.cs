using System;
using System.Numerics;
using static VoxelEngine.Player.PlayerRig;

namespace VoxelEngine.Player.Posing;

/// <summary>The two-bone arm math: where a shoulder pitch and elbow put the hand, and the joints that reach a given hand offset.</summary>
internal static class ArmSolver
{
    // Hand offset from the shoulder in the arm's bend plane (y, z), before the sweep yaw, for a
    // given shoulder pitch and elbow. Matches GetPartMatrix's arm chain exactly, so the two-bone
    // solve below can invert it.
    internal static void ArmHandOffset(float shoulder, float elbow, out float y, out float z)
    {
        var a = ForearmLength * MathF.Cos(elbow) + UpperArmLength;
        var b = ForearmLength * MathF.Sin(elbow);
        y = -a * MathF.Cos(shoulder) + b * MathF.Sin(shoulder);
        z = -(a * MathF.Sin(shoulder) + b * MathF.Cos(shoulder));
    }

    // Two-bone solve: the shoulder pitch and elbow that reach a hand offset (y, z) with the
    // shoulder itself fixed. Lets the slice drop the hand by re-posing the arm instead of
    // translating it, which would detach the shoulder from the torso (visible in third person).
    internal static (float Shoulder, float Elbow) SolveArm(float y, float z)
    {
        var span = UpperArmLength + ForearmLength;
        var reach = MathF.Min(MathF.Sqrt(y * y + z * z), span - 1e-4f);
        var elbow = 2f * MathF.Acos(Math.Clamp(reach / span, 0f, 1f));
        var a = ForearmLength * MathF.Cos(elbow) + UpperArmLength;
        var b = ForearmLength * MathF.Sin(elbow);
        var det = a * a + b * b;
        return (MathF.Atan2((b * y - a * z) / det, -(a * y + b * z) / det), elbow);
    }

    /// <summary>
    /// The upper-arm and forearm frames (as <see cref="LimbFrames"/> builds them: the bones run down their own -Y and
    /// the elbow hinges about its X) that put the fist on <paramref name="hand"/>, an offset from the shoulder in the
    /// space the frames are given in, with the elbow swung toward <paramref name="pole"/>. A hand out of reach is
    /// met with the arm straight along it. <paramref name="forearm"/> is the forearm's length down to the fist.
    /// </summary>
    internal static (Quaternion Upper, Quaternion Fore) Reach(Vector3 hand, Vector3 pole, float forearm)
    {
        var span = UpperArmLength + forearm;
        var distance = Math.Clamp(hand.Length(), 0.05f, span - 1e-3f);
        var along = hand.LengthSquared() > 1e-8f ? Vector3.Normalize(hand) : -Vector3.UnitY;
        // The elbow sits off the shoulder-to-hand line, toward the pole
        var side = pole - along * Vector3.Dot(pole, along);
        side = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side)
            : Vector3.Normalize(Vector3.Cross(along, MathF.Abs(along.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY));
        var toElbow = (UpperArmLength * UpperArmLength - forearm * forearm + distance * distance) / (2f * distance);
        var off = MathF.Sqrt(MathF.Max(0f, UpperArmLength * UpperArmLength - toElbow * toElbow));
        var elbow = along * toElbow + side * off;
        var upperAxis = Vector3.Normalize(elbow);
        var foreAxis = Vector3.Normalize(along * distance - elbow);
        var hinge = Vector3.Normalize(Vector3.Cross(side, along));
        var upper = Frame(hinge, upperAxis);
        var foreWorld = Frame(hinge, foreAxis);
        return (upper, Quaternion.Normalize(Quaternion.Concatenate(foreWorld, Quaternion.Inverse(upper))));
    }

    // The frame whose X is the hinge and whose -Y runs down the bone
    private static Quaternion Frame(Vector3 hinge, Vector3 bone)
    {
        var z = Vector3.Cross(hinge, -bone);
        return LimbFrames.FrameOf(new Matrix4x4(
            hinge.X, hinge.Y, hinge.Z, 0f,
            -bone.X, -bone.Y, -bone.Z, 0f,
            z.X, z.Y, z.Z, 0f,
            0f, 0f, 0f, 1f));
    }

    /// <summary>The frames that reach a point in torso space, accounting for the moving shoulder socket, and where the
    /// shoulder is seated for them.</summary>
    internal static (Quaternion Upper, Quaternion Fore, Vector3 Shoulder) SeatedReach(Vector3 shoulder, Vector3 socket,
        Vector3 target, Vector3 pole, float handDepth)
    {
        // The socket slides with the solved frame itself, so solve, seat the shoulder and solve again
        var (solvedUpper, _) = Reach(target - shoulder, pole, -handDepth);
        var seated = shoulder + socket * (LimbFrames.ShoulderSocketInward * LimbFrames.SocketWeight(solvedUpper));
        var (upper, fore) = Reach(target - seated, pole, -handDepth);
        return (upper, fore, seated);
    }

    /// <summary>Reach a point in torso space, accounting for the moving shoulder socket.</summary>
    internal static void BlendReach(Vector3 shoulder, Vector3 socket, Vector3 target, Vector3 pole,
        float handDepth, float weight, ref Quaternion upper, ref Quaternion fore)
    {
        var (solvedUpper, solvedFore, _) = SeatedReach(shoulder, socket, target, pole, handDepth);
        LimbFrames.Blend(ref upper, solvedUpper, weight);
        LimbFrames.Blend(ref fore, solvedFore, weight);
    }
}
