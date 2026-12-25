namespace VoxelEngine.Config;

/// <summary>
/// Grappling hook tuning (<see cref="VoxelEngine.Player.Grapple.GrappleHook"/>, <see cref="VoxelEngine.Player.Grapple.GrappleSwing"/>):
/// the hook's flight, the tap-or-hold read of [R], the rope's reel and let-out, the swing's integration and the server's
/// checks. A hook's reach and top reel speed are its item's (<see cref="VoxelEngine.Items.GrappleProfile"/>).
/// </summary>
public static class GrappleConfig
{
    /// <summary>How fast the thrown hook flies, in blocks a second: fast, but its flight is still seen.</summary>
    public const float FlightSpeed = 55f;

    /// <summary>How fast a hook that missed, or was let go, winds back to the hand.</summary>
    public const float ReturnSpeed = 70f;

    /// <summary>How long a press of [R] while the hook holds may last and still be a tap (which lets go); held any longer
    /// it reels in (or, crouched, lets rope out) and never lets go.</summary>
    public const float TapSeconds = 0.2f;

    /// <summary>Seconds after a throw before the next one: what the server allows, and the client keeps to.</summary>
    public const float CooldownSeconds = 0.3f;

    /// <summary>Seconds after a throw that struck a mob before the next one: a striking hook is no fast weapon.</summary>
    public const float StrikeRestSeconds = 0.8f;

    /// <summary>Half the edge of the box a striking hook's tip meets a mob with.</summary>
    public const float TipHalfExtent = 0.2f;

    /// <summary>That half edge as the server checks a client's strike: the mob may have moved since the client saw it hit.</summary>
    public const float ServerTipHalfExtent = 0.4f;

    /// <summary>The step a striking hook's path is searched for a mob at.</summary>
    public const float StrikeProbeBlocks = 0.3f;

    /// <summary>The shove a striking hook gives a mob, away from its thrower.</summary>
    public const float StrikeShoveSpeed = 2f;

    /// <summary>How far below the eye the rope is tied to the body (the hand it was thrown from).</summary>
    public const float HandDropBlocks = 0.5f;

    /// <summary>The shortest the reel winds the rope: the hand stops this short of the hook.</summary>
    public const float MinRopeBlocks = 1.4f;

    /// <summary>How fast the reel speeds up toward the hook's top speed, in blocks a second per second.</summary>
    public const float ReelAcceleration = 30f;

    /// <summary>How fast crouch + [R] lets rope out, in blocks a second.</summary>
    public const float ExtendSpeed = 7f;

    /// <summary>The push WASD gives a hanging body, in blocks a second per second: enough to pump a swing up over a few
    /// passes, never enough to climb on its own.</summary>
    public const float SwingPushAcceleration = 6f;

    /// <summary>The air's drag on a hanging body, a share of its speed a second: a swing dies down over half a minute
    /// rather than going on forever.</summary>
    public const float SwingDrag = 0.06f;

    /// <summary>The fixed step the swing is integrated at, so it is the same at every frame rate.</summary>
    public const float SubstepSeconds = 1f / 240f;

    /// <summary>The upward speed a jump off the rope adds to the body's own: a small hop, never a brake.</summary>
    public const float ReleaseHopSpeed = 3f;

    /// <summary>How long terrain may cut the straight line from the hand to the hook before the hook pulls loose.</summary>
    public const float BlockedReleaseSeconds = 0.5f;

    /// <summary>How deep into the cell it struck the hook's point sits, so the anchor names that cell.</summary>
    public const float BiteDepthBlocks = 0.02f;

    /// <summary>The step the flying hook samples the cells along its path at.</summary>
    public const float FlightProbeBlocks = 0.1f;

    /// <summary>How far from a remote thrower's hand its listed flying hook is flown on between broadcasts at most.</summary>
    public const float MaxDrawnFlightBlocks = 64f;

    /// <summary>The slack the server allows past a hook's reach when it judges a report: the client's hand and eye
    /// move between two states.</summary>
    public const float ServerReachSlackBlocks = 3f;
}
