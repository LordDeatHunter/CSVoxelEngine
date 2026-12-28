namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the giant wasp (<c>GiantWasp</c>), its paper nests (<c>WaspNests</c>) and the insects' share of the
/// underground jungle's spawns (<c>InsectSpawns</c>). Made for the jungle's zone beside the dragonfly: a lone wasp is
/// weaker than one, a nest's swarm is not. Speeds are blocks per second, times seconds, damage hit points.
/// </summary>
public static class WaspConfig
{
    // --- Body and flight: about the dragonfly's size, quicker to turn. Circling somebody it holds itself HoverMin..Max
    // over their eye. ---
    public const float Height = 0.9f;
    public const float HalfExtent = 0.5f;
    public const float ShoveSpeed = 2.5f;
    public const float CruiseSpeed = 7.5f;
    public const float VerticalSpeed = 6f;
    public const float Acceleration = 22f;
    public const float HoverMinBlocks = 0.8f;
    public const float HoverMaxBlocks = 2.4f;
    public const float MinClearanceBlocks = 0.6f;
    public const float BobBlocks = 0.25f;
    public const float BobHz = 1.6f;

    // --- Anger. A blow, or a hurt nest, angers it for AngerSeconds; it lets go sooner of one who gets
    // LeashBlocks away from its nest (or from where it was angered, when it has none). A struck wasp angers the
    // wasps and nests within AlarmRangeBlocks. ---
    public const float AngerSeconds = 20f;
    public const float LeashBlocks = 40f;
    public const float AlarmRangeBlocks = 14f;

    // --- The sting. Angry it circles CircleMin..MaxBlocks off, leading by CircleLeadRadians (it turns round when
    // something held it up for CircleBlockedSeconds); its cooldown over and the line clear within DiveRangeBlocks, it
    // dives at DiveSpeedFactor for at most DiveSeconds to StingStandOffBlocks short of the chest, starts its sting within StingStartBlocks and hits whoever
    // is within StingReach at the impact, then backs off for BackOffSeconds. ---
    public const float CircleMinBlocks = 3.2f;
    public const float CircleMaxBlocks = 5f;
    public const float CircleLeadRadians = 0.7f;
    public const float CircleBlockedSeconds = 0.5f;
    public const float CircleBlockedSpeed = 1f;
    public const float DiveRangeBlocks = 7f;
    public const float DiveSpeedFactor = 1.7f;
    public const float DiveSeconds = 1.4f;
    public const float MissedDiveCooldownSeconds = 1f;
    public const float StingStartBlocks = 2.6f;
    public const float StingStandOffBlocks = 1.3f;
    public const float StingReach = 1.8f;
    public const int StingDamage = 26;
    // Of the poison effect's own time: a short one
    public const float StingPoisonScale = 0.5f;
    public const float KnockbackSpeed = 4f;
    public const float KnockbackLift = 1.5f;
    public const float FirstStingMinSeconds = 0.4f;
    public const float FirstStingMaxSeconds = 2.6f;
    public const float StingCooldownMinSeconds = 3.2f;
    public const float StingCooldownMaxSeconds = 5f;
    public const float BackOffSeconds = 1.1f;
    public const float BackOffBlocks = 6f;
    public const float BackOffRiseBlocks = 2.5f;

    // --- At home. Calm, it drifts between points within RoamRadiusBlocks of its nest, from RoamAboveBlocks over it to
    // RoamBelowBlocks under it, and hurries home from further off than FarBlocks; one that cannot get there in
    // LostSeconds is given back to its nest (it fades, and the nest lets it out again). ---
    public const float RoamRadiusBlocks = 5f;
    public const float RoamAboveBlocks = 0.5f;
    public const float RoamBelowBlocks = 3.5f;
    public const float RoamRepickMinSeconds = 1.6f;
    public const float RoamRepickMaxSeconds = 4f;
    public const float FarBlocks = 9f;
    public const float LostSeconds = 45f;

    // --- The nests (WaspNests). One within NestWakeBlocks of a player is awake: looked at every NestCheckSeconds, half of
    // its wasps are about. A blow on any part within NestPartBlocks of its heart, or somebody within LingerBlocks of it for
    // LingerSeconds, brings them all out, DoorBlocks from its middle. Something burning up to SmokeReachBlocks under it
    // keeps them calm. A dead wasp is replaced after NestRefillSeconds, one at a time. ---
    public const float NestWakeBlocks = 32f;
    public const float NestCheckSeconds = 0.5f;
    public const float NestPartBlocks = 3.6f;
    public const float LingerBlocks = 3.2f;
    public const float LingerSeconds = 4f;
    public const float DoorBlocks = 1.1f;
    public const int SmokeReachBlocks = 7;
    public const float NestRefillSeconds = 600f;

    // --- Worldgen: of the chunks of the insects' home (InsectHome) NestChunkChance try NestColumnTries columns for a ceiling
    // to hang a nest from, with NestAirBelowBlocks free under it. ---
    public const float NestChunkChance = 0.12f;
    public const int NestColumnTries = 6;
    public const int NestAirBelowBlocks = 2;

    // --- The insects' home (InsectHome, InsectSpawns). HomeSpawnChance of the wildlife turns round a player there are a
    // centipede's (HomeCentipedeShare) or a dragonfly's, up to HomeMaxNearby of a kind within HomeCrowdRadiusBlocks.
    // The place sits beside the sandworm: danger tier HomeDangerTier of the regional ladder, and its cave mobs are at
    // least of cave tier HomeCaveTier. ---
    public const float HomeSpawnChance = 0.8f;
    public const float HomeCentipedeShare = 0.5f;
    public const int HomeMaxNearby = 3;
    public const float HomeCrowdRadiusBlocks = 40f;
    public const float HomeSpawnMinRadiusBlocks = 18f;
    public const float HomeSpawnMaxRadiusBlocks = 44f;
    public const int HomeSpawnTries = 10;
    public const int HomeDangerTier = 3;
    public const int HomeCaveTier = 3;

    // --- The buzz (WaspBuzz): a loop held round every wasp, heard out to BuzzRangeBlocks at BuzzVolume; one that is after
    // somebody has a harsher loop of its own, at AngryBuzzVolume. The wings beat faster the harder it flies: the pitch goes
    // from BuzzHoverPitch, hanging in the air, over 1 at CruiseSpeed to BuzzDivePitch in a dive. ---
    public const float BuzzRangeBlocks = 22f;
    public const float BuzzVolume = 0.55f;
    public const float AngryBuzzVolume = 1f;
    public const float BuzzHoverPitch = 0.94f;
    public const float BuzzDivePitch = 1.3f;
}
