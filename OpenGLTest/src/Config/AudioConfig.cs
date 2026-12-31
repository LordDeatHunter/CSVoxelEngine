namespace VoxelEngine.Config;

/// <summary>
/// Audio tuning: the day and night ambience beds, their volume and crossfades, and the sound-effect
/// volume.
/// </summary>
public static class AudioConfig
{
    // --- Ambience (AmbienceManager, AmbienceScheduler) ---
    // Day (birdsong) and night (crickets) clips under these folders of the root, each an .mp3 with its
    // own short fade in and out, played one after another at random while the eye is in the open
    public const string AmbienceRoot = "assets/sfx/ambience";
    public const string DayAmbienceFolder = "day";
    public const string NightAmbienceFolder = "night";
    // Default of the ambience volume setting (0..1), the slider's position and not yet a gain
    public const float AmbienceVolume = 0.7f;
    // The gain is the slider's position to this power: loudness is heard roughly logarithmically, so a linear gain
    // is still loud near the slider's bottom
    public const float AmbienceSliderExponent = 3f;
    // Seconds from the end of one clip to the start of the next, drawn uniformly from the range; a
    // negative gap overlaps the clips' fades, so a night's crickets mostly run on with short lulls
    public const float DayAmbienceGapMinSeconds = -0.5f;
    public const float DayAmbienceGapMaxSeconds = 6f;
    public const float NightAmbienceGapMinSeconds = -1f;
    public const float NightAmbienceGapMaxSeconds = 3f;
    // Seconds before the first clip after launch, drawn uniformly from the range
    public const float AmbienceFirstDelayMinSeconds = 2f;
    public const float AmbienceFirstDelayMaxSeconds = 6f;
    // Below this outdoor share (the eye's open sky, faded under water) no new clip starts; a due clip
    // waits RetrySeconds and asks again, so stepping out of a cave brings the ambience back soon
    public const float AmbienceMinOutdoorShare = 0.15f;
    public const float AmbienceRetrySeconds = 2f;
    // Seconds the ambience beds (the clips and the rain) take to fade to silence once music plays (MusicDuck), and to
    // come back once it ends or fades out
    public const float MusicDuckOutSeconds = 2f;
    public const float MusicDuckInSeconds = 3f;

    // --- Rain (RainAmbience) ---
    // A seamless loop (16-bit PCM .wav, any rate) played at the eye's rain strength times the ambience setting
    public const string RainLoopPath = "assets/sfx/ambience/rain_loop.wav";
    // Loudness of full rain relative to the ambience setting
    public const float RainVolume = 1f;
    // Below the top of its column the rain fades out over this many blocks of depth
    public const float RainFadeDepthBlocks = 24f;
    // It fades out from the cloud slab's bottom to this many blocks above its top: rain falls from the clouds
    public const float RainCloudFadeAboveBlocks = 8f;
    // The low-pass cutoff (Hz) with no sky light at the eye (a roof, a cave, under water) and in the open; the
    // cutoff moves between them in log space by the sky light, so a cave mouth already sounds dull
    public const float RainMuffledCutoffHz = 300f;
    public const float RainOpenCutoffHz = 9000f;
    // Per-second ease of the volume and the cutoff, so stepping under a roof muffles over a moment
    public const float RainEaseRate = 3f;

    // --- The wind past an open glider (GlideWind) ---
    public const string WindLoopPath = "assets/sfx/ambience/glide_wind.wav";
    // Loudness of the fastest glide relative to the ambience setting, and the slowest glide's share of it
    public const float WindVolume = 1f;
    public const float WindSlowVolume = 0.3f;
    // The low-pass cutoff (Hz) of the slowest and the fastest glide
    public const float WindSlowCutoffHz = 900f;
    public const float WindFastCutoffHz = 7000f;
    // Per-second ease of both, so the wind swells as the glider opens
    public const float WindEaseRate = 4f;

    // --- The wind over open country (OpenWind) ---
    public const string OpenWindLoopPath = "assets/sfx/ambience/wind.wav";
    // Loudness at full strength relative to the ambience setting
    public const float OpenWindVolume = 0.75f;
    // Its strength (0..1) is what blows on a clear day in the lowlands plus what height, clouds and a storm add
    public const float OpenWindCalm = 0.1f;
    public const float OpenWindHeight = 0.45f;
    public const float OpenWindClouds = 0.15f;
    public const float OpenWindStorm = 0.5f;
    // The heights between which it grows
    public const float OpenWindLowY = 90f;
    public const float OpenWindHighY = 220f;
    // The low-pass cutoff (Hz) of a breeze and of a gale
    public const float OpenWindCalmCutoffHz = 900f;
    public const float OpenWindStrongCutoffHz = 6000f;
    public const float OpenWindEaseRate = 0.8f;

    // --- Thunder (Thunder) ---
    // Seconds from the flash to the clap of the nearest and the farthest strike
    public const float ThunderNearSeconds = 0.35f;
    public const float ThunderFarSeconds = 7f;
    // The nearest share of the strikes that crack rather than roll, and the loudness left of the farthest
    public const float ThunderNearShare = 0.22f;
    public const float ThunderFarVolume = 0.4f;
    // A clap softer than this (deep underground) is not played
    public const float ThunderSilentVolume = 0.03f;

    // --- Caves (CaveAmbience) ---
    // The depth below the top of its column where the eye begins to be in a cave, and where it is all in one; and the sky
    // light that keeps it out of one
    public const float CaveMinDepthBlocks = 8f;
    public const float CaveFullDepthBlocks = 30f;
    public const float CaveMaxSkyLight = 0.25f;
    public const string CaveWindLoopPath = "assets/sfx/ambience/cave_wind.wav";
    public const float CaveWindVolume = 0.45f;
    public const float CaveWindCutoffHz = 3000f;
    public const float CaveWindEaseRate = 0.6f;
    // Seconds between two drops, drawn uniformly from this range, once the eye is this much in a cave
    public const float CaveDripMinSeconds = 5f;
    public const float CaveDripMaxSeconds = 19f;
    public const float CaveDripMinShare = 0.2f;
    public const float CaveDripMinVolume = 0.35f;
    // How far off a drop may fall and is heard, how high a room it falls in, and how many places are tried for one
    public const float CaveDripReachBlocks = 12f;
    public const float CaveDripRangeBlocks = 22f;
    public const int CaveDripRoomBlocks = 10;
    public const int CaveDripTries = 6;

    // --- Boss music (BossMusic, MusicLibrary) ---
    public const string MusicFolder = "music";
    public const string MusicManifest = "tracks.json";
    // Default of the music volume setting (0..1)
    public const float MusicVolume = 0.5f;
    // A track loops from this far in, past the silence an .mp3 starts with; its file runs on for longer than that after
    // the loop's end, so the jump back lands on the same moment of the music
    public const float MusicLoopLeadSeconds = 0.25f;
    // Seconds a track takes to come in, and to go once its boss is dead, asleep or out of range
    public const float MusicFadeInSeconds = 0.6f;
    public const float MusicFadeOutSeconds = 3f;

    // Peak volume of one-shot gameplay sfx (block hits, pickups) mixed by SfxManager
    public const float SfxVolume = 0.7f;

    // Footsteps (Footsteps, FootstepSfx): the distance a walking mob covers per footfall, the speed
    // below which a body is not walking, and how far from the listener a mob's step is still sounded
    public const float MobStrideBlocks = 1.1f;
    public const float FootstepMinSpeed = 1f;
    public const float MobFootstepRangeBlocks = 14f;

    // --- Positional sfx (SpatialVoices, SoundFalloff) ---
    // A sound in the world plays at full volume within this many blocks of the listener's eye...
    public const float SfxFullVolumeBlocks = 3f;
    // ...and fades out (quadratically) to silence at this many; a server sends a player only the
    // sounds inside this range
    public const float SfxRangeBlocks = 40f;
    // How many positional sounds can play at once; one more takes over the oldest
    public const int SfxVoices = 32;

    // --- Mob voices (VoiceParser, VoiceCrowd) ---
    // How far a clip sound may be pitched from the way it was recorded
    public const float VoiceMinPitch = 0.5f;
    public const float VoiceMaxPitch = 2f;
    // Several mobs making the same sound at once: each is this much quieter for every one just before it, a pack that
    // counts this many is loud enough and the next stays silent, and one of them is forgotten in this many seconds
    public const float VoiceCrowdDamping = 0.8f;
    public const float VoiceCrowdMax = 3f;
    public const float VoiceCrowdForgetSeconds = 0.35f;

    // --- A flyer's wings (WingBeats): the pitch of a dash is reached at this many times its cruise speed. The player riding
    // one hears it this much softer, and only this share of the change in pitch ---
    public const float WingDashSpeedFactor = 1.7f;
    public const float WingRiddenVolume = 0.35f;
    public const float WingRiddenPitchShare = 0.4f;
    // Whether 3D audio (OpenAL Soft's HRTF: in front, behind, above, below over headphones) is on by
    // default; the Audio settings tab toggles it live
    public const bool Hrtf = true;

    // --- Loops in the world (HeldLoops) ---
    // How long a loop nobody holds any more goes on before it fades: longer than a tick, so a slow frame never dips it
    public const float LoopHoldSeconds = 0.25f;
    // Per-second ease of a loop's loudness, and of its place when another source takes over
    public const float LoopEaseRate = 5f;
    public const float LoopMoveRate = 6f;
    // A fading loop gives its voice back below this gain
    public const float LoopSilentGain = 0.004f;

    // --- Fires, machines and the grappling hook ---
    // How far a fire's crackle, and an electric machine's hum, are heard, and how loud they are
    public const float FireCrackleRangeBlocks = 16f;
    public const float FireCrackleVolume = 0.8f;
    public const float MachineHumRangeBlocks = 9f;
    // How far a hook's reel is heard
    public const float ReelRangeBlocks = 18f;
    // The bitten block's own thunk under the hook's clank
    public const float GrappleBlockThunkVolume = 0.6f;
    // Seconds between the creaks of a rope somebody hangs on, drawn uniformly from this range
    public const float RopeCreakMinSeconds = 1.3f;
    public const float RopeCreakMaxSeconds = 3.6f;

    // How far a lit campfire, a simmering alembic, the machines a shaft turns and a windmill's sails are heard
    public const float CampfireRangeBlocks = 11f;
    public const float AlembicRangeBlocks = 9f;
    public const float ShaftMachineRangeBlocks = 12f;
    public const float SailsRangeBlocks = 20f;
    // A machine's loop goes with the speed of its shaft, between these pitches
    public const float MachineMinPitch = 0.7f;
    public const float MachineMaxPitch = 1.4f;
    // How far the simmer of open lava is heard
    public const float LavaSimmerRangeBlocks = 14f;
    // Seconds between two hisses of the gas going into one orb table
    public const float GasHissEverySeconds = 4f;

    // --- Fishing (FishingSounds) ---
    // The reel winds this long, and this much quicker, as an empty or a landed line comes in
    public const float FishingReelInSeconds = 0.6f;
    public const float FishingReelInPitch = 1.25f;

    // --- A felled tree (FellSounds, BlockEditor.ThudTree) ---
    // The wood cells of the smallest and the biggest fell, and how loud, how high and how far each sounds
    public const float FellSmallWoodCells = 4f;
    public const float FellGiantWoodCells = 300f;
    public const float FellSmallVolume = 0.3f;
    public const float FellSmallPitch = 1.45f;
    public const float FellGiantPitch = 0.74f;
    public const float FellSmallRangeBlocks = 24f;
    public const float FellGiantRangeBlocks = 96f;
    // The speed (blocks/s) of the trunk's middle at which the crown's rush is full, and the groan's pitch at rest and there
    public const float TreeRushFullSpeed = 13f;
    public const float TreeGroanSlowPitch = 0.8f;
    public const float TreeGroanFastPitch = 1.3f;
    // The time between two cracks of one tree, drawn from the range, the quiet its crash gets first,
    // and how many falling cells one cell of a broken piece sounds like
    public const float TreeBreakMinGapSeconds = 0.4f;
    public const float TreeBreakMaxGapSeconds = 1f;
    public const float TreeBreakAfterCrashSeconds = 0.75f;
    public const int TreeBreakWoodWeight = 6;

    // --- Status effects (BodyStateSounds) ---
    public const float EffectRangeBlocks = 14f;
    public const float MobEffectVolume = 0.5f;
    // A quicker effect's ticks are heard no more often than this
    public const float EffectTickMinSeconds = 1f;

    // --- Books in hand (BookSounds) ---
    public const float BookRangeBlocks = 10f;

    // --- The scorchback (FireMobSounds) ---
    public const float ScorchbackRollRangeBlocks = 22f;
    // Slower than this share of its rolling speed it is silent, and there its loop is this low
    public const float ScorchbackRollMinShare = 0.12f;
    public const float ScorchbackRollSlowPitch = 0.75f;
    // The change of velocity (blocks a second) in one frame that is a blow
    public const float ScorchbackImpactSpeed = 4f;

    // --- Output ---
    // Each output streams through this many OpenAL buffers of this many sample frames (1024 is
    // ~23 ms at 44.1 kHz), so a new one-shot is heard within about count * frames of queue; fewer
    // or shorter buffers cut that delay but stutter sooner when the audio thread is starved.
    public const int OutputBufferCount = 6;
    public const int OutputBufferFrames = 1024;
    // How often the one audio thread (AudioPump) checks every output for played buffers to refill
    public const int OutputPollMilliseconds = 5;
    // How often that thread asks whether the player switched the system to another output
    public const int DefaultOutputPollMilliseconds = 1000;
    // How long it waits before trying an output that refused to open again
    public const int OutputRetryMilliseconds = 5000;

    // --- Skeleton rattle ---
    // A skeleton within this many blocks of the camera can be heard rattling
    public const float SkeletonRattleRangeBlocks = 24f;
    // Seconds between rattles are drawn uniformly from this range; kept long so it stays an occasional accent
    public const float SkeletonRattleMinSeconds = 12f;
    public const float SkeletonRattleMaxSeconds = 35f;

    // --- Crow caw ---
    // A crow within this many blocks of the camera can be heard cawing
    public const float CrowCawRangeBlocks = 24f;
    // Seconds between ambient caws are drawn uniformly from this range; a flock calls more often than one skeleton rattles
    public const float CrowCawMinSeconds = 6f;
    public const float CrowCawMaxSeconds = 20f;

    // --- Duck quack ---
    // A duck within this many blocks of the camera can be heard quacking
    public const float DuckQuackRangeBlocks = 24f;
    // Seconds between ambient quacks are drawn uniformly from this range; a raft chatters about as often as crows caw
    public const float DuckQuackMinSeconds = 7f;
    public const float DuckQuackMaxSeconds = 22f;

    // --- Camel groan ---
    // A camel within this many blocks of the camera can be heard groaning
    public const float CamelGroanRangeBlocks = 26f;
    // Seconds between ambient groans are drawn uniformly from this range; a resting string is a quiet one
    public const float CamelGroanMinSeconds = 12f;
    public const float CamelGroanMaxSeconds = 34f;

    // --- Cow and buffalo ---
    // A cow or a buffalo within this many blocks of the camera can be heard
    public const float CattleCallRangeBlocks = 28f;
    // Seconds between ambient calls are drawn uniformly from this range
    public const float CattleCallMinSeconds = 14f;
    public const float CattleCallMaxSeconds = 40f;

    // --- Triceratops ---
    // A triceratops within this many blocks of the camera can be heard rumbling, every few seconds from this range
    public const float TriceratopsCallRangeBlocks = 34f;
    public const float TriceratopsCallMinSeconds = 12f;
    public const float TriceratopsCallMaxSeconds = 32f;

    // --- Boar grunt ---
    // A boar or dire boar within this many blocks of the camera can be heard grunting
    public const float BoarGruntRangeBlocks = 24f;
    // Seconds between ambient grunts are drawn uniformly from this range; a herd is quieter than a crow flock
    public const float BoarGruntMinSeconds = 8f;
    public const float BoarGruntMaxSeconds = 25f;

    // --- Water splashes ---
    // A body at least this many times a player's width splashes into water; anything smaller plops
    public const float SplashMinScale = 0.6f;
    // --- Under water (UnderwaterMuffle, SfxMixer, SpatialVoices) ---
    // While the listener's head is under water every world sound (not the interface's) goes through a low-pass at
    // this cutoff and drops to this share of its level; a 3D voice keeps this share of its highs (OpenAL's low-pass
    // shelves them at 5 kHz)
    public const float UnderwaterCutoffHz = 650f;
    public const float UnderwaterGain = 0.7f;
    public const float UnderwaterHighGain = 0.06f;
    // Per-second ease into and out of the muffle, so surfacing clears the sound over a moment
    public const float UnderwaterEaseRate = 7f;
    // The centered mix follows the eased amount over this long, sample by sample, so a frame's step is never a click
    public const float UnderwaterSmoothingSeconds = 0.02f;

    // --- Landings (LandingSfx) ---
    // A body that fell less than the first lands silently (a jump on the spot falls about 1.25 blocks); from there
    // the landing grows from the quiet volume to full at the second
    public const float LandMinDropBlocks = 1.6f;
    public const float LandFullDropBlocks = 7f;
    public const float LandMinVolume = 0.3f;
    // A landing on a platform mob (a sky jellyfish's bell) is heard from this drop up, never quieter than this
    public const float LandPlatformMinDropBlocks = 0.3f;
    public const float LandPlatformMinVolume = 0.55f;

    // --- Bellows ---
    // A bellows pressed at least this far down (blocks) wheezes back in when the weight comes off it
    public const float BellowsReturnMinPress = 0.12f;
}
