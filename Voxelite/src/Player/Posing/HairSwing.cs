using System;
using System.Numerics;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// The parts of a long hairstyle that hang off the head: one chain of two links down the back and one before each shoulder.
/// Hair stiff on the head would cut through the body as the head tips, so a chain follows the head while that carries it away
/// from the body, hangs along the body when the head tips the other way, and is always held clear of the torso; running,
/// falling and turning swing it. A style draws what it likes in these parts, its rest shape being the one of a head held level.
/// </summary>
internal sealed class HairSwing(PlayerModel model)
{
    /// <summary>The hanging parts, each root before its end.</summary>
    internal static readonly string[] Parts = ["HairBack", "HairBackEnd", "HairL", "HairLEnd", "HairR", "HairREnd"];

    // A chain in model space (blocks): where it leaves the head, where it bends, and the side of the body it hangs on
    // (1 behind, -1 before)
    private readonly record struct Chain(Vector3 Root, Vector3 Bend, float Side)
    {
        internal float RootLength => Root.Y - Bend.Y;
    }

    private static readonly Chain[] Chains =
    [
        new(new Vector3(0f, 24f, 4.1f) / 16f, new Vector3(0f, 19.4f, 4.1f) / 16f, 1f),
        new(new Vector3(-2.8f, 24.2f, -3.6f) / 16f, new Vector3(-2.8f, 20.4f, -3.6f) / 16f, -1f),
        new(new Vector3(2.8f, 24.2f, -3.6f) / 16f, new Vector3(2.8f, 20.4f, -3.6f) / 16f, -1f),
    ];

    // How far the middle of a chain keeps from the middle of the torso, in blocks: half the torso, a tunic and half the hair
    private const float Clear = 3.6f / 16f;
    // The shares of the chest's own depth a front chain keeps before it where its root sinks and at its bend; the end link lies
    // over all of it
    private const float RootShare = 0.4f;
    private const float BendShare = 0.7f;
    // How far above the torso's top a chain's root starts to be pushed clear of it, in blocks
    private const float SinkHeight = 2.5f / 16f;
    // The length of an end link that is held clear, in blocks
    private const float EndLength = 5f / 16f;
    // The steepest a link is turned to get clear, as the sine of its angle
    private const float MaxReach = 0.95f;
    // The share of its root's angle an end link keeps, so the hair bends in two places
    private const float EndFollow = 0.3f;
    // How much more an end link swings than its root
    private const float EndSwing = 1.4f;

    // The swing (radians): streaming behind a runner, bouncing with each step, rising in a fall at FallSpeed (blocks/s), afloat
    // under water, and what a turn of the view leaves behind (a share of the arms' own lag)
    private const float RunLift = 0.3f;
    private const float StepLift = 0.07f;
    private const float FallLift = 0.8f;
    private const float FallSpeed = 16f;
    private const float SwimLift = 0.1f;
    private const float TurnShare = 0.45f;

    /// <summary>Whether <paramref name="part"/> is one of the hanging <see cref="Parts"/>.</summary>
    internal static bool Drives(string part) => Array.IndexOf(Parts, part) >= 0;

    /// <summary>The joint <paramref name="part"/> turns about, in model space: the origin its group must have in a style's file.</summary>
    internal static Vector3 PivotOf(string part)
    {
        var (chain, isEnd) = Find(part);
        return isEnd ? chain.Bend : chain.Root;
    }

    /// <summary>The matrix of <paramref name="part"/> in the torso's frame, for a head posed by <paramref name="head"/> in that
    /// frame about its own pivot <paramref name="headPivot"/> (model space).</summary>
    internal Matrix4x4 PartMatrix(string part, in Matrix4x4 head, Vector3 headPivot)
    {
        var (chain, isEnd) = Find(part);
        var root = Vector3.Transform(chain.Root - headPivot, head);
        // A bowed and turned head sinks the place a chain leaves it into the chest or the back: there it leaves from outside
        var sunk = MathUtils.Clamp01((head.Translation.Y + SinkHeight - root.Y) / SinkHeight);
        var chest = chain.Side < 0f ? model.TorsoShape.ChestDepth : 0f;
        root.Z = chain.Side * MathF.Max(root.Z * chain.Side, (Clear + chest * RootShare) * sunk);
        // The way the head's own down points, seen from the side: how far it carries the chain off the body
        var down = Vector3.TransformNormal(-Vector3.UnitY, head);
        var follow = MathF.Max(0f, MathF.Atan2(down.Z * chain.Side, -down.Y));
        var lift = Lift(chain.Side);
        var lag = chain.Side * model.SwayYaw * TurnShare;

        var rootAngle = MathF.Max(follow, Reach(root.Z * chain.Side, chain.RootLength, Clear + chest * BendShare)) + lift;
        var rootMatrix = Hang(rootAngle, lag, chain.Side, root);
        if (!isEnd) return rootMatrix;

        var bend = Vector3.Transform(chain.Bend - chain.Root, rootMatrix);
        var endAngle = MathF.Max(rootAngle * EndFollow, Reach(bend.Z * chain.Side, EndLength, Clear + chest)) + lift * EndSwing;
        return Hang(endAngle, lag * EndSwing, chain.Side, bend);
    }

    private static (Chain Chain, bool IsEnd) Find(string part)
    {
        var index = Array.IndexOf(Parts, part);
        return (Chains[index / 2], index % 2 == 1);
    }

    // The angle off straight down that brings the end of a link starting at distance out as far as clear
    private static float Reach(float distance, float length, float clear) =>
        MathF.Asin(Math.Clamp((clear - distance) / length, 0f, MaxReach));

    private static Matrix4x4 Hang(float angle, float lag, float side, Vector3 at) =>
        Matrix4x4.CreateRotationX(-side * angle) * Matrix4x4.CreateRotationZ(lag) * Matrix4x4.CreateTranslation(at);

    // How far the motion lifts a chain off the body; the wind of a run only lifts what trails behind
    private float Lift(float side)
    {
        var ground = 1f - model.SwimBlend;
        var run = side > 0f ? model.RunBlend * RunLift : 0f;
        var step = model.MoveBlend * StepLift * (1f + MathF.Sin(2f * model.WalkPhase));
        var fall = model.AirBlend * Math.Clamp(-model.AirVelocity / FallSpeed, 0f, 1f) * FallLift;
        return (run + step + fall) * ground + model.SwimBlend * SwimLift;
    }
}
