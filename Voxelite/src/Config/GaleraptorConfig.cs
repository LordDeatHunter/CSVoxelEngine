namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the galeraptor (<c>Galeraptor</c>, <c>RaptorAttacks</c>), the sky islands' dueling flyer: its body and
/// flight, the raking swoop and the opening a miss gives, the feather volley, the wing gust, the boulder drop, how two
/// take turns and how it changes below a third of its health. Speeds are blocks per second, lengths blocks. No attack
/// carries any lift: nothing a galeraptor does raises a player off the ground.
/// </summary>
public static class GaleraptorConfig
{
    // It notices a target only within NoticeRadiusBlocks (shorter than the shared notice range: in the open sky
    // nothing blocks its view).
    public const float NoticeRadiusBlocks = 12f;
    public const float Height = 0.9f;
    public const float HalfExtent = 0.45f;

    // Flight (FlightTuning): it holds HoverMin..MaxBlocks over its target's eye.
    public const float CruiseSpeed = 6f;
    public const float VerticalSpeed = 5f;
    public const float Acceleration = 5f;
    public const float HoverMinBlocks = 3f;
    public const float HoverMaxBlocks = 4.5f;
    public const float MinClearanceBlocks = 0.5f;
    public const float BobBlocks = 0.25f;
    public const float BobHz = 0.6f;
    // How hard a player shoves a galeraptor sitting on the ground (an opening); in the air never
    public const float ShoveSpeed = 1.5f;

    // Between attacks it circles its target at StandoffBlocks across, OrbitRadiansPerSecond round it; one waiting for
    // the other's turn keeps WaitingStandoffBlocks off and WaitingLiftBlocks higher, out of the way.
    public const float StandoffBlocks = 6.5f;
    public const float OrbitRadiansPerSecond = 0.55f;
    public const float WaitingStandoffBlocks = 9f;
    public const float WaitingLiftBlocks = 2f;

    // Its attacks come one at a time: a fresh one waits FirstAttackDelaySeconds, and after each attack it rests
    // RestSeconds (after a swoop that landed, RestAfterHitSeconds) before the next. A swoop follows every other
    // attack, so it is never long out of a blade's reach.
    public const float FirstAttackDelaySeconds = 2.2f;
    public const float RestSeconds = 1.3f;
    public const float RestAfterHitSeconds = 1.8f;

    // Below EnrageHealthShare of its pool it is enraged: it flies and swoops EnrageSpeedFactor as fast, rests
    // EnrageRestFactor as long, sits out an opening EnrageOpeningFactor as long and throws VolleyFeathersEnraged
    // feathers. Its tells play as authored; a calm one's are stretched CalmTellStretch times longer.
    public const float EnrageHealthShare = 1f / 3f;
    public const float EnrageSpeedFactor = 1.25f;
    public const float EnrageRestFactor = 0.6f;
    public const float EnrageOpeningFactor = 0.8f;
    public const float CalmTellStretch = 1.4f;

    // The raking swoop. After its tell (the dive clip up to its "lock" event) the line is fixed for
    // SwoopLockSeconds (SwoopLockEnragedSeconds enraged), its wings folded, and then flown at SwoopSpeed whatever
    // the target does: down to where the chest was, then SwoopTailMin..MaxBlocks further along to the ground. A chest
    // within RakeReach of its body on the way is raked once for RakeDamage (RakeDamagePerTier more per zone tier).
    public const float SwoopLockSeconds = 0.45f;
    public const float SwoopLockEnragedSeconds = 0.34f;
    public const float SwoopSpeed = 15f;
    public const float SwoopTailMinBlocks = 1.6f;
    public const float SwoopTailMaxBlocks = 3f;
    public const float SwoopTailStepBlocks = 0.4f;
    // A landing spot wants ground within SwoopLandingReachBlocks under the line's low point, and still ground
    // SwoopEdgeMarginBlocks further along, so the skid ends on the island
    public const float SwoopLandingReachBlocks = 2.5f;
    public const float SwoopEdgeMarginBlocks = 0.8f;
    public const float RakeReach = 1.45f;
    public const int RakeDamage = 76;
    public const int RakeDamagePerTier = 3;
    public const float RakeKnockbackSpeed = 5f;

    // The opening. A swoop that touched nobody skids to a stop (SkidSpeed left of its rush) and sits on the ground
    // for OpeningSeconds; one that was blocked, parried or flew into a wall drops stunned for StunSeconds. With no
    // ground within GroundedProbeBlocks under it, it hangs winded in the air where it stopped instead. Then it takes
    // off (the takeoff clip) and rests.
    public const float OpeningSeconds = 2.4f;
    public const float StunSeconds = 3.2f;
    public const float SkidSpeed = 3.5f;
    public const float GroundedProbeBlocks = 6f;

    // The feather volley, thrown at a target VolleyMinRange..MaxRangeBlocks off across with a clear line, at most
    // every VolleyCooldownSeconds: at the volley clip's "release" event VolleyFeathers feathers fan out
    // VolleySpreadDegrees apart, flying at VolleySpeed under VolleyGravityScale of the throw gravity for
    // VolleyLifeSeconds, each dealing VolleyDamage to the first target it touches. A block stops a feather.
    public const float VolleyMinRangeBlocks = 4.5f;
    public const float VolleyMaxRangeBlocks = 16f;
    public const float VolleyCooldownSeconds = 9f;
    public const float VolleyChance = 0.4f;
    public const int VolleyFeathers = 3;
    public const int VolleyFeathersEnraged = 5;
    public const float VolleySpreadDegrees = 11f;
    public const float VolleySpeed = 13f;
    public const float VolleyGravityScale = 0.04f;
    public const float VolleyLifeSeconds = 2.2f;
    public const int VolleyDamage = 72;
    public const float VolleyKnockbackSpeed = 2f;

    // The wing gust, against a target within GustTriggerBlocks across, at most every GustCooldownSeconds (and with
    // GustChance when one is still close as it takes off): it drops to GustHoverBlocks over the target's feet and at
    // the gust clip's "blow" event pushes everyone in the cone it aimed (GustRangeBlocks long, GustHalfAngleDegrees to
    // either side, feet within GustHeightBlocks of its own) up to GustPushBlocks along the ground, never further than
    // GustPush finds safe ground for, and not at all a target another gust pushed within GustStackSeconds.
    public const float GustTriggerBlocks = 3.6f;
    public const float GustCooldownSeconds = 7f;
    public const float GustChance = 0.5f;
    public const float GustHoverBlocks = 1.1f;
    public const float GustRangeBlocks = 5.5f;
    public const float GustHalfAngleDegrees = 40f;
    public const float GustHeightBlocks = 3f;
    public const float GustPushBlocks = 3f;
    public const int GustDamage = 0;
    public const float GustStackSeconds = 2.5f;
    // The push stops GustEdgeMarginBlocks short of the first column with no ground within GustLedgeDropBlocks under
    // the feet, probed every GustProbeStepBlocks
    public const float GustEdgeMarginBlocks = 1f;
    public const float GustLedgeDropBlocks = 1.5f;
    public const float GustProbeStepBlocks = 0.25f;

    // The boulder drop, at most every BoulderCooldownSeconds with BoulderChance: it fetches a rock from the ground
    // within BoulderFetchRadiusBlocks (giving up after BoulderFetchMaxSeconds), carries it at BoulderCarrySpeedFactor
    // of its flight to BoulderDropHeightBlocks over its target (giving up after BoulderCarryMaxSeconds), fixes the
    // spot under the target for BoulderAimSeconds and lets go. Where the rock comes down everyone within
    // BoulderRadius (feet within BoulderHeightBlocks) takes BoulderDamage and a short shove. While it aims, the rock
    // sheds BoulderCrumbCount crumbs every BoulderCrumbSeconds onto that spot (RaptorEffects), its tell on the ground,
    // seen within BoulderCrumbRangeBlocks.
    public const float BoulderCooldownSeconds = 22f;
    public const float BoulderChance = 0.3f;
    public const float BoulderFetchRadiusBlocks = 7f;
    public const float BoulderFetchMaxSeconds = 4f;
    public const float BoulderGrabSeconds = 0.35f;
    public const float BoulderCarrySpeedFactor = 0.85f;
    public const float BoulderCarryMaxSeconds = 6f;
    public const float BoulderDropHeightBlocks = 6.5f;
    public const float BoulderOverTargetBlocks = 1.2f;
    public const float BoulderAimSeconds = 0.9f;
    public const float BoulderRadius = 2.2f;
    public const float BoulderHeightBlocks = 2.5f;
    public const int BoulderDamage = 96;
    public const float BoulderKnockbackSpeed = 4f;
    public const float BoulderHalfExtent = 0.5f;
    public const float BoulderCrumbSeconds = 0.07f;
    public const int BoulderCrumbCount = 3;
    public const float BoulderCrumbSpeed = 0.9f;
    public const float BoulderCrumbSize = 0.13f;
    public const float BoulderCrumbRangeBlocks = 48f;
    // How far under its center the rock hangs in the talons, and how long one may fall before it is dropped unlanded
    public const float BoulderHangBlocks = 1.05f;
    public const float BoulderFallMaxSeconds = 4f;
}
