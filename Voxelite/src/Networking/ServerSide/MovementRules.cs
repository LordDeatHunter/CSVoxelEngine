using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.Player.Grapple;
using VoxelEngine.Player.Ledge;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The server's movement rubberband: judges the position one <see cref="NetMessage.PlayerState"/>
/// reports against the player's last accepted one, by the rules the client's own physics
/// (<see cref="PlayerPhysics"/>) moves the body under. The server never simulates a player's body;
/// it only refuses the positions that body could not have reached.
/// <list type="number">
/// <item>The speed clamp (<see cref="NetValidation.AcceptMove"/>) runs first and keeps its
/// converging behavior: a too-fast move is <see cref="MoveVerdict.Clamped"/>, never corrected, and
/// the rules below judge the clamped point.</item>
/// <item>Without the flight flag (flight is noclip), a move whose body would overlap a solid cell
/// (<see cref="BodyCollision.BodyCollides"/>, the client's collision rule) is
/// <see cref="MoveVerdict.Rejected"/>, unless the body already overlapped one where it was: a
/// player buried by a block written over it may always leave.</item>
/// <item>Without the flight flag, and only over a short state gap
/// (<see cref="NetworkConfig.NetMaxJudgedStateGapSeconds"/>), a climb faster than
/// <see cref="NetworkConfig.NetMaxRiseBlocksPerSecond"/> plus
/// <see cref="NetworkConfig.NetRiseSlackBlocks"/> is rejected, and so is a body that has
/// stayed airborne, out of water and not sinking for longer than
/// <see cref="NetworkConfig.NetHoverGraceSeconds"/> (<see cref="MovementState"/>).</item>
/// <item>Over the same short gaps, the airtime rise budget (<see cref="AirRiseBudget"/>): the
/// climb summed since the body was last supported may not pass one jump's apex per jump the player
/// has (the ground jump plus its gear's air jumps) plus <see cref="NetworkConfig.NetAirRiseSlackBlocks"/>,
/// so a second air hop is rejected, and so is every further rise until the body lands. A body
/// grounded, in water or on something it climbs (<see cref="PlayerBodyProbe.OnClimbable"/>: a vine, a rope) neither
/// hovers nor spends it and starts a fresh airtime; so does a descent turning into a rise with ground
/// within reach below the low state (<see cref="PlayerBodyProbe.GroundedWithin"/>: the landing
/// fell between two states). An airtime begun off a bounce block (<see cref="PlayerBodyProbe.BounceWithin"/>)
/// may climb a bounce's apex more, and a queued knockback lift (<see cref="MovementState.GrantLift"/>)
/// its own climb, for <see cref="NetworkConfig.NetLiftCreditSeconds"/>.</item>
/// <item>Without the flight flag, a body its status effects slow (<paramref name="slowFactor"/> of
/// <see cref="Judge"/> below 1) or a mire holds (<see cref="PlayerBodyProbe.MireAt"/>) may cover horizontally no more than its slowed pace allows
/// (<see cref="SlowedWithinBudget"/>); a move past it is <see cref="MoveVerdict.Clamped"/> to what is left, so a
/// client that ignores its own slowdown is held to it.</item>
/// </list>
/// A body whose cells are not loaded on the server (<see cref="PlayerBodyProbe.IsKnown"/>) is judged
/// by the speed clamp alone, since an unloaded cell would read as air. A rejected move leaves the
/// player where it was; the caller sends the client a <see cref="NetMessage.PlayerCorrection"/>
/// there. GL-free; main thread only, since it reads the live chunk map.
/// </summary>
public static class MovementRules
{
    // How much lower than the last state a body may report and still count as not sinking: the
    // states around a jump's apex, and float jitter, are not a descent
    private const float HoverSinkToleranceBlocks = 0.01f;

    /// <summary>How far one jump climbs: <see cref="PlayerPhysics.JumpSpeed"/> against its gravity.</summary>
    internal const float JumpApexBlocks = PlayerPhysics.JumpSpeed * PlayerPhysics.JumpSpeed / (2f * PlayerPhysics.Gravity);

    /// <summary>The highest bounce the rise cap lets through: a launch at <see cref="NetworkConfig.NetMaxRiseBlocksPerSecond"/>.</summary>
    internal const float BounceApexBlocks = NetworkConfig.NetMaxRiseBlocksPerSecond
        * NetworkConfig.NetMaxRiseBlocksPerSecond / (2f * PlayerPhysics.Gravity);

    /// <summary>
    /// Judges a move from the accepted eye <paramref name="from"/> to the reported eye
    /// <paramref name="to"/>, <paramref name="delta"/> server seconds after the previous state, by a
    /// player whose server-granted flight flag is <paramref name="flying"/>.
    /// <paramref name="accepted"/> is the eye the player stands at afterwards: <paramref name="to"/>
    /// when accepted, the clamped point when clamped, and <paramref name="from"/> when rejected.
    /// <paramref name="state"/> carries the hover time across calls.
    /// <paramref name="airJumps"/> is how many air jumps the player's worn gear
    /// grants per airtime (the cloud boots: 1), each widening the budget by one jump's climb.
    /// <paramref name="platforms"/> are the live mobs: a body one of them may be holding
    /// (<see cref="MobPlatforms.Supports"/>, a sky jellyfish's bell) stands, so it neither hovers nor spends
    /// its rise budget while the mob lifts it.
    /// <paramref name="slowFactor"/> is the player's status-effect move factor and <paramref name="gearFactor"/> its worn
    /// gear's; below 1 the first holds the body to its slowed pace.
    /// <paramref name="ledge"/> is the player's ledge claim (<see cref="ServerPlayer.LedgeClaimed"/>): a claimed body the
    /// cells hold on a ledge (<see cref="LedgeRules.HoldsBody"/>) is supported, so it neither hovers nor spends its rise
    /// budget while it hangs and pulls up, but a hold is no ground to jump from: the airtime that follows it has only the
    /// slack and the air jumps to rise by. Anywhere else the claim is worth nothing.
    /// <paramref name="grapple"/> is the anchor of the player's accepted grappling hook hold (<see cref="GrappleClaim"/>)
    /// and <paramref name="grappleReach"/> its hook's reach: a body within that reach of the anchor hangs on the rope, so
    /// neither the rise cap nor the hover check nor the airtime budget throws it back, and its airtime starts afresh.
    /// </summary>
    public static MoveVerdict Judge(Vector3 from, Vector3 to, double delta, bool flying, ChunkManager chunks,
        MovementState state, out Vector3 accepted, int airJumps = 0, IReadOnlyList<Mob>? platforms = null,
        float slowFactor = 1f, float gearFactor = 1f, bool ledge = false, Vector3? grapple = null, float grappleReach = 0f)
    {
        state.TickLiftCredit(delta);
        var verdict = NetValidation.AcceptMove(from, to, delta, NetworkConfig.NetMaxMoveBlocksPerSecond,
            out var bounded)
            ? MoveVerdict.Accepted
            : MoveVerdict.Clamped;
        accepted = bounded;

        // Flight is noclip and may climb and hover at will; a body over unloaded cells cannot be
        // judged at all. Neither counts toward a hover.
        if (flying || !PlayerBodyProbe.IsKnown(bounded, chunks))
        {
            state.AirborneStillSeconds = 0;
            state.ResetAirborne();
            state.SlowedBudgetBlocks = NetworkConfig.NetSlowedBurstBlocks;
            return verdict;
        }

        // A body in quicksand or deep mud keeps to the pace that leaves it, unless a rope pulls it
        if (grapple == null && PlayerBodyProbe.MireAt(from, chunks) is { } mire && PlayerBodyProbe.MireAt(bounded, chunks) != null)
            slowFactor = MathF.Min(slowFactor, 1f) * mire.Pace;
        if (!SlowedWithinBudget(from, ref bounded, delta, slowFactor, gearFactor, PlayerBodyProbe.InWater(bounded, chunks),
                state))
        {
            accepted = bounded;
            verdict = MoveVerdict.Clamped;
        }

        if (BodyCollision.BodyCollides(bounded, chunks) && !BodyCollision.BodyCollides(from, chunks))
        {
            accepted = from;
            return MoveVerdict.Rejected;
        }

        // After a lag spike the climb and the airborne time between two states say nothing
        if (delta > NetworkConfig.NetMaxJudgedStateGapSeconds)
        {
            state.AirborneStillSeconds = 0;
            state.ResetAirborne();
            return verdict;
        }

        // A body on a held hook's rope (within its reach of the anchor) is carried by it: the reel may pull it up faster
        // than any jump, and a hang is no hover
        var roped = grapple is { } anchor
                    && Vector3.Distance(GrappleRules.Hand(bounded), anchor) <= grappleReach + GrappleConfig.ServerReachSlackBlocks;
        if (!roped && bounded.Y - from.Y > NetworkConfig.NetMaxRiseBlocksPerSecond * (float)delta
            + NetworkConfig.NetRiseSlackBlocks)
        {
            accepted = from;
            return MoveVerdict.Rejected;
        }

        var standing = PlayerBodyProbe.Grounded(bounded, chunks)
                       || (platforms != null && MobPlatforms.Supports(platforms, bounded));
        var held = !standing && ledge && LedgeRules.HoldsBody(bounded, chunks);
        // On a vine or a rope the body climbs or hangs still for as long as it likes
        var climbing = !standing && PlayerBodyProbe.OnClimbable(bounded, chunks);
        var grounded = standing || held || roped || climbing;
        var inWater = PlayerBodyProbe.InWater(bounded, chunks);
        var hovering = !grounded && !inWater && bounded.Y >= from.Y - HoverSinkToleranceBlocks;
        state.AirborneStillSeconds = hovering ? state.AirborneStillSeconds + delta : 0;
        if (state.AirborneStillSeconds > NetworkConfig.NetHoverGraceSeconds)
        {
            state.AirborneStillSeconds = 0;
            accepted = from;
            return MoveVerdict.Rejected;
        }

        if (!RiseWithinBudget(from, bounded, grounded || inWater, airJumps, chunks, state))
        {
            accepted = from;
            return MoveVerdict.Rejected;
        }
        // A hold spends the ground jump, so a claim cannot chain unclimbable ledges up a wall a fresh jump at a time
        if (held && !inWater && !roped && !climbing) state.AirRiseBlocks = JumpApexBlocks;

        return verdict;
    }

    /// <summary>The horizontal pace a body slowed to <paramref name="slowFactor"/> may keep, in blocks a second: a
    /// sprint under its gear (<paramref name="gearFactor"/>) and the slowdown, plus the slack and, in water, a current's
    /// push.</summary>
    public static float SlowedPace(float slowFactor, float gearFactor, bool inWater = false) =>
        PlayerPhysics.BaseSpeed * PlayerPhysics.SprintMultiplier * MathF.Max(1f, gearFactor) * slowFactor
        + (inWater ? PlayerPhysics.FlowPushSpeed : 0f) + NetworkConfig.NetSlowedSlackBlocksPerSecond;

    /// <summary>
    /// The slowdown rule: a body not slowed keeps a full burst (<see cref="NetworkConfig.NetSlowedBurstBlocks"/>); a
    /// slowed one refills its <see cref="MovementState.SlowedBudgetBlocks"/> (the burst it saved, capped, plus
    /// <paramref name="delta"/> seconds of <see cref="SlowedPace"/>, so a lag gap's whole walk fits) and spends the
    /// horizontal distance of each move from it. A move past the budget is cut back horizontally to what is left
    /// (<paramref name="to"/> is moved) and false is returned.
    /// </summary>
    public static bool SlowedWithinBudget(Vector3 from, ref Vector3 to, double delta, float slowFactor, float gearFactor,
        bool inWater, MovementState state)
    {
        if (slowFactor >= 1f)
        {
            state.SlowedBudgetBlocks = NetworkConfig.NetSlowedBurstBlocks;
            return true;
        }

        var budget = MathF.Min(state.SlowedBudgetBlocks, NetworkConfig.NetSlowedBurstBlocks)
                     + SlowedPace(slowFactor, gearFactor, inWater) * MathF.Max((float)delta, 0f);
        var horizontal = new Vector2(to.X - from.X, to.Z - from.Z);
        var distance = horizontal.Length();
        if (distance <= budget)
        {
            state.SlowedBudgetBlocks = budget - distance;
            return true;
        }

        var kept = horizontal * (budget / distance);
        to = new Vector3(from.X + kept.X, to.Y, from.Z + kept.Y);
        state.SlowedBudgetBlocks = 0f;
        return false;
    }

    /// <summary>
    /// How far one airtime may climb, summed over its upward steps: one jump's apex per jump the
    /// player has (the ground jump plus <paramref name="airJumps"/>), the slack, and the credits
    /// <paramref name="state"/> holds (an airtime begun off a bounce block, a queued knockback lift).
    /// </summary>
    public static float AirRiseBudget(int airJumps, MovementState state) =>
        JumpApexBlocks * state.JumpApexScale * (1 + Math.Max(0, airJumps)) + NetworkConfig.NetAirRiseSlackBlocks
        + (state.BounceCredit ? BounceApexBlocks : 0f)
        + (state.LiftCreditSeconds > 0 ? state.LiftCreditBlocks : 0f);

    // The airtime rise budget: sums the climb since the body was last supported and refuses the step
    // that would take it past AirRiseBudget. The sum is kept on a refusal, so every further rise in
    // the same airtime is refused too until the body lands.
    private static bool RiseWithinBudget(Vector3 from, Vector3 to, bool supported, int airJumps,
        ChunkManager chunks, MovementState state)
    {
        if (supported)
        {
            state.Support(to);
            return true;
        }

        var step = to.Y - from.Y;
        if (step <= 0f)
        {
            if (step < 0f) state.LastDescentBlocks = -step;
            return true;
        }

        // The takeoff: an airtime begun off a bounce block may fling the body past a jump
        if (state.LastSupportEye is { } support)
        {
            state.BounceCredit = PlayerBodyProbe.BounceWithin(support, NetworkConfig.NetGroundProbeBlocks, chunks);
            state.LastSupportEye = null;
        }

        // A descent turning into a rise with ground within reach below the low state: the body
        // touched down between two states (a bunny hop, a bounce), so a fresh airtime starts
        if (state.LastDescentBlocks > 0f)
        {
            var reach = MathF.Max(state.LastDescentBlocks, step);
            if (PlayerBodyProbe.GroundedWithin(from, reach, chunks))
            {
                state.AirRiseBlocks = 0f;
                state.BounceCredit = PlayerBodyProbe.BounceWithin(from, reach + NetworkConfig.NetGroundProbeBlocks, chunks);
            }
            state.LastDescentBlocks = 0f;
        }

        if (state.AirRiseBlocks + step > AirRiseBudget(airJumps, state)) return false;
        state.AirRiseBlocks += step;
        return true;
    }
}
