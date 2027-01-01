using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Grapple;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The server's view of one player's grappling hook: what its client reports (<see cref="GrappleLook"/>), judged before
/// the move of the same state. A report needs a hook worn in the grapple slot; a fresh throw needs the cooldown to have
/// run (half of <see cref="GrappleConfig.CooldownSeconds"/>, for the link's jitter); a hold needs its anchor in a cell a
/// hook bites, within the hook's reach of the accepted eye (<see cref="GrappleRules.HoldAllowed"/>). A refused report
/// leaves no hook and is answered with <see cref="NetMessage.GrappleRefused"/>. The accepted hold is what keeps the
/// movement rules from throwing a hanging body back (<see cref="MovementRules.Judge"/>) and what holds its fall; letting
/// go grants the swing's fling a rise credit. Main thread only.
/// </summary>
public sealed class GrappleClaim
{
    private double _lastThrowAt = double.NegativeInfinity;
    private double _lastStrikeAt = double.NegativeInfinity;

    /// <summary>The hook as the server accepted it, which the others are shown.</summary>
    public GrappleLook Look { get; private set; } = GrappleLook.None;

    /// <summary>The anchor of an accepted hold, or null.</summary>
    public Vector3? Anchor => Look.State == GrappleState.Attached ? Look.Point : null;

    /// <summary>
    /// Judges a report made at server time <paramref name="now"/> by a body whose accepted eye is <paramref name="eye"/>
    /// and that wears <paramref name="hook"/> (null for none). Returns false when it is refused (the look is then none).
    /// <paramref name="released"/> is set when an accepted hold has just ended.
    /// </summary>
    public bool Judge(GrappleLook reported, double now, Vector3 eye, GrappleProfile? hook, ChunkManager chunks,
        out bool released)
    {
        var before = Look;
        var accepted = Allowed(reported, before, now, eye, hook, chunks);
        Look = accepted ? reported : GrappleLook.None;
        released = before.State == GrappleState.Attached && Look.State != GrappleState.Attached;
        return accepted;
    }

    /// <summary>Whether a striking hook may deal another blow at server time <paramref name="now"/>: one every
    /// <see cref="GrappleConfig.StrikeRestSeconds"/>, less the link's jitter. A blow that may land is recorded.</summary>
    public bool TryStrike(double now)
    {
        if (now - _lastStrikeAt + NetworkConfig.NetAttackSlackSeconds < GrappleConfig.StrikeRestSeconds) return false;
        _lastStrikeAt = now;
        return true;
    }

    /// <summary>Forgets the hook (a death, a teleport, a mount): the next report starts afresh.</summary>
    public void Clear() => Look = GrappleLook.None;

    private bool Allowed(GrappleLook reported, GrappleLook before, double now, Vector3 eye, GrappleProfile? hook,
        ChunkManager chunks)
    {
        if (!reported.IsOut) return true;
        if (hook == null) return false;
        // A hook that leaves the belt, flying or already holding, is a throw
        var thrown = before.State is GrappleState.Idle or GrappleState.Returning
                     && reported.State is GrappleState.Flying or GrappleState.Attached;
        if (thrown)
        {
            if (now - _lastThrowAt < GrappleConfig.CooldownSeconds * 0.5) return false;
            _lastThrowAt = now;
        }
        return reported.State switch
        {
            GrappleState.Attached => GrappleRules.HoldAllowed(hook.Reach, eye, reported.Point, chunks)
                                     && reported.RopeLength <= hook.Reach + GrappleConfig.ServerReachSlackBlocks,
            GrappleState.Flying => Vector3.Distance(GrappleRules.Hand(eye), reported.Point)
                                   <= hook.Reach + GrappleConfig.ServerReachSlackBlocks,
            _ => true,
        };
    }

    /// <summary>The rise a body let go of a rope may still make: up to the hook's reach over where it hung, so a swing's
    /// fling is never taken for a hover or a second jump (<see cref="MovementState.GrantLift"/> takes it as a speed).</summary>
    public static float ReleaseLift(GrappleProfile? hook) =>
        MathF.Sqrt(2f * PlayerPhysics.Gravity * ((hook?.Reach ?? 0f) + MovementRules.JumpApexBlocks));
}
