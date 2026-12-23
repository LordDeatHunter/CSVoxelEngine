using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.Particles;

namespace VoxelEngine.Player.Posing;

/// <summary>The eating hand follows the head. Bite contacts run on the item's shared use clock.</summary>
internal sealed class EatingPose
{
    private const float FirstContact = 0.32f;
    private const float Interval = 0.22f;
    private const int Bites = 3;
    private int _emitted;
    internal float Weight { get; private set; }
    internal float Bite { get; private set; }

    internal void Reset()
    {
        _emitted = 0;
        Weight = Bite = 0f;
    }

    internal void SetProgress(float progress)
    {
        Weight = MathUtils.SmoothStep(progress / 0.24f) * MathUtils.SmoothStep((1f - progress) / 0.18f);
        var phase = (progress - FirstContact) / Interval;
        Bite = Weight * MathUtils.SmoothStep(1f - 2f * MathF.Abs(phase - Math.Clamp(MathF.Round(phase), 0f, Bites - 1)));
    }

    internal void Lower(float dt)
    {
        Weight = MathF.Max(0f, Weight - dt / 0.15f);
        Bite = MathF.Min(Bite, Weight);
    }

    // In first person the body is set back from the eye. Reach past that offset so the food stays in view.
    internal Vector3 HandTarget(float back, bool left) =>
        new((left ? -1f : 1f) * (0.15f - 0.055f * Bite), -0.075f + 0.06f * Bite + back * (0.22f + 0.12f * Bite),
            -0.39f + 0.08f * Bite - 1.35f * back);

    internal Matrix4x4 Held(Matrix4x4 hand, Matrix4x4 display, float pitch, bool left, float scale, Vector3 restGrip)
    {
        var side = left ? -1f : 1f;
        var tilt = Matrix4x4.CreateRotationX(MathUtils.ToRadians(pitch) * 0.8f * Weight);
        var grip = Vector3.TransformNormal(new Vector3(-side * 0.067f, 0.10f, -0.012f), tilt);
        return HeldItemPose.Pose(hand, display * Matrix4x4.CreateRotationY(-side * Weight * 0.42f) * tilt,
            scale * (1f - 0.32f * Weight), Vector3.Lerp(restGrip, grip, Weight));
    }

    internal void EmitBites(PlayerModel player, ushort main, ushort off, Vector3 eye, float yaw, float pitch,
        float back, BlockDebrisSystem debris, WorldSounds sounds, bool local)
    {
        if (_emitted >= Bites || player.UsePoseActive != UsePose.Eat || player.UseCharge is not { } progress
            || progress < FirstContact + _emitted * Interval) return;
        var left = player.ArmsSwapped;
        if (ItemRegistry.TryGet(left ? off : main) is not { UsePose: UsePose.Eat } food) return;
        var held = HeldItemPose.SpriteMatrix(player, food, eye, yaw, pitch, back, left);
        var origin = Vector3.Transform(new Vector3(left ? 0.28f : -0.28f, 0.1f, 0f), held);
        var color = ToolShatter.ColorOf(food, new Vector3(0.85f, 0.65f, 0.36f));
        while (_emitted < Bites && progress >= FirstContact + _emitted * Interval)
        {
            debris.Crumbs(origin, color);
            if (food.UseSfx is { } group)
            {
                if (local) sounds.Play(group);
                else sounds.PlayAt(group, origin);
            }
            _emitted++;
        }
    }
}
