using System.Numerics;

namespace VoxelEngine.Player.Grapple;

/// <summary>
/// What a player's grappling hook shows, as the wire carries it from a thrower to the server and on to everyone else:
/// where the hook is (<paramref name="State"/>), its point (<paramref name="Point"/>: the flying hook's place, or the
/// anchor it holds) and the rope's length while it holds (<paramref name="RopeLength"/>, which says how slack the
/// drawn rope hangs). <see cref="None"/> for a hook on the belt.
/// </summary>
public readonly record struct GrappleLook(GrappleState State, Vector3 Point, float RopeLength)
{
    /// <summary>No hook out.</summary>
    public static readonly GrappleLook None = new(GrappleState.Idle, Vector3.Zero, 0f);

    /// <summary>Whether a hook is out: flying, holding or winding back.</summary>
    public bool IsOut => State != GrappleState.Idle;

    /// <summary>What <paramref name="hook"/> shows.</summary>
    public static GrappleLook Of(GrappleHook hook) =>
        hook.State == GrappleState.Idle ? None : new GrappleLook(hook.State, hook.Tip, hook.RopeLength);
}
