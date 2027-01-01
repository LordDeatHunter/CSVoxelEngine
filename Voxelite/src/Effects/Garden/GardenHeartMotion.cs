using System;
using System.Numerics;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Effects.Garden;

/// <summary>
/// How the heart of a garden gate gives way, GL-free, by what opens it: a key turns in the bronze plate and the plate swings
/// loose and falls; the bud unfolds into a glowing flower; the knot of thorns untwists coil by coil and drops; the sigil
/// lights up strip by strip and the disc slides apart. All of it over
/// <see cref="GardenPlayConfig.GateHeartSeconds"/>, after which the pieces go with the leaves. The pieces are
/// <see cref="GardenHeartShapes.Cut"/>'s, by their place there.
/// </summary>
internal static class GardenHeartMotion
{
    private const float Heart = GardenPlayConfig.GateHeartSeconds;
    // Seconds the pieces take to be gone once the heart gave way
    private const float GoneSeconds = 0.75f;
    private const float FallBlocks = 1.6f;
    private const float KeyInSeconds = 0.22f;
    private const float KeyTurnedSeconds = 0.55f;

    /// <summary>The pose of <paramref name="piece"/> (from 1; 0 is the frame, which withers with its cell)
    /// <paramref name="time"/> seconds into the opening.</summary>
    internal static GardenPose PoseOf(GardenGateKind kind, int piece, float time) => kind switch
    {
        GardenGateKind.Key => Plate(time),
        GardenGateKind.Puzzle => Bud(piece, time),
        GardenGateKind.Fight => Knot(piece, time),
        _ => Disc(piece, time),
    };

    /// <summary>The key in a key gate's plate: slid in, turned a quarter, then carried by the plate. Its bow is toward +Z
    /// with the shaft along the way in.</summary>
    internal static GardenPose KeyPose(float time)
    {
        var slide = MathUtils.EaseOutCubic(Part(time, 0f, KeyInSeconds));
        var turn = MathUtils.EaseInOutCubic(Part(time, KeyInSeconds + 0.05f, KeyTurnedSeconds));
        // A key model stands on its shaft: laid down it points into the plate
        var pose = Matrix4x4.CreateRotationX(MathF.PI / 2f)
                   * Matrix4x4.CreateRotationZ(-turn * MathF.PI / 2f)
                   * Matrix4x4.CreateTranslation(0f, 0.04f, 0.72f + (1f - slide) * 0.45f);
        var plate = Plate(time);
        return plate with { Model = pose * plate.Model, Glow = 0.25f * slide };
    }

    // The plate hangs on its left edge once the key has turned, swings out twice and falls
    private static GardenPose Plate(float time)
    {
        var radius = GardenHeartShapes.RadiusOf(GardenGateKind.Key);
        var jolt = MathF.Sin(Part(time, KeyTurnedSeconds - 0.08f, KeyTurnedSeconds + 0.08f) * MathF.PI) * 0.03f;
        var swing = Part(time, KeyTurnedSeconds, Heart + 0.15f);
        var angle = -MathUtils.EaseOutCubic(swing) * 1.75f - MathF.Sin(swing * MathF.Tau) * 0.18f;
        var hinge = new Vector3(-radius, 0f, 0.5f);
        var model = Matrix4x4.CreateTranslation(-hinge) * Matrix4x4.CreateRotationY(angle)
                    * Matrix4x4.CreateTranslation(hinge + new Vector3(0f, 0f, jolt));
        return Gone(model, time, Heart + 0.1f, spin: 1.6f);
    }

    private static GardenPose Bud(int piece, float time)
    {
        var open = MathUtils.EaseInOutCubic(Part(time, 0.05f, 0.55f));
        if (piece <= 2)
        {
            // The two halves of the closed bud fold down to either side
            if (open >= 1f) return GardenPose.Hidden;
            var side = piece == 1 ? 1f : -1f;
            var foot = new Vector3(0f, -0.32f, 0f);
            return new GardenPose(Matrix4x4.CreateTranslation(-foot)
                                  * Matrix4x4.CreateScale(1f - 0.75f * open, 1f - 0.45f * open, 1f)
                                  * Matrix4x4.CreateRotationZ(side * open * 1.15f)
                                  * Matrix4x4.CreateTranslation(foot));
        }

        var bloom = MathUtils.EaseOutCubic(Part(time, 0.2f, Heart));
        if (bloom <= 0f) return GardenPose.Hidden;
        if (piece == 3)
        {
            var pulse = 1f + 0.15f * MathF.Sin(time * 9f);
            return Gone(AboutFront(Matrix4x4.CreateScale(bloom * pulse * 1.3f, bloom * pulse * 1.3f, 1f), 0.09f), time,
                Heart + 0.25f, spin: 0f) with { Glow = bloom };
        }

        // The petals rise out of the middle toward the eye and lie back into a flower, one just after the other
        var index = piece - 4;
        var unfold = MathUtils.EaseOutCubic(Part(time, 0.2f + index * 0.03f, Heart));
        var tilt = 1.25f - 1.0f * unfold;
        var petal = Matrix4x4.CreateTranslation(0f, 0f, -0.5f)
                    * Matrix4x4.CreateScale(unfold)
                    * Matrix4x4.CreateRotationX(tilt)
                    * Matrix4x4.CreateRotationZ(index * MathF.Tau / GardenHeartShapes.Petals)
                    * Matrix4x4.CreateTranslation(0f, 0f, 0.54f + (index & 1) * 0.02f);
        return Gone(petal, time, Heart + 0.1f + index * 0.03f, spin: (index & 1) == 0 ? 2.4f : -2.4f)
            with { Glow = 0.35f * unfold };
    }

    // The coils turn back the way they were wound, the inner ones farthest, and come loose toward the eye
    private static GardenPose Knot(int piece, float time)
    {
        var loose = MathUtils.EaseInOutCubic(Part(time, 0f, Heart));
        var coil = piece - 1;
        var isHooks = coil == GardenHeartShapes.Coils;
        var angle = -loose * (GardenHeartShapes.Coils + 1 - coil) * 1.5f;
        var scale = isHooks ? 1f - 0.35f * loose : 1f + 0.12f * loose;
        var model = AboutFront(Matrix4x4.CreateScale(scale, scale, 1f) * Matrix4x4.CreateRotationZ(angle),
            isHooks ? 0f : 0.03f + loose * (GardenHeartShapes.Coils - coil) * 0.07f);
        return Gone(model, time, Heart - 0.1f + coil * 0.07f, spin: 2f - coil);
    }

    private static GardenPose Disc(int piece, float time)
    {
        var index = piece - 1;
        // The strips light up from the top down, all of them before the leaves start
        var lit = Part(time, index * Heart * 0.8f / GardenHeartShapes.Strips, (index + 1.6f) * Heart * 0.8f / GardenHeartShapes.Strips);
        var part = MathUtils.EaseInOutCubic(Part(time, Heart, Heart + GoneSeconds));
        if (part >= 1f) return GardenPose.Hidden;
        var side = (index & 1) == 0 ? 1f : -1f;
        return new GardenPose(Matrix4x4.CreateScale(1f - part, 1f - 0.5f * part, 1f)
                              * Matrix4x4.CreateTranslation(side * part * 0.6f, 0f, 0.01f), lit * (1f - 0.4f * part));
    }

    // Once the heart gave way: the piece drops, tumbling, and shrinks away before it reaches the ground
    private static GardenPose Gone(Matrix4x4 model, float time, float from, float spin)
    {
        var gone = Part(time, from, from + GoneSeconds);
        if (gone <= 0f) return new GardenPose(model);
        if (gone >= 1f) return GardenPose.Hidden;
        var center = new Vector3(0f, 0f, 0.5f);
        var fall = Matrix4x4.CreateTranslation(-center) * Matrix4x4.CreateScale(1f - gone * gone)
                   * Matrix4x4.CreateRotationZ(spin * gone) * Matrix4x4.CreateRotationX(spin * 0.5f * gone)
                   * Matrix4x4.CreateTranslation(center + new Vector3(0f, -FallBlocks * gone * gone, 0.25f * gone));
        return new GardenPose(model * fall);
    }

    // A pose about the middle of the cell's front, moved `outward` toward the eye
    private static Matrix4x4 AboutFront(Matrix4x4 pose, float outward) =>
        Matrix4x4.CreateTranslation(0f, 0f, -0.5f) * pose * Matrix4x4.CreateTranslation(0f, 0f, 0.5f + outward);

    private static float Part(float time, float from, float to) => MathUtils.Clamp01((time - from) / (to - from));
}
