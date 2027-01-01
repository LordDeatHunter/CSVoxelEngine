using System;
using System.Numerics;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// How the loose end of a long beard hangs (a beard model's "Beard" group): from the chin, straight down before the chest
/// whatever the head does. A look down would drive it through the body, so it turns back against the head's pitch and out as far
/// as the chest is in its way. GL-free.
/// </summary>
internal static class BeardPose
{
    /// <summary>Where it hangs from on the resting body (blocks), and so the pivot of every "Beard" group.</summary>
    internal static readonly Vector3 Hinge = new Vector3(0f, 22.6f, -3.6f) / 16f;

    /// <summary>The longest one hangs this far (blocks) below the hinge, and is this wide to either side.</summary>
    internal const float Length = 6.5f / 16f, HalfWidth = 2f / 16f;

    // The neck's height (blocks), and how far before it the chest reaches, a tunic included
    private const float NeckY = 22f / 16f;
    private const float ChestReach = 2.7f / 16f;
    // A raised chin lifts the beard with it by this share
    private const float LiftShare = 0.5f;

    /// <summary>The turn (radians, about the head's side axis, positive forward) of the beard against a head pitched by
    /// <paramref name="headPitch"/> (positive up) and turned by <paramref name="headYaw"/> off the body, whose chest stands out by
    /// <paramref name="chestDepth"/> (blocks).</summary>
    internal static float Swing(float headPitch, float headYaw, float chestDepth)
    {
        // How far before the neck the hinge is, along the way the head is turned
        var reach = -Hinge.Z * MathF.Cos(headPitch) - (Hinge.Y - NeckY) * MathF.Sin(headPitch);
        var chest = (ChestReach + chestDepth + HalfWidth * MathF.Abs(MathF.Sin(headYaw))) / MathF.Max(0.5f, MathF.Cos(headYaw));
        var clear = MathF.Asin(Math.Clamp((chest - reach) / Length, 0f, 1f));
        return MathF.Max(clear, headPitch * LiftShare) - headPitch;
    }
}
