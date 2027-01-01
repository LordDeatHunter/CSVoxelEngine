namespace VoxelEngine.Config;

/// <summary>
/// Tuning of tamed animals and mounts (<c>Entities/Taming</c>, <c>Player/Riding</c>). Which food tames a kind, its
/// chance and how fast a mount goes are the entity files' (<c>tame</c>, <c>mount</c>); these are the shared rules.
/// </summary>
public static class TamingConfig
{
    // --- Feeding ---
    /// <summary>Health a tamed animal mends from one of its foods.</summary>
    public const int FeedMendHp = 6;

    /// <summary>Seconds a fed wild animal stays calm (a dragonfly does not bite the hand that fed it).</summary>
    public const float FedCalmSeconds = 8f;

    /// <summary>Seconds a hurt wild animal ignores the food it is shown (a lure stops working on a dragonfly that was hit).</summary>
    public const float ProvokedSeconds = 45f;

    /// <summary>How far in front of a player's eye a lured flyer holds itself, in blocks.</summary>
    public const float LureHoldBlocks = 2.6f;

    /// <summary>From how far off a wild animal minds its food in a player's hand, in blocks.</summary>
    public const float LureRangeBlocks = 10f;

    /// <summary>How far from the holder a lured walker stops, past its own half width, in blocks (the camera's reach to feed
    /// it is longer).</summary>
    public const float LureStopBlocks = 1.6f;

    /// <summary>How much further off the holder may step before a walker waiting before them comes after them, in blocks.</summary>
    public const float LureSlackBlocks = 0.6f;

    // --- Trust in a player who holds out food (FoodTrust) ---
    /// <summary>Seconds a wild animal shown its food stands and watches before it comes for it.</summary>
    public const float WarySeconds = 4f;

    /// <summary>A wary animal is spooked by somebody closing in faster than this, in blocks a second: between a sneak (3.2)
    /// and a walk (8).</summary>
    public const float SpookClosingSpeed = 4.5f;

    /// <summary>From how near closing in too fast spooks it, in blocks (horizontally); further off nobody is too fast.</summary>
    public const float SpookRangeBlocks = 7f;

    /// <summary>Seconds of closing in too fast it takes: a step too many is forgiven.</summary>
    public const float SpookReactSeconds = 0.35f;

    /// <summary>How far off whoever spooked it must be for it to stop running, in blocks (horizontally).</summary>
    public const float SpookSafeBlocks = 12f;

    /// <summary>Seconds they must stay that far off before it is plainly wild again.</summary>
    public const float SpookCalmSeconds = 2f;

    /// <summary>The longest it stays spooked, in seconds, for one that cannot get away (a pen).</summary>
    public const float SpookMostSeconds = 12f;

    /// <summary>Seconds the food may be out of sight (put away, out of range) before a wary or hungry animal forgets it.</summary>
    public const float FoodGraceSeconds = 1.5f;

    /// <summary>Seconds between two pleas of an animal waiting before the food, at least and at most.</summary>
    public const float PleadMinSeconds = 2.5f;

    /// <inheritdoc cref="PleadMinSeconds" />
    public const float PleadMaxSeconds = 4.5f;

    /// <summary>Seconds it takes to get into its begging pose, for a kind that has one.</summary>
    public const float PleadSettleSeconds = 0.35f;

    /// <summary>How far a flyer waiting before the food dips and rises, in blocks, and how often a second.</summary>
    public const float PleadBobBlocks = 0.22f;

    /// <inheritdoc cref="PleadBobBlocks" />
    public const float PleadBobHz = 0.7f;

    // --- Staying ---
    /// <summary>An animal settled where it stays gets up once something moves it faster than this, in blocks per second (a
    /// nudge does not).</summary>
    public const float StayRiseSpeed = 1f;

    // --- Following ---
    /// <summary>A following animal sets off after its owner once it is this far away, in blocks (horizontally).</summary>
    public const float FollowStartBlocks = 6f;

    /// <summary>It stops this close to its owner, in blocks.</summary>
    public const float FollowStopBlocks = 3f;

    /// <summary>A follower this far behind runs, until it is back within <see cref="FollowStartBlocks"/>, in blocks.</summary>
    public const float FollowRunBlocks = 10f;

    /// <summary>
    /// A tamed animal left out of every player's play is set aside with its save data instead of fading out; it comes
    /// back once its chunk is loaded and a player stands within this many blocks of it. Under the wildlife despawn
    /// radius, so a restored one is never out of play again at once.
    /// </summary>
    public const float ParkedReturnBlocks = 80f;

    // --- Riding ---
    /// <summary>How far from its owner's eye a mount may be mounted, in blocks (the interaction reach covers the click).</summary>
    public const float MountReachBlocks = 6f;

    // --- A ridden ram (MountMotion.Rush): the mount rushes ahead at its top speed for RamSeconds, at most once every
    // RamCooldownSeconds; the server is RamCooldownSlackSeconds more lenient, for a click its network hurried ---
    public const float RamSeconds = 0.75f;
    public const float RamCooldownSeconds = 2.4f;
    public const float RamCooldownSlackSeconds = 0.3f;

    /// <summary>How fast a ground mount's horizontal speed eases toward its rider's steer, per second.</summary>
    public const float GroundAccelRate = 8f;

    /// <summary>How fast a flying mount's velocity eases toward its rider's steer, per second.</summary>
    public const float FlightAccelRate = 4f;

    /// <summary>The gravity a ground mount falls under, in blocks per second squared.</summary>
    public const float Gravity = 30f;

    /// <summary>How fast a ground mount sinks in water, and rises with Space held, in blocks a second.</summary>
    public const float SwimDriftSpeed = 2.5f;

    /// <summary>A flying mount's ease back down once over its ceiling, in blocks a second.</summary>
    public const float CeilingSinkSpeed = 2f;

    // --- A mount that glides nose first (MountSpec.Glides) ---
    /// <summary>How much of the way still to turn it turns in a second, up to its <c>turn</c>.</summary>
    public const float GlideTurnGain = 2.2f;

    /// <summary>How fast a turn builds up and dies down, per second.</summary>
    public const float GlideTurnEaseRate = 3f;

    /// <summary>The share of its speed it keeps with its nose across the way its rider looks.</summary>
    public const float GlideTurnPace = 0.4f;

    /// <summary>How fast it gathers speed, slows with S held and coasts to a hover when let go, per second.</summary>
    public const float GlideAccelRate = 0.9f, GlideBrakeRate = 2.2f, GlideCoastRate = 0.7f;

    /// <summary>How fast its climb follows its rider, per second.</summary>
    public const float GlideClimbRate = 2.5f;

    /// <summary>A look this close to the horizon (its sine) flies level, so a straight flight costs no breath.</summary>
    public const float GlideLevelLook = 0.06f;

    /// <summary>The most it makes along something solid it grazes, in blocks a second.</summary>
    public const float GlideScrapeSpeed = 5f;

    /// <summary>It keeps its belly this far over the ground, looking this far ahead, in blocks: its wings beat below it.</summary>
    public const float GlideClearanceBlocks = 1.3f, GlideLookAheadBlocks = 3f;

    /// <summary>Slower than this it hovers and gets its breath back as if it rested, in blocks a second.</summary>
    public const float GlideRestSpeed = 1f;

    /// <summary>How far down its riders get off onto the ground under it, in blocks.</summary>
    public const int GlideDismountDropBlocks = 6;

    /// <summary>From here up a mount with <c>openSky</c> has no ceiling: over the clouds, which no peak and its ceiling
    /// over that peak reach, so it lifts nobody from the surface to the sky.</summary>
    public const float OpenSkyY = WorldGenerationConfig.CloudSlabTopY;

    /// <summary>How far above its seat a rider's body reaches (the hips to the top of the head), in blocks.</summary>
    public const float RiderAboveSeat = 1.05f;

    // --- A mount's stamina (MountStamina; its pool and rates are the entity file's mount.stamina) ---
    /// <summary>Seconds after a spend (a jump, the end of a sprint or a climb) before a mount's stamina starts refilling.</summary>
    public const float StaminaRegenPauseSeconds = 0.6f;

    /// <summary>The share of its pool an emptied (exhausted) mount must refill before it sprints, jumps or climbs again,
    /// a clear part so it never stutters at zero.</summary>
    public const float StaminaRecoverShare = 0.3f;

    /// <summary>How fast an exhausted flyer sinks while its rider asks for no dive, in blocks a second: gently, so it
    /// sets its rider down instead of dropping them.</summary>
    public const float ExhaustedSinkSpeed = 1.2f;

    // --- The server's check of a rider's states (MountMoveRules) ---
    /// <summary>The share above its top speed a ridden mount's reported pace may run, for jitter and a downhill.</summary>
    public const float SpeedSlackFactor = 1.25f;

    /// <summary>Blocks a second added to that pace.</summary>
    public const float SpeedSlackBlocksPerSecond = 1.5f;

    /// <summary>The most a ridden mount may save up of its pace, in blocks (a late state, a burst of two).</summary>
    public const float SpeedBurstBlocks = 6f;

    /// <summary>Blocks of slack on a ridden mount's climb in one state.</summary>
    public const float RiseSlackBlocks = 0.6f;

    /// <summary>Seconds a ridden ground mount may stay airborne without sinking before it counts as hovering.</summary>
    public const float HoverGraceSeconds = 1.2f;

    /// <summary>Blocks a flying mount may be judged over its ceiling before a further rise is refused.</summary>
    public const float CeilingSlackBlocks = 1.5f;

    /// <summary>A server's correction this many seconds of a mount's top speed away still moves the mount rather than
    /// ending the ride: what it flies while the correction is on its way.</summary>
    public const float CorrectionSeconds = 0.6f;

    /// <summary>How far a mount whose ridden box starts wedged (the rider's height over it reaching into a ledge its
    /// own body cleared) is lifted to the first free height, blocks; past it the mount stays where it is.</summary>
    public const float UnwedgeBlocks = 1.1f;
}
