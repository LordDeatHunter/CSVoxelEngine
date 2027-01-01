using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Config;

/// <summary>
/// Particle tuning: falling leaves, mining debris, campfire, lava and torch embers and smoke,
/// exhaled bubbles, hot-spring steam and the blade slice trail.
/// </summary>
public static class ParticleConfig
{
    public const int CrumbsPerBite = 5;
    public const float CrumbSpeed = 0.45f;
    public const float CrumbSize = 0.016f;
    public const float CrumbRadius = 0.045f;

    // --- The heal aura (HealAura): green pluses rising in a loose ring round a healed body, and a faint glow ---
    public const int HealAuraCount = 12;
    /// <summary>The ring's radius round the body's axis, blocks; each plus stands up to this share nearer or farther.</summary>
    public const float HealAuraRadius = 0.55f;
    public const float HealAuraRadiusJitter = 0.18f;
    /// <summary>The shares of the body's height the pluses start between.</summary>
    public const float HealAuraLowest = 0.08f;
    public const float HealAuraHighest = 0.8f;
    /// <summary>Seconds over which the pluses come up, each at its own moment in them.</summary>
    public const float HealAuraStagger = 0.3f;
    /// <summary>Half the arc, degrees, left empty before a viewer standing inside the aura (the healed player's own
    /// first-person view): the pluses rise through the edges of the view, never across its middle.</summary>
    public const float HealAuraClearDegrees = 24f;
    /// <summary>How far to either side of that viewer's look the pluses stand, degrees (past it they would be out of
    /// view), how far out (the ring's radius would put them in the viewer's face) and from which share of the body's
    /// height up (lower ones would never climb into view).</summary>
    public const float HealAuraViewDegrees = 62f;
    public const float HealAuraViewRadius = 1.05f;
    public const float HealAuraViewLowest = 0.5f;
    public const float HealPlusLifetime = 1.1f;
    public const float HealPlusRise = 0.55f;
    public const float HealPlusSize = 0.11f;
    public const float HealPlusSway = 0.1f;
    /// <summary>The shares of a plus's life it takes to show and, at the end, to fade.</summary>
    public const float HealPlusShowShare = 0.12f;
    public const float HealPlusFadeShare = 0.6f;
    public const float HealGlowLifetime = 0.7f;
    public const float HealGlowSize = 1.9f;
    public const float HealGlowGrow = 0.5f;
    public const float HealGlowAlpha = 0.22f;

    // --- Falling leaves (LeafParticleSystem + LeafParticleRenderer) ---
    // Ambient leaf fall around the camera plus a burst whenever canopy is disturbed
    // (mined, felled, blasted). One batched billboard draw covers all of them.
    public const int LeafParticleMax = 512;
    public const float LeafParticleSpawnPerSecond = 30f;
    public const float LeafParticleSpawnRadius = 24f;
    public const int LeafParticleSpawnTries = 6;
    public const float LeafParticleLifetime = 9f;
    // Leaves flutter down at a near-constant sink instead of accelerating like drops
    public const float LeafParticleFallSpeed = 0.9f;
    public const float LeafParticleFallDrag = 2.5f;
    // A 6x6-texel crop of a 32px tile spans 6/32 of a block, rounded up a touch
    public const float LeafParticleSize = 0.2f;
    // Seconds a landed leaf takes to fade out before it is removed
    public const float LeafParticleFadeSeconds = 1.2f;
    // Texels of the centered square cropped out of the leaves tile for the sprite
    public const int LeafParticleCropPixels = 6;
    public const int LeafParticleBurstMined = 6;
    public const int LeafParticleBurstFell = 24;
    public const int LeafParticleBurstBlast = 16;
    // A leaf dissolving through LeafDecayManager: a light flutter, many fall in a row
    public const int LeafParticleBurstDecay = 2;

    // --- Mining debris (BlockDebris + BlockDebrisSystem) ---
    // Small block-textured cubes chipped off on every mining hit plus a bigger burst when
    // the block breaks. Visual only: they fall, bounce and fade, never collect.
    public const int BlockDebrisMax = 512;
    public const int BlockDebrisPerHit = 4;
    public const int BlockDebrisOnBreak = 20;

    /// <summary>Wood chips thrown off a stump when an axe splits the log standing on it.</summary>
    public const int StumpSplitDebris = 36;
    public const float BlockDebrisLifetime = 2.0f;
    public const float BlockDebrisSize = 0.12f;
    // Seconds a cube takes to fade out at the end of its life (or after landing)
    public const float BlockDebrisFadeSeconds = 0.4f;

    public const int LeafParticleBurstThud = 20;

    // An axe hit on tree wood shakes the canopy (TreeShudder): at most this many leaf cells of the box
    // above the hit, each shedding a leaf or two
    public const int TreeShudderCells = 5;
    public const int TreeShudderLeavesPerCell = 1;
    public const int TreeShudderReachBlocks = 4;
    public const int TreeShudderHeightBlocks = 14;

    // --- Campfire particles (FireParticleSystem + FireParticleRenderer) ---
    // Embers and smoke rising off lit firepits, spawned per lit cell near the camera.
    public const float FireEmberLifetime = 1.8f;
    public const float FireSmokeLifetime = 5.0f;
    public const float FireEmberRise = 0.8f;
    public const float FireSmokeRise = 0.5f;
    public const float FireEmberSize = 0.042f;
    /// <summary>Closer to the eye than this an ember is drawn no larger than it looks from here.</summary>
    public const float FireEmberNearBlocks = 2.5f;
    public const float FireSmokeSize = 0.22f;
    public const float FireSmokeGrow = 0.12f;
    public const int FireParticleMax = 1536;
    public const float FireEmberPerSecond = 13f;
    public const float FireSmokePerSecond = 3f;
    public const float FireParticleRadius = 48f;
    /// <summary>Particles per second of each kind a trailing projectile sheds along its path (an item's <c>flightTrail</c>, <c>ProjectileTrails</c>).</summary>
    public const float ProjectileTrailPerSecond = 70f;
    /// <summary>Particles of each kind a trailing projectile bursts into where its flight ends, scattered across <see cref="ProjectileBurstSpread"/> blocks.</summary>
    public const int ProjectileBurstCount = 7;
    public const float ProjectileBurstSpread = 0.6f;

    // --- Sprite particles (Particles/Sprites): strips at the world's texel size, their motion in data/particles ---
    public const float SpriteTexelsPerBlock = 32f;
    /// <summary>Live sprite particles at once; the oldest gives way.</summary>
    public const int SpriteParticleMax = 640;
    /// <summary>Sprites the effects may hold up in one frame; with the live ones no more than the renderer draws
    /// (<c>SpellSpriteRenderer</c>, 768).</summary>
    public const int SpriteParticleHeldMax = 128;
    /// <summary>How bright a lit one is in the dark, and the share of daylight the night sky gives.</summary>
    public const float SpriteDarkBrightness = 0.35f;
    public const float SpriteNightSky = 0.25f;

    // --- A bow's shot (ChargedShotTrails), by the distance flown: these are a full draw's ---
    /// <summary>How far off a shot is still trailed.</summary>
    public const float ShotTrailRadius = 80f;
    /// <summary>The first blocks of the path stay clear, so nothing hangs in the archer's face.</summary>
    public const float ShotTrailClear = 1.6f;
    public const float ShotStreakEvery = 1.5f;
    public const float ShotStreakDrift = 2f;
    // The helix: a curl every so many blocks, a turn every so many, how far off the path and how fast it opens
    public const float ShotCurlEvery = 0.45f;
    public const float ShotCurlTurnBlocks = 3.6f;
    public const float ShotCurlRadius = 0.16f;
    public const float ShotCurlSpread = 0.7f;
    public const float ShotRingAhead = 2.4f;
    public const float ShotBurstBack = 0.35f;
    public const int ShotBurstChips = 7;
    public const float ShotChipSpeed = 3f;
    // The same shot let go early (ShotIntensity). Its strength climbs smoothly with the draw to this just under the full
    // one, so the last bit of the draw is still a step up
    public const float ShotPartialMost = 0.8f;
    // What is left at no strength at all, as shares of the full draw's: how closely streaks and curls follow each other,
    // their opacity and size, and how wide the helix is wound
    public const float ShotLeastDensity = 0.3f;
    public const float ShotLeastOpacity = 0.35f;
    public const float ShotLeastSize = 0.7f;
    public const float ShotLeastHelix = 0.5f;
    /// <summary>The strength over which the release's ring and the end's chips come in.</summary>
    public const float ShotRingFrom = 0.2f;

    // --- Standing flames ---
    // A source holds one animated flame. Free flames still rise and shrink in projectile trails.
    public const float HearthWidth = 1.05f;
    public const float TorchWidth = 0.32f;
    // Lift smoke clear of the bright core, in multiples of flame width.
    public const float SmokeStartHeight = 0.48f;
    public const int FlameFrames = 48;
    public const float FlameFramesPerSecond = 16f;
    public const float FireFlameLifetime = 0.75f;
    public const float FireFlameRise = 1.05f;
    public const float FireFlameSize = 0.36f;

    // --- Furnace flues (FurnaceEffects, puffed on the campfire particle instance) ---
    // A lit kiln, alloy furnace or bloomery smokes out of the top of its model, and a bloomery whose heat jumps
    // (a landing on its bellows, or lighting it) throws a burst of sparks out of its throat.
    public const float FlueSmokePerSecond = 5f;
    public const float FlueEmberPerSecond = 4f;
    /// <summary>Scatter of a flue's particles across its mouth, in blocks.</summary>
    public const float FlueSpread = 0.3f;
    /// <summary>Smallest heat rise (0..1) between two frames that counts as a blast.</summary>
    public const float BellowsBlastMinRise = 0.03f;
    // --- Forge sparks: a hammer's hit on a work station throws glowing sparks off the work
    // (LeftClickAction.ForgeSparks). ---
    public const int ForgeSparksPerHit = 20;
    /// <summary>Sparks of the hit that finishes the recipe.</summary>
    public const int ForgeSparksOnFinish = 48;
    /// <summary>Blocks per second the sparks fly out at.</summary>
    public const float ForgeSparkSpeed = 4.4f;
    public const float ForgeSparkSize = 0.03f;
    /// <summary>How wide (blocks) the patch of the work is that they fly from, and how far above the surface.</summary>
    public const float ForgeSparkRadius = 0.2f;
    public const float ForgeSparkLift = 0.06f;
    public static readonly Vector3 ForgeSparkColor = new(1f, 0.55f, 0.12f);
    public static readonly Vector3 ForgeSparkHotColor = new(1f, 0.93f, 0.6f);

    /// <summary>Sparks per unit of heat a blast adds.</summary>
    public const float BellowsBlastSparksPerHeat = 90f;
    public const int BellowsBlastMaxSparks = 40;
    public const int BellowsBlastSmoke = 4;

    // --- Lava embers and smoke (a second FireParticleSystem instance in World) ---
    // Exposed lava cells ("hot fluid vents", recorded per chunk by the mesher) emit sparse
    // embers and smoke. Their own instance keeps them from competing with campfires.
    /// <summary>Embers per second from each lava vent in range; a pool has many vents, so this is far sparser than a campfire.</summary>
    public const float LavaEmberPerSecond = 0.6f;
    /// <summary>Smoke puffs per second from each lava vent in range.</summary>
    public const float LavaSmokePerSecond = 0.25f;
    /// <summary>Ring capacity of the lava particle instance; the oldest particle is evicted past it.</summary>
    public const int LavaParticleMax = 256;
    /// <summary>Only vents within this distance (blocks) of the eye emit.</summary>
    public const float LavaVentRadius = 32f;
    /// <summary>Cap on emitting vents per frame, filled nearest chunk first so the pool beside the player always wins.</summary>
    public const int LavaVentMaxEmitters = 96;

    // --- Crystal sparkles (CrystalShine) ---
    /// <summary>Most crystal faces a chunk's mesh records for them.</summary>
    public const int ShineFacesPerChunk = 48;
    /// <summary>Only crystals within this distance (blocks) of the eye sparkle.</summary>
    public const float ShineRadius = 20f;
    /// <summary>Seconds between two gatherings of the faces in range.</summary>
    public const float ShineGatherSeconds = 0.5f;
    /// <summary>The nearest faces in view that share the sparkles, and how far off the view's middle (a cosine) is still in
    /// view.</summary>
    public const int ShineMaxFaces = 80;
    public const float ShineViewCos = 0.5f;
    /// <summary>Sparkles per second from each face in range, and the most from all of them together.</summary>
    public const float ShinePerFacePerSecond = 0.3f;
    public const float ShineMaxPerSecond = 14f;
    /// <summary>Faces tried for one sparkle before it is skipped (behind the camera or turned away).</summary>
    public const int ShineTries = 6;
    /// <summary>Share of sparkles off a tip; the rest come off the edges below one.</summary>
    public const float ShineTipShare = 0.65f;
    /// <summary>How far (blocks) a sparkle starts toward the eye, so its own spike does not cut it.</summary>
    public const float ShineLift = 0.08f;
    /// <summary>Least size and opacity of a sparkle, as shares of the strip's.</summary>
    public const float ShineSizeMin = 0.7f;

    // --- Torch flames (a third FireParticleSystem instance in World) ---
    // Every block with a JSON "flame" point (the torches; recorded per chunk by the mesher in
    // Chunk.FlamePoints) gives off a small flicker of embers and a thin wisp of smoke from exactly
    // that point. Cosmetic: never on a headless server.
    /// <summary>Embers per second off each torch in range.</summary>
    public const float TorchEmberPerSecond = 3f;
    /// <summary>Smoke puffs per second off each torch in range.</summary>
    public const float TorchSmokePerSecond = 1.2f;
    /// <summary>Ring capacity of the torch particle instance.</summary>
    public const int TorchParticleMax = 256;
    /// <summary>Only flames within this distance (blocks) of the eye burn.</summary>
    public const float TorchFlameRadius = 24f;
    /// <summary>Cap on burning flames per frame, filled nearest chunk first.</summary>
    public const int TorchFlameMaxEmitters = 48;
    /// <summary>Spawn scatter across a flame point, in blocks: a pixel or so, since the point is exact.</summary>
    public const float TorchFlameJitter = 0.06f;
    /// <summary>Particle scale of a torch flame against a campfire's 1 (size, lifetime, speed, sway).</summary>
    public const float TorchFlameScale = 0.45f;

    // --- Exhaled bubbles (BubbleParticleSystem + BubbleParticleRenderer) ---
    // Small billboards rising off the player's mouth while the eye is submerged, popping
    // at the water surface. One batched billboard draw covers all of them.
    public const int BubbleParticleMax = 640;
    public const float BubblePerSecond = 1f;
    public const float BubbleLifetime = 4f;
    public const float BubbleRise = 0.1f;
    public const float BubbleDrag = 3f;
    public const float BubbleSize = 0.09f;
    public const float BubbleGrow = 0.02f;
    // Seconds a bubble takes to fade in at spawn and out at the end of its life
    public const float BubbleFadeSeconds = 0.4f;
    // Each swim stroke with the eye underwater lets out one burst of this many bubbles
    // (BubbleParticleSystem.TrackSwimStrokes), centered this far in front of the head and scattered
    // up to this far around that point.
    public const int SwimStrokeBubbleCount = 4;
    public const float SwimStrokeBubbleForward = 0.4f;
    public const float SwimStrokeBubbleSpread = 0.15f;

    // --- Underwater ambience (UnderwaterAmbience, drawn as bubbles) ---
    // Marine snow: faint specks around a submerged eye in open water. This many live at full open
    // water, spawned inside a box of this half-extent around the eye, sinking and drifting slowly.
    public const int MoteCount = 260;
    public const float MoteRadius = 14f;
    public const float MoteSize = 0.07f;
    public const float MoteLifetime = 9f;
    public const float MoteSink = 0.12f;
    public const float MoteWobble = 0.35f;
    public const float MoteOpacity = 0.7f;
    // Sea-floor vents: a hashed share of these cells holds one, and each within reach of the eye
    // lets a stream of bubbles off the floor under it. The floor is searched this far below the eye.
    public const int VentCellBlocks = 24;
    public const float VentChance = 0.3f;
    public const float VentReach = 44f;
    public const int VentFloorSearch = 56;
    public const float VentBubblesPerSecond = 5f;
    public const float VentBubbleSize = 0.14f;
    public const float VentBubbleLifetime = 7f;
    public const float VentBubbleRise = 2.6f;
    public const float VentBubbleOpacity = 0.85f;

    // --- Water ripples (RippleSystem, rule WaterRipple, wave RippleWave, upload RippleField) ---
    // A wave packet spreads over the water top wherever a body crosses the surface (the splash
    // crossings of WaterSplash); a harder crossing (strength 0..1) spreads wider, longer and steeper.
    // Nothing is drawn for it: the water shader tilts its own normal by the packet's slope, so the
    // reflection, the refraction and the sun glints bend with the waves.
    public const int RippleMax = 48;
    /// <summary>Ripples the water shader takes a frame (its uniform arrays); past it the nearest win.</summary>
    public const int RippleShaded = 16;
    public const float RippleMinRadius = 1.6f;
    public const float RippleMaxRadius = 5.5f;
    public const float RippleMinSeconds = 1.8f;
    public const float RippleMaxSeconds = 3.4f;
    /// <summary>Share of the spread that runs at a constant speed; the rest eases out, so a ring keeps
    /// moving for its whole life and only settles a little at the end.</summary>
    public const float RippleSteadyShare = 0.7f;
    /// <summary>Peak surface slope (rise over run) of the packet for the gentlest and the hardest crossing,
    /// before the spread and the life thin it.</summary>
    public const float RippleMinSlope = 0.4f;
    public const float RippleMaxSlope = 1.1f;
    /// <summary>The packet keeps its full slope up to this radius in blocks, then thins with the square root
    /// of the spread (the same energy over a longer circle).</summary>
    public const float RippleFullSlopeRadius = 1f;
    /// <summary>Distance in blocks between two crests at the leading edge, for a player-sized body.</summary>
    public const float RippleWavelength = 0.5f;
    /// <summary>How many wavelengths of train trail the leading edge before the water is calm again.</summary>
    public const float RippleTrainWaves = 3.5f;
    /// <summary>Wavelengths ahead of the leading edge where the first swell starts to rise, and behind it
    /// where the packet reaches full height.</summary>
    public const float RippleLeadWaves = 0.3f;
    public const float RippleRiseWaves = 0.5f;
    /// <summary>How much shorter the waves get toward the back of the train (long waves outrun short ones):
    /// the wavenumber at the tail is 1 + twice this times the one at the edge.</summary>
    public const float RippleChirp = 0.35f;
    /// <summary>Crests a second that run forward through the packet and die at its leading edge, so the
    /// train is moving water rather than a fixed pattern growing.</summary>
    public const float RippleCrestRate = 1.5f;
    /// <summary>Water whose surface stands farther than this many blocks from the crossing's takes none of
    /// its ripple, so a ring never climbs a waterfall or a ledge.</summary>
    public const float RippleLevelTolerance = 0.5f;

    // --- Fluid splashes (Particles/Splashes: FluidSplash, FluidSplashMesh; drawn by FluidSplashPass) ---
    // A body falling into any fluid throws up a sheet of it that opens into a crown of fingers and, past a small body, a
    // jet out of its middle. Slower than the least speed (blocks a second; a drop of a third of a block) is wading.
    public const float FluidSplashMinSpeed = 5f;
    public const float FluidSplashFullSpeed = 24f;
    public const int FluidSplashMax = 16;
    /// <summary>Splashes farther than this many blocks from the eye are not started.</summary>
    public const float FluidSplashReach = 64f;
    public const float FluidSplashMinSeconds = 0.6f;
    public const float FluidSplashMaxSeconds = 1.1f;
    /// <summary>Size of the slowest splash as a share of the fastest's, and the most a big body's grows past a player's.</summary>
    public const float FluidSplashLeastSize = 0.5f;
    public const float FluidSplashMostScale = 2.2f;
    /// <summary>For a player at full speed, in blocks: the crown's radius at its foot as it bursts out and once open, how
    /// high its fingers reach, how far the sheet flares out over that height, and how thick it is at its foot.</summary>
    public const float FluidSplashCrownStart = 0.32f;
    public const float FluidSplashCrownEnd = 0.62f;
    public const float FluidSplashCrownHeight = 0.95f;
    public const float FluidSplashCrownFlare = 0.42f;
    public const float FluidSplashCrownThickness = 0.09f;
    /// <summary>The jet's height and its radius near the foot, for the same splash.</summary>
    public const float FluidSplashJetHeight = 2.3f;
    public const float FluidSplashJetRadius = 0.2f;
    /// <summary>A body smaller than this share of a player's width (a dropped item, an arrow) throws a crown alone.</summary>
    public const float FluidSplashJetMinScale = 0.5f;
    /// <summary>How deep the splash's foot is set under the surface, so no gap shows, and how near the jet's side an eye must
    /// be for the jet to be left out (it would fill the view of the one who fell).</summary>
    public const float FluidSplashSink = 0.06f;
    public const float FluidSplashEyeGap = 0.3f;

    // Steam: puffs a second over every vent in range, the reach it gathers within and the cap
    public const float SpringSteamPerSecond = 0.6f;
    public const float SpringSteamRadius = 32f;
    public const int SpringSteamMaxVents = 16;
    public const int SpringSteamMaxPuffsPerFrame = 4;
    public const int SpringSteamCount = 2;
    public const float SpringSteamSpread = 0.35f;

    // Spray of a fraying fall (FallSpray): puffs a second over every vent in range, the reach it gathers within, the caps,
    // and the fall's murmur
    public const float FallSprayPerSecond = 0.55f;
    public const float FallSprayRadius = 72f;
    public const int FallSprayMaxVents = 48;
    public const int FallSprayMaxPuffsPerFrame = 4;
    public const float FallSpraySpread = 1.4f;
    public const float FallMistLifetime = 3f;
    public const float FallMistSpeed = 0.5f;
    public const float FallMistSize = 0.9f;
    public const float FallMistGrow = 0.5f;
    public const float FallMistAlpha = 0.5f;
    public const float FallMurmurSeconds = 3f;
    public const float FallMurmurVolume = 0.45f;

    // Slice trail (SliceTrail, SliceTrailRibbon, SliceTrailGlow, SliceTrailRenderer)
    // A glowing ribbon behind a swinging blade's tip: samples in the swinging player's owner
    // frame, a tapered Catmull-Rom ribbon over them, and a procedural glow drawn additively.

    /// <summary>Committed tip samples one trail keeps; the live head rides on top of them.</summary>
    public const int SliceTrailMaxSamples = 48;

    /// <summary>Seconds a sample lives before it is pruned from the trail's old end.</summary>
    public const float SliceTrailLifeSeconds = 0.22f;

    /// <summary>Shortest gap between committed samples, so the ring holds the whole life at any frame rate.</summary>
    public const float SliceTrailMinSampleSeconds = SliceTrailLifeSeconds / (SliceTrailMaxSamples - 2);

    /// <summary>Owner-frame blocks the tip must travel before another sample is committed.</summary>
    public const float SliceTrailMinStepBlocks = 0.01f;

    /// <summary>Owner-frame tip speed (blocks per second) below which an update counts as still.</summary>
    public const float SliceTrailStillBlocksPerSecond = 0.25f;

    /// <summary>Tip speed (blocks per second) at which the trail starts to widen from nothing.</summary>
    public const float SliceTrailMinSpeed = 4f;

    /// <summary>Tip speed (blocks per second) at which the trail reaches its full width.</summary>
    public const float SliceTrailFullSpeed = 14f;

    /// <summary>Catmull-Rom steps the ribbon builder draws between two samples.</summary>
    public const int SliceTrailSubdivisions = 4;

    /// <summary>Share of a segment, from its old end, over which the ribbon tapers in from nothing.</summary>
    public const float SliceTrailTailTaper = 0.35f;

    /// <summary>Share of its width a cross-section loses by the end of its life.</summary>
    public const float SliceTrailAgeShrink = 0.6f;

    /// <summary>Tip point along the sprite diagonal (-1 the hilt corner, 1 the tip corner).</summary>
    public const float SliceTrailTipReach = 0.92f;

    /// <summary>Inner edge point along the sprite diagonal (-1 the hilt corner, 1 the tip corner).</summary>
    public const float SliceTrailInnerReach = 0.15f;

    /// <summary>How far toward a single-edged blade's sharp side the trail's points are moved, in sprite units
    /// (across the blade, <c>SliceTrail.BladePoint</c>).</summary>
    public const float SliceTrailEdgeOffset = 0.07f;

    /// <summary>Across-ribbon position (0 inner edge, 1 tip edge) of the white core band.</summary>
    public const float SliceTrailCoreCenter = 0.85f;

    /// <summary>Gaussian half-width of the white core band, across the ribbon.</summary>
    public const float SliceTrailCoreWidth = 0.08f;

    /// <summary>Extra brightness the core band adds over the colored body.</summary>
    public const float SliceTrailCoreBoost = 1.2f;

    /// <summary>Exponent of the body's brightening from the inner edge toward the tip edge.</summary>
    public const float SliceTrailGlowPower = 0.7f;

    /// <summary>Lanes across the ribbon whose wispy streaks switch on one after another.</summary>
    public const int SliceTrailStreakLanes = 7;

    /// <summary>How deeply a streak lane that is still off dims the body (0 never, 1 to black).</summary>
    public const float SliceTrailStreakDepth = 0.7f;

    /// <summary>Arc length in blocks over which the streak lanes switch on.</summary>
    public const float SliceTrailStreakSpanBlocks = 1.2f;

    /// <summary>Trail color of a blade item whose JSON names no <c>trail</c> color (sRGB).</summary>
    public static readonly Rgba SliceTrailDefaultColor = new(220, 220, 255);

    // --- Surface motes (AmbientEffects.UpdateSurfaceMotes, SurfaceClimate.Motes) ---
    // Pollen over the meadows and woods by day, dust over the dry lands by day, ash over the Charred province at any
    // hour, each at its rate around the eye in the open air (over its column's terrain), on the cave motes' emitter.
    public const float PollenPerSecond = 5f;
    public const float DustPerSecond = 7f;
    public const float AshPerSecond = 9f;

    /// <summary>A mote's mean lifetime (seconds), its random drift speed (blocks a second), its size and its
    /// opacity at its fullest.</summary>
    public const float SurfaceMoteLifetime = 6f;
    public const float SurfaceMoteDrift = 0.12f;
    public const float SurfaceMoteSize = 0.035f;
    public const float SurfaceMoteAlpha = 0.8f;

    /// <summary>How fast the wind carries pollen and ash, and dust (blocks a second).</summary>
    public const float SurfaceMoteWindDrift = 0.5f;
    public const float DustWindDrift = 1.6f;

    /// <summary>How fast a flake of ash settles (blocks a second) and its size.</summary>
    public const float AshFall = 0.25f;
    public const float AshSize = 0.05f;

    // --- Cave biome motes (AmbientEffects.UpdateCaveMotes, CaveClimate.Motes) ---
    /// <summary>Radius around the eye, in blocks, inside which cave motes appear.</summary>
    public const float CaveMoteRadius = 10f;

    /// <summary>Most cave motes spawned in one frame, however long the frame was.</summary>
    public const int CaveMoteMaxPerFrame = 4;

    /// <summary>Random points tried per mote before giving it up (a point inside rock is refused).</summary>
    public const int CaveMoteSpawnTries = 3;

    /// <summary>Scatter of one cave mote around its spawn point, in blocks.</summary>
    public const float CaveMoteSpread = 0.6f;

    /// <summary>Cave motes per second in a frozen echo cave (cold steam glints).</summary>
    public const float CaveMoteFrozenEchoPerSecond = 3f;

    /// <summary>Cave motes per second in a desert echo cave (drifting dust).</summary>
    public const float CaveMoteDesertEchoPerSecond = 2f;

    /// <summary>Cave motes per second in a jungle echo cave (damp drifting mist).</summary>
    public const float CaveMoteJungleEchoPerSecond = 2.5f;

    /// <summary>Cave motes per second in the underground jungle (drifting glowing spores).</summary>
    public const float CaveMoteUnderJunglePerSecond = 5f;

    /// <summary>Cave motes per second in a crystal cave (glinting sparks).</summary>
    public const float CaveMoteCrystalPerSecond = 4f;

    /// <summary>Cave motes per second in a fungal cave (spores).</summary>
    public const float CaveMoteFungalPerSecond = 5f;

    /// <summary>Cave motes per second in the magma deep (embers).</summary>
    public const float CaveMoteMagmaDeepPerSecond = 6f;

    // --- Corpse bloom miasma (AmbientEffects.UpdateBloomClouds, FireParticleKind.Miasma) ---
    /// <summary>Miasma puffs per second a corpse bloom's cloud sheds at full strength; the rate falls with the
    /// cloud's strength, which is how it fades.</summary>
    public const float MiasmaPerSecond = 40f;

    /// <summary>Most miasma puffs one cloud spawns in a frame, however long the frame was.</summary>
    public const int MiasmaMaxPerFrame = 6;

    public const float MiasmaLifetime = 3f;
    public const float MiasmaRise = 0.12f;
    public const float MiasmaDrift = 0.25f;
    public const float MiasmaSize = 0.7f;
    public const float MiasmaGrow = 0.25f;
    public const float MiasmaAlpha = 0.4f;
}
