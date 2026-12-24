using System;
using System.Numerics;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// A grappling hook's rope as the body shows it: while the hook is out the left fist reaches along the rope toward it
/// (put on <see cref="HandTarget"/> by a two-bone solve in <c>BodyPartMatrices</c>), blending in and out over
/// <see cref="BlendRate"/>, so the right hand keeps whatever it holds. The local player, a remote one and DevStudio drive
/// it alike (<see cref="PlayerModel.SetGrapple"/>). GL-free.
/// </summary>
internal sealed class GrapplePose
{
    /// <summary>How fast the reach blends in and out, a share a second.</summary>
    internal const float BlendRate = 8f;

    // How much of the arm's length the reach stretches it to: almost straight, never locked
    private const float ReachShare = 0.92f;

    private bool _reaching;

    /// <summary>How far the arm is on the rope, 0 (hanging) to 1 (reaching along it).</summary>
    internal float Weight { get; private set; }

    /// <summary>The hook the arm reaches toward, in the world.</summary>
    internal Vector3 Target { get; private set; }

    /// <summary>Sets whether the hook is out and where it is; once it is in, the arm comes down toward the last target.</summary>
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
