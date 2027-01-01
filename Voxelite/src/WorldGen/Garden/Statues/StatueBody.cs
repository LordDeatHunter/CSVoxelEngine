using System;
using System.Numerics;

namespace VoxelEngine.WorldGen.Garden.Statues;

/// <summary>
/// A statue's measures and where it looks, GL-free: the plinth of <c>models/block/garden_statue_plinth.json</c> and the neck
/// and eyes of <c>models/entity/garden_statue.bbmodel</c>, in blocks. Angles are radians and go as a camera's: yaw 0 looks
/// along -z and grows to the left, pitch grows upward. A point is (x, height, z) with a column's middle at whole numbers
/// plus one half in the world, and at whole numbers in a garden's own frame; the sums are the same in both.
/// </summary>
public static class StatueBody
{
    /// <summary>The plinth's top over the statue's floor.</summary>
    public const float PlinthTop = 0.3125f;

    /// <summary>The neck over the figure's soles, the point its head turns about.</summary>
    public const float NeckHeight = 22f / 16f;

    /// <summary>The farthest a head turns from its body, and looks up or down.</summary>
    public const float MaxHeadYaw = 70f * MathF.PI / 180f;
    public const float MaxHeadPitch = 42f * MathF.PI / 180f;

    // The middle between the eyes, from the neck
    private static readonly Vector3 Eyes = new(0f, 3.4f / 16f, -3f / 16f);

    // Enough for a gaze to settle on its target: every round shrinks the error by the eyes' offset over the distance
    private const int AimRounds = 8;

    /// <summary>The unit direction of a yaw and a pitch.</summary>
    public static Vector3 Forward(float yaw, float pitch)
    {
        var flat = MathF.Cos(pitch);
        return new Vector3(-MathF.Sin(yaw) * flat, MathF.Sin(pitch), -MathF.Cos(yaw) * flat);
    }

    /// <summary>The yaw that faces along (<paramref name="dx"/>, <paramref name="dz"/>).</summary>
    public static float YawOf(float dx, float dz) => MathF.Atan2(-dx, -dz);

    /// <summary>The angle in -pi..pi that <paramref name="radians"/> comes to.</summary>
    public static float Wrap(float radians) => MathF.IEEERemainder(radians, MathF.Tau);

    /// <summary>The ray out of the eyes of a statue on the floor point <paramref name="floor"/>.</summary>
    public static (Vector3 Origin, Vector3 Direction) Gaze(Vector3 floor, float bodyYaw, float headYaw, float headPitch)
    {
        var yaw = bodyYaw + headYaw;
        return (EyesAt(floor, yaw, headPitch), Forward(yaw, headPitch));
    }

    /// <summary>The turn of the head that makes a statue on <paramref name="floor"/> look exactly at
    /// <paramref name="target"/>. Not limited to what a neck can do: the caller picks a body yaw it is possible from.</summary>
    public static (float HeadYaw, float HeadPitch) LookAt(Vector3 floor, float bodyYaw, Vector3 target)
    {
        float yaw = 0f, pitch = 0f;
        for (var i = 0; i < AimRounds; i++)
        {
            var to = target - EyesAt(floor, yaw, pitch);
            yaw = YawOf(to.X, to.Z);
            pitch = MathF.Atan2(to.Y, MathF.Sqrt(to.X * to.X + to.Z * to.Z));
        }
        return (Wrap(yaw - bodyYaw), pitch);
    }

    /// <summary>Whether a neck turns that far.</summary>
    public static bool CanTurn(float headYaw, float headPitch) =>
        MathF.Abs(headYaw) <= MaxHeadYaw && MathF.Abs(headPitch) <= MaxHeadPitch;

    private static Vector3 EyesAt(Vector3 floor, float yaw, float pitch) =>
        floor + new Vector3(0f, PlinthTop + NeckHeight, 0f)
              + Vector3.Transform(Eyes, Matrix4x4.CreateRotationX(pitch) * Matrix4x4.CreateRotationY(yaw));
}
