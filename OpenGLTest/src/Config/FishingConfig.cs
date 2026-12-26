namespace VoxelEngine.Config;

/// <summary>
/// Tuning for fishing (<c>Simulation/Fishing</c>): the rod's line, the cast, the lure, how a lure draws fish and how
/// they bite, and the reel minigame. Distances are blocks, speeds blocks per second; the minigame's bar runs from -1
/// (its left end) to +1 (its right end) with the marker starting at 0.
/// </summary>
public static class FishingConfig
{
    // --- The line (Player/Posing/FishingLine) ---
    // With nothing cast the hook hangs LineDangleBlocks under the rod's tip. A slack line sags LineSagPerBlock of its
    // length at its middle, at most LineMaxSagBlocks; a fish on the hook pulls it taut.
    public const float LineDangleBlocks = 0.45f;
    public const float LineSagPerBlock = 0.08f;
    public const float LineMaxSagBlocks = 1.2f;
    // Under a cast bobber the hook hangs LureLeaderBlocks down its leader
    public const float LureLeaderBlocks = 0.35f;

    // --- The cast (FishingCast) ---
    // Holding right-click winds the rod up over CastChargeSeconds; a release below CastMinCharge casts nothing. The lure
    // leaves at the rod's castSpeed times CastMinPower..1 by the charge squared (a quick flick drops it close), from
    // CastForwardBlocks in front of the eye and CastLiftBlocks above the aim.
    public const float CastChargeSeconds = 1.1f;
    public const float CastMinCharge = 0.12f;
    public const float CastMinPower = 0.25f;
    public const float CastForwardBlocks = 0.8f;
    public const float CastLift = 0.25f;

    // --- The lure (FishingLure) ---
    // It falls under LureGravityScale of the usual pull, floats on water with its middle LureFloatDepthBlocks under the
    // surface and rests on any solid it lands on. A bobber is light: the water kills its plunge at LureFloatDrag and it
    // bobs back up at LureBuoyancyStiffness per block under, at most LureRiseSpeed. Out further than MaxLineBlocks from its
    // angler, or longer than LureMaxSeconds out, it is reeled in by itself. A bitten lure dips LureBiteDipBlocks under.
    public const float LureGravityScale = 0.7f;
    public const float LureHalfExtent = 0.12f;
    public const float LureFloatDepthBlocks = 0.05f;
    public const float LureBiteDipBlocks = 0.18f;
    public const float LureWaterDrag = 3.5f;
    public const float LureFloatDrag = 12f;
    public const float LureBuoyancyStiffness = 12f;
    public const float LureRiseSpeed = 4f;
    public const float MaxLineBlocks = 30f;
    public const float LureMaxSeconds = 300f;

    // --- Attraction and the bite (FishingLure, FishingManager) ---
    // A lure that has floated LureSettleSeconds draws fish: every AttractIntervalSeconds the nearest calm fish within
    // LureRangeBlocks across (times the bait's range) and LureDepthBlocks up or down that no lure draws yet turns toward
    // it, swimming at LureApproachSpeedFactor of its cruise, up from the bed as well. Within BiteReachBlocks of the lure (across; BiteReachUpDownBlocks up or
    // down) a drawn fish bites with
    // BiteChancePerSecond (times the bait's bite) each second; a bitten lure is the one fish's alone. A fish that has
    // nosed about there for LureLoseInterestSeconds without biting (or taken as long to get there) swims off, shunning lures for LureShunSeconds. A drawn fish
    // noses LureNoseDepthBlocks under the lure; a hooked one thrashes in a loop HookedThrashBlocks wide about it at
    // HookedThrashHz.
    public const float LureSettleSeconds = 1.2f;
    public const float AttractIntervalSeconds = 1f;
    public const float LureRangeBlocks = 9f;
    public const float LureDepthBlocks = 24f;
    public const float LureApproachSpeedFactor = 0.8f;
    public const float BiteReachBlocks = 1.1f;
    public const float BiteChancePerSecond = 0.3f;
    public const float LureLoseInterestSeconds = 20f;
    public const float LureShunSeconds = 15f;
    public const float LureNoseDepthBlocks = 0.5f;
    public const float HookedThrashBlocks = 0.9f;
    public const float HookedThrashHz = 0.6f;
    public const float BiteReachUpDownBlocks = 1.5f;

    // --- The reel minigame (FishingMinigame) ---
    // The marker starts at 0. The fish pulls it toward one end with PullBase plus PullPerBlock per block of its body
    // height (bar units per second squared), turning its pull to a fresh random side every PullTurnMin..MaxSeconds.
    // Holding left-click pushes the marker left, right-click right, at PlayerPush; the marker's speed bleeds off at
    // MarkerDamping per second. The highlighted zone spans -ZoneHalfWidth..+ZoneHalfWidth. Inside it the catch fills
    // over CatchSeconds; outside it the outside timer runs and at OutsideLimitSeconds the fish gets away (inside, the
    // timer drains back at OutsideRecoverRate). Past either end of the bar the line snaps at once. Either loss spooks
    // the fish: it flees for FishAlarmSeconds-like SpookSeconds.
    public const float ZoneHalfWidth = 0.3f;
    public const float PullBase = 0.6f;
    public const float PullPerBlock = 1.6f;
    public const float PullTurnMinSeconds = 0.7f;
    public const float PullTurnMaxSeconds = 2.2f;
    public const float PlayerPush = 3.2f;
    public const float MarkerDamping = 2.2f;
    public const float CatchSeconds = 4f;
    public const float OutsideLimitSeconds = 2.5f;
    public const float OutsideRecoverRate = 0.5f;
    public const float SpookSeconds = 6f;

    // A finished game's bar stays up ResultShowSeconds, naming how it ended.
    public const float ResultShowSeconds = 1.6f;

    // --- The catch ---
    // A landed fish's loot leaves CatchLaunchLiftBlocks above the lure and flies to CatchAimBelowEyeBlocks under its
    // angler's eye in CatchFlightSeconds. While hooked, the fish tugs the lure toward itself at LureTugAccel.
    public const float CatchFlightSeconds = 0.8f;
    public const float CatchLaunchLiftBlocks = 0.5f;
    public const float CatchAimBelowEyeBlocks = 0.6f;
    public const float LureTugAccel = 6f;
}
