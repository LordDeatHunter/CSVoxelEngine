using System;
using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// What <see cref="MovementRules"/> remembers about one connected player between its states (held
/// on <see cref="ServerPlayer.Movement"/>). GL-free; main thread only, like the rest of the
/// server's player state.
/// </summary>
public sealed class MovementState
{
    /// <summary>
    /// Server seconds the player has spent airborne, out of water and not sinking, over its last
    /// consecutive judged states; anything that lands, swims, falls, flies or lags resets it. Past
    /// <see cref="NetworkConfig.NetHoverGraceSeconds"/> the player is hovering.
    /// </summary>
    public double AirborneStillSeconds { get; set; }

    /// <summary>
    /// Upward distance summed over the positive steps since the body was last supported (grounded
    /// or in water): what one airtime has climbed, judged against
    /// <see cref="MovementRules.AirRiseBudget"/>.
    /// </summary>
    public float AirRiseBlocks { get; set; }

    /// <summary>How far the previous judged step descended; 0 after a rise.</summary>
    public float LastDescentBlocks { get; set; }

    /// <summary>
    /// Where the body last stood supported. It is checked once, at the first rise after it, for a
    /// bounce block (the takeoff), then cleared.
    /// </summary>
    public Vector3? LastSupportEye { get; set; }

    /// <summary>This airtime began off a bounce block, which may fling the body higher than a jump.</summary>
    public bool BounceCredit { get; set; }

    /// <summary>
    /// Extra climb a queued knockback lift allows the current airtime
    /// (<see cref="GrantLift"/>), while <see cref="LiftCreditSeconds"/> runs.
    /// </summary>
    public float LiftCreditBlocks { get; set; }

    /// <summary>Server seconds the lift credit still holds; 0 means none.</summary>
    public double LiftCreditSeconds { get; set; }

    /// <summary>The body stands supported at <paramref name="eye"/>: a fresh airtime starts from here.</summary>
    public void Support(Vector3 eye)
    {
        AirRiseBlocks = 0f;
        LastDescentBlocks = 0f;
        BounceCredit = false;
        LastSupportEye = eye;
        // The next state notes the effects again before it is judged (NoteJumpApexScale)
        JumpApexScale = 1f;
    }

    /// <summary>How much higher than a plain jump this player's jumps climb right now: its status effects' and worn
    /// gear's jump factor squared over the gravity factor (a self cast's light step, spring boots), never below 1. Kept at the highest seen
    /// until the airtime ends, so a ward that runs out mid-jump does not throw the body back.</summary>
    public float JumpApexScale { get; private set; } = 1f;

    /// <summary>Notes the jump apex scale the player's effects and gear give now (see <see cref="JumpApexScale"/>).</summary>
    public void NoteJumpApexScale(float jumpFactor, float gravityFactor) =>
        JumpApexScale = MathF.Max(JumpApexScale, MathF.Max(1f, jumpFactor * jumpFactor / MathF.Max(0.05f, gravityFactor)));

    /// <summary>Forgets the current airtime (flight, an unknown body, a lag gap, a teleport).</summary>
    public void ResetAirborne()
    {
        JumpApexScale = 1f;
        AirRiseBlocks = 0f;
        LastDescentBlocks = 0f;
        BounceCredit = false;
        LastSupportEye = null;
    }

    /// <summary>
    /// A mob hit or blast queued a lift of <paramref name="lift"/> blocks/s: the climb it gives
    /// (<c>lift^2 / 2g</c>) widens the airtime budget for <see cref="NetworkConfig.NetLiftCreditSeconds"/>.
    /// </summary>
    public void GrantLift(float lift)
    {
        LiftCreditBlocks = MathF.Max(LiftCreditSeconds > 0 ? LiftCreditBlocks : 0f,
            lift * lift / (2f * PlayerPhysics.Gravity));
        LiftCreditSeconds = NetworkConfig.NetLiftCreditSeconds;
    }

    /// <summary>
    /// The horizontal distance a slowed body may still cover at once (<see cref="MovementRules.SlowedWithinBudget"/>):
    /// refilled at the slowed pace, saved up to <see cref="NetworkConfig.NetSlowedBurstBlocks"/>.
    /// </summary>
    public float SlowedBudgetBlocks { get; set; } = NetworkConfig.NetSlowedBurstBlocks;

    /// <summary>A mob hit or blast queued a shove of <paramref name="speed"/> blocks/s: a slowed body may be thrown
    /// that much further (<see cref="NetworkConfig.NetKnockbackBurstSeconds"/> of the speed).</summary>
    public void GrantShove(float speed) =>
        SlowedBudgetBlocks += MathF.Max(0f, speed) * NetworkConfig.NetKnockbackBurstSeconds;

    /// <summary>Counts the lift credit down by <paramref name="delta"/> server seconds, clearing it at 0.</summary>
    public void TickLiftCredit(double delta)
    {
        if (LiftCreditSeconds <= 0) return;
        LiftCreditSeconds -= delta;
        if (LiftCreditSeconds > 0) return;
        LiftCreditSeconds = 0;
        LiftCreditBlocks = 0f;
    }

    /// <summary>Forgets everything: a teleport puts the body somewhere new.</summary>
    public void Reset()
    {
        ResetAirborne();
        AirborneStillSeconds = 0;
        LiftCreditBlocks = 0f;
        LiftCreditSeconds = 0;
        SlowedBudgetBlocks = NetworkConfig.NetSlowedBurstBlocks;
    }
}
