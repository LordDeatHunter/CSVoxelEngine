using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.Particles;

namespace VoxelEngine.Player.Posing;

/// <summary>The hand at the mouth, of a meal and of a drink. The hand follows the head and the contacts run on the item's
/// shared use clock: a meal's three bites, or a drink's two swallows, over which the cup tips further and further
/// (<see cref="Tip"/>) and the head leans back.</summary>
internal sealed class EatingPose
{
    private const float FirstContact = 0.32f;
    private const float Interval = 0.22f;
    private const int Bites = 3;
    private const float FirstSwallow = 0.3f;
    private const float SwallowInterval = 0.32f;
    private const int Swallows = 2;
    // How far a drink's cup is tipped by its end, and the head leaned back with it, in radians
    private const float TipAngle = 1.05f;
    private const float LeanBack = 0.26f;
    private const float BiteNod = 0.06f;
    private int _emitted;
    private bool _drinks;
    internal float Weight { get; private set; }
    internal float Bite { get; private set; }

    /// <summary>How far a drink is tipped at the mouth, 0..1; always 0 for a meal.</summary>
    internal float Tip { get; private set; }

    /// <summary>How far the head bows to the hand, in radians: to each bite, and back from a drink.</summary>
    internal float Nod => BiteNod * Bite * (_drinks ? 0.5f : 1f) - LeanBack * Tip;

    private float First => _drinks ? FirstSwallow : FirstContact;
    private float Gap => _drinks ? SwallowInterval : Interval;
    private int Contacts => _drinks ? Swallows : Bites;

    /// <summary>Starts from the hand at rest, for a drink or a meal.</summary>
    internal void Reset(bool drinks)
    {
        _drinks = drinks;
        _emitted = 0;
        Weight = Bite = Tip = 0f;
    }

    internal void SetProgress(float progress)
    {
        Weight = MathUtils.SmoothStep(progress / 0.24f) * MathUtils.SmoothStep((1f - progress) / 0.18f);
        var phase = (progress - First) / Gap;
        Bite = Weight * MathUtils.SmoothStep(1f - 2f * MathF.Abs(phase - Math.Clamp(MathF.Round(phase), 0f, Contacts - 1)));
        // Half tipped by the first swallow, then on as the cup empties
        Tip = _drinks ? Weight * (0.55f * MathUtils.SmoothStep((progress - 0.14f) / 0.18f) + 0.45f * MathUtils.SmoothStep((progress - 0.3f) / 0.45f)) : 0f;
    }

    internal void Lower(float dt)
    {
        Weight = MathF.Max(0f, Weight - dt / 0.15f);
        Bite = MathF.Min(Bite, Weight);
        Tip = MathF.Min(Tip, Weight);
    }

    // In first person the body is set back from the eye. Reach past that offset so the food stays in view.
    internal Vector3 HandTarget(float back, bool left) =>
        new((left ? -1f : 1f) * (0.15f - 0.055f * Bite), -0.075f + 0.06f * Bite + back * (0.22f + 0.12f * Bite),
            -0.39f + 0.08f * Bite - 1.35f * back);

    internal Matrix4x4 Held(Matrix4x4 hand, Matrix4x4 display, float pitch, bool left, float scale, Vector3 restGrip)
    {
        var side = left ? -1f : 1f;
        var tilt = Matrix4x4.CreateRotationX(MathUtils.ToRadians(pitch) * 0.8f * Weight + TipAngle * Tip);
        var grip = Vector3.TransformNormal(new Vector3(-side * 0.067f, 0.10f, -0.012f), tilt);
        return HeldItemPose.Pose(hand, display * Matrix4x4.CreateRotationY(-side * Weight * 0.42f) * tilt,
            scale * (1f - 0.32f * Weight), Vector3.Lerp(restGrip, grip, Weight));
    }

    /// <summary>A bucket carried by its bail (<paramref name="hung"/>, <see cref="HeldItemPose.BailMatrix"/>) brought to the
    /// mouth of a drinker facing <paramref name="yawDeg"/>: the pail rises into the hand and tips its rim toward the face.</summary>
    internal Matrix4x4 Raised(in Matrix4x4 hung, float yawDeg)
    {
        if (Weight <= 0f) return hung;
        var bail = Vector3.Transform(new Vector3(0f, HeldItemPose.BailHeight, 0f), hung);
        var drop = bail.Y - hung.Translation.Y;
        var toFace = -Vector3Utils.FromYawPitch(yawDeg, 0f);
        return hung * Matrix4x4.CreateTranslation(-hung.Translation) * Matrix4x4.CreateScale(1f - 0.32f * Weight)
            * Matrix4x4.CreateFromAxisAngle(Vector3.Cross(Vector3.UnitY, toFace), TipAngle * Tip)
            * Matrix4x4.CreateTranslation(bail - new Vector3(0f, drop * (1f - Weight), 0f));
    }

    internal void EmitBites(PlayerModel player, ushort main, ushort off, Vector3 eye, float yaw, float pitch,
        float back, BlockDebrisSystem debris, WorldSounds sounds, bool local)
    {
        if (_emitted >= Contacts || player.UsePoseActive is not (UsePose.Eat or UsePose.Drink) || player.UseCharge is not { } progress
            || progress < First + _emitted * Gap) return;
        var left = player.ArmsSwapped;
        if (ItemRegistry.TryGet(left ? off : main) is not { UsePose: UsePose.Eat or UsePose.Drink } food) return;
        var held = HeldItemPose.SpriteMatrix(player, food, eye, yaw, pitch, back, left);
        var origin = Vector3.Transform(new Vector3(left ? 0.28f : -0.28f, 0.1f, 0f), held);
        var color = ToolShatter.ColorOf(food, new Vector3(0.85f, 0.65f, 0.36f));
        while (_emitted < Contacts && progress >= First + _emitted * Gap)
        {
            if (!_drinks) debris.Crumbs(origin, color);
            if (food.UseSfx is { } group)
            {
                if (local) sounds.Play(group);
                else sounds.PlayAt(group, origin);
            }
            _emitted++;
        }
    }
}
