using System;
using System.Numerics;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// An arm reaching toward a point in the world, put on <see cref="HandTarget"/> by a two-bone solve in
/// <c>BodyPartMatrices</c> and blending in and out over <see cref="BlendRate"/>: the left fist along a grappling hook's
/// rope (<see cref="PlayerModel.SetGrapple"/>, so the right hand keeps whatever it holds) and the right fist holding a
/// sap extractor against a tap hole (<see cref="PlayerModel.SetTap"/>). The local player, a remote one and DevStudio
/// drive it alike. GL-free.
/// </summary>
internal sealed class ReachPose
{
    /// <summary>How fast the reach blends in and out, a share a second.</summary>
    internal const float BlendRate = 8f;

    // How much of the arm's length the reach stretches it to: almost straight, never locked
    private const float ReachShare = 0.92f;

    private bool _reaching;

    /// <summary>How far the arm is reaching, 0 (hanging) to 1 (reaching out to the target).</summary>
    internal float Weight { get; private set; }

    /// <summary>The point the arm reaches toward, in the world.</summary>
    internal Vector3 Target { get; private set; }

    /// <summary>Sets whether the arm reaches and toward where; once it stops, the arm comes down from the last target.</summary>
    internal void Set(bool reaching, Vector3 target)
    {
        _reaching = reaching;
        if (reaching) Target = target;
    }

    /// <summary>Moves the blend toward the reach.</summary>
    internal void Update(float deltaTime) =>
        Weight = MathUtils.Clamp01(Weight + (_reaching ? 1f : -1f) * BlendRate * deltaTime);

    /// <summary>Where the reaching fist goes from a shoulder at <paramref name="shoulder"/> (world) for an arm of
    /// <paramref name="armLength"/>: along the line to <paramref name="target"/>, the arm nearly straight.</summary>
    internal static Vector3 HandTarget(Vector3 shoulder, Vector3 target, float armLength)
    {
        var toward = target - shoulder;
        var distance = toward.Length();
        var reach = armLength * ReachShare;
        if (distance < 1e-5f) return shoulder + new Vector3(0f, reach, 0f);
        return shoulder + toward * (MathF.Min(distance, reach) / distance);
    }
}
