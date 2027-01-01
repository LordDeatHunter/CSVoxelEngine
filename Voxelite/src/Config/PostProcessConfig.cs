using System.Numerics;
using VoxelEngine.Effects.Post;

namespace VoxelEngine.Config;

/// <summary>
/// Post and screen-space tuning: the biome grade, damage fringe, underwater wobble, FXAA, contact
/// AO, godrays, the sun dazzle and lens flare and the per-pass GPU timer gate.
/// </summary>
public static class PostProcessConfig
{
    // --- Biome color grade (BiomeGrade, post-fragment.glsl's uGrade) ---
    /// <summary>Most any channel of the final image moves under the desert's warm or the snow's cool grade (0.04 = 4 %).</summary>
    public const float BiomeGradeStrength = 0.04f;
    /// <summary>Coldness at the eye (EyeClimate.Coldness) from which the cool grade starts: about where snow begins to settle.</summary>
    public const float BiomeGradeColdStart = 0.45f;
    /// <summary>Coldness at the eye at which the cool grade is full.</summary>
    public const float BiomeGradeColdFull = 0.85f;
    /// <summary>How fast the grade follows the eye's climate (MathUtils.Damp rate, per second): a slow drift across a border.</summary>
    public const float BiomeGradeEaseRate = 0.5f;

    // --- Display grade (Tonemap.Grade, post-fragment.glsl's Grade) ---
    /// <summary>
    /// Strength of the gentle contrast S-curve the post pass lays over the finished display image, 0..1 (0 leaves it
    /// alone, 1 is a full smoothstep on the luma). It moves every channel of a pixel by the same amount, so grays stay
    /// gray and black and white stay put.
    /// </summary>
    public const float GradeContrast = 0.2f;
    /// <summary>
    /// The vibrance boost: how much further from its own luma a fully muted color is pushed (0.4 = 40 %); a color
    /// already saturated is pushed less, in proportion to its chroma (max - min), and a fully saturated one not at all.
    /// </summary>
    public const float GradeVibrance = 0.4f;
    /// <summary>Luma from which the vibrance fades out toward white, so snow, white sand and clouds keep clipping clean.</summary>
    public const float GradeVibranceWhiteStart = 0.7f;

    // --- Damage chromatic fringe (DamageFringe, post-fragment.glsl's uDamageFringe) ---
    /// <summary>How long after a hit the screen edges stay split red and blue, in seconds.</summary>
    public const float DamageFringeSeconds = 0.3f;
    /// <summary>Largest red/blue shift at the screen corners right at the hit, as a share of the screen height.</summary>
    public const float DamageFringeScreenShare = 0.006f;

    // --- Underwater wobble (UnderwaterWobble, post-fragment.glsl's uUnderwater) ---
    /// <summary>How far the image sways on each axis with the eye under water, as a share of the screen height.</summary>
    public const float UnderwaterWobbleScreenShare = 0.003f;
    /// <summary>How fast the sway waves roll, in radians per second.</summary>
    public const float UnderwaterWobbleSpeed = 1.6f;

    /// <summary>FXAA's floor on the edge-direction reduction (post-fragment.glsl's
    /// uFxaaReduceMin): keeps the direction from blowing up on near-flat luma, so faint
    /// gradients are not smeared across <see cref="FxaaSpanMax"/> pixels.</summary>
    public const float FxaaReduceMin = 1f / 128f;

    /// <summary>FXAA's luma-proportional direction reduction (uFxaaReduceMul): brighter
    /// neighborhoods shorten the search span a little, which keeps high-contrast texture detail
    /// (ore specks, leaf cutouts) from being blurred along a false edge.</summary>
    public const float FxaaReduceMul = 1f / 8f;

    /// <summary>FXAA's longest blur span in pixels along the detected edge (uFxaaSpanMax); the
    /// classic 8 smooths long near-horizontal block silhouettes without reaching across
    /// unrelated geometry.</summary>
    public const float FxaaSpanMax = 8f;

    /// <summary>FXAA's relative contrast gate (uFxaaEdgeThreshold, FXAA 3.11's "quality"
    /// value): a pixel whose 3x3 luma range is below this fraction of its brightest neighbor is
    /// left as it is. Skipping those flat pixels is most of the pass's cost saving.</summary>
    public const float FxaaEdgeThreshold = 0.125f;

    /// <summary>FXAA's absolute contrast floor (uFxaaEdgeThresholdMin, FXAA 3.11's default):
    /// dark neighborhoods need at least this luma range before they are smoothed, so noise in
    /// caves and at night is not smeared.</summary>
    public const float FxaaEdgeThresholdMin = 0.0312f;

    // --- Bloom (Bloom, BloomRenderer, bloom-down/up-fragment.glsl) ---
    /// <summary>Default of the Bloom setting (GameSettings.Bloom): how much of the blurred glow buffer
    /// is added back onto the scene. 0 skips the pass and the glow writes altogether.</summary>
    public const float BloomStrength = 0.8f;
    /// <summary>Most mip levels the bloom chain goes down, from half resolution: each halves the size and
    /// doubles the reach, so six reach roughly a sixth of a 1080p screen.</summary>
    public const int BloomMaxMips = 6;
    /// <summary>Smallest side, in pixels, a bloom mip may have; the chain stops before going below it.</summary>
    public const int BloomMinMipPixels = 4;
    /// <summary>Spread of the upsample tent in source texels: 1 is the classic kernel, more is softer and
    /// wider, at the risk of a blocky halo.</summary>
    public const float BloomUpsampleRadius = 1f;
    /// <summary>Share of lava's own glow (the molten texels only) written to the glow buffer
    /// (test-fragment.glsl's uLavaBloom). A pool fills much of the screen, so a full share hazes it.</summary>
    public const float LavaBloomShare = 0.35f;
    /// <summary>Emissive strength of a self-lit draw (EntityLightSample.Glows: molten metal, ember beds, hot
    /// metal), which glows whole: its color times this is added and bloomed.</summary>
    public const float SelfLitEmissive = 0.8f;
    /// <summary>How strongly hot metal (HeatLook) blooms: its glowing color times this.</summary>
    public const float HotMetalEmissive = 0.7f;

    // --- Contact AO (ContactAo, contact-ao-fragment.glsl, SH-28) ---

    /// <summary>Factory default of the Screen-Space AO setting (GameSettings.ContactAo), the switch for the
    /// contact AO pass run mid entity pass (ScreenPasses.RenderContactAo). Off, the frame is exactly what it was
    /// without it.</summary>
    public const bool ContactAoEnabled = true;

    /// <summary>Most a pixel is darkened by the contact AO (1 - this is the darkest multiplier);
    /// kept subtle, since the baked vertex AO already shades every block corner.</summary>
    public const float ContactAoStrength = 0.22f;

    /// <summary>Crease depth, in blocks, below which a pixel is left alone: depth noise and
    /// near-planar surfaces never reach it.</summary>
    public const float ContactAoMinBlocks = 0.03f;

    /// <summary>Crease depth, in blocks, at which the AO is strongest.</summary>
    public const float ContactAoPeakBlocks = 0.25f;

    /// <summary>Crease depth, in blocks, past which the AO has faded out again, so a silhouette
    /// in front of distant terrain is not mistaken for a crevice.</summary>
    public const float ContactAoRangeBlocks = 1.2f;

    /// <summary>Distance, in blocks, where the contact AO starts fading out.</summary>
    public const float ContactAoFadeNear = 24f;

    /// <summary>Distance, in blocks, past which there is no contact AO at all.</summary>
    public const float ContactAoFadeFar = 64f;

    /// <summary>World-space tap radius, in blocks, converted to pixels per fragment and clamped
    /// to 1..<see cref="ContactAoMaxPx"/>.</summary>
    public const float ContactAoRadiusBlocks = 0.2f;

    /// <summary>Largest tap radius in pixels, which bounds the pass's texture-cache footprint. Large
    /// enough that the taps keep their <see cref="ContactAoRadiusBlocks"/> world size down to a few
    /// blocks away at 1080p: a smaller cap shrinks near creases below <see cref="ContactAoMinBlocks"/>
    /// and the AO vanishes exactly where it is most visible.</summary>
    public const float ContactAoMaxPx = 32f;

    /// <summary>Distance from the shaded point, in tap radii, within which a tap that sees a
    /// surface in front of the shaded one counts fully as an occluder. A wall or pebble rising
    /// beside the point is about one tap radius away.</summary>
    public const float ContactAoReachNear = 1.5f;

    /// <summary>Distance from the shaded point, in tap radii, past which such a tap no longer
    /// counts: the upper part of a torch, drop or mob stands that far in front of the ground beside
    /// it, which would otherwise darken a displaced copy of its silhouette onto that ground.</summary>
    public const float ContactAoReachFar = 2.5f;

    // --- Opaque chunk occlusion cull (ChunkOcclusionCuller, HizOcclusion, PERF_TODO F9) ---

    /// <summary>Master switch for the Hi-Z occlusion cull between the segments of the opaque chunk
    /// pass. Off, the pass is the single front-to-back multi-draw it was; on, the frame is
    /// pixel-identical (see <see cref="Rendering.HizOcclusion"/>).</summary>
    public const bool ChunkOcclusionCullEnabled = true;

    /// <summary>Master switch for the cave cull (<see cref="Chunks.Culling.ChunkVisibilityGraph"/>): the camera's opaque and
    /// translucent chunk passes draw only the chunks a line of sight from the camera's chunk can reach through open
    /// cells, so a sealed cave or the underside of the surface seen from inside the rock is never drawn.</summary>
    public const bool ChunkCaveCullEnabled = true;

    /// <summary>Frames between cave-cull re-walks that only a mesh change asks for (the camera changing chunk still
    /// re-walks at once). While streaming the meshed set changes every frame and the ~1 ms walk ran every frame; a
    /// walk up to this many frames old only draws a chunk the newer one would cull, or holds a newly meshed one back
    /// for those frames inside its half-second fade.</summary>
    public const int CaveCullMeshRewalkFrames = 4;

    /// <summary>Where the front-to-back opaque run is split, as shares of its chunk count, ascending:
    /// after each split the pyramid is rebuilt from the depth drawn so far and every later chunk is
    /// tested against it (<see cref="Rendering.HizOcclusion.SegmentStarts"/>). Each split costs one
    /// pyramid build and one cull dispatch (~0.17 ms on a Quadro T1000 at 720p). Measured on perf-fly (PERF_TODO F9):
    /// one to five splits all landed within run-to-run noise of each other; in the denser forests since, a third split
    /// at a quarter saved 0.4-1 ms of the opaque draw where trees stand behind trees (PERF.md F46), but with the
    /// sub-boxes (<see cref="ChunkOcclusionSubBoxes"/>) two splits beat three by 0.15-0.2 ms (PERF.md F51).</summary>
    public static readonly float[] ChunkOcclusionSplits = [1f / 8f, 1f / 2f];

    /// <summary>Sub-boxes per axis the bounds of a chunk's geometry are tested as
    /// (<see cref="Rendering.HizOcclusion.IsBoxOccluded"/>): a draw is culled only when every one that holds any of it is
    /// hidden. Fixed at 4 by the 64-bit mask of <see cref="Chunks.Meshing.ChunkOccupancy"/>. A whole chunk's rect is far larger than its geometry, so
    /// smaller boxes see past a ridge that hides most of it. Measured on the T1000 (PERF.md F51): worldPass at the
    /// perf-lab worldgen pose 10.24 ms at 1, 9.60 at 2, 9.29 at 4; 8 cost more in the cull than it saved.</summary>
    public const int ChunkOcclusionSubBoxes = 4;

    // --- GPU timer queries (GpuPassTimer.BeginGpuFrame / BeginGpuPass, item R6) ---
    // One frame in this many still issues its TIME_ELAPSED queries while the X overlay is down,
    // so the once-a-second snapshot standing when X is pressed already carries GPU figures
    // instead of "--". Chosen, not measured: ~12 samples per publish window at 100 fps for an
    // eighth of the always-on GL query traffic. Moving it owes a counted capture, not a guess.
    public const int GpuTimingIdleInterval = 8;

    // Render scale (Settings/RenderScales, Rendering/AutoRenderScale, upscale-fragment.glsl): the world drawn at a
    // share of the window and stretched back over it before the HUD.
    /// <summary>The frame rate the Auto render scale aims for when no Max FPS cap is set (with one, the cap).</summary>
    public const int AutoRenderScaleTargetFps = 60;
    /// <summary>GPU-timed frames Auto averages before each decision (one frame in <see cref="GpuTimingIdleInterval"/>
    /// is timed while the overlay is down, so ~48 frames).</summary>
    public const int AutoRenderScaleWindow = 6;
    /// <summary>The scale's step: Auto only ever renders at whole steps, which bounds how often it reallocates the
    /// targets.</summary>
    public const double AutoRenderScaleStep = 0.05;
    /// <summary>Auto steps back up only while the GPU time is under this share of the budget, so a scale whose
    /// next step up would miss the budget again stays put.</summary>
    public const double AutoRenderScaleRaiseShare = 0.75;
    /// <summary>The upscale pass's contrast-adaptive sharpening, 0 (CAS's lightest, still a mild sharpen) to 1
    /// (strongest). Anything stronger turned the grass texture's dark pixels into speckle at 70%.</summary>
    public const float UpscaleSharpness = 0f;

    // Godrays (Godrays, GodraysRenderer, godrays-fragment.glsl): light shafts through trees, clouds
    // and gaps in dry air when the sun is in view, the underwater shafts' march run over air.
    /// <summary>Factory default of the Godrays setting (GameSettings.Godrays), the switch for the godrays pass; off,
    /// it costs nothing and the frame is exactly what it was.</summary>
    public const bool GodraysEnabled = true;
    /// <summary>Peak strength (Godrays.Intensity's cap), a multiplier on what the shafts add.</summary>
    public const float GodraysStrength = 1f;
    /// <summary>Scattering per block of sunlit air marched (Godrays.Scatter): how fast the shafts saturate along a ray.</summary>
    public const float GodraysDensityPerBlock = 0.006f;
    /// <summary>The most the shafts add to a display value, at full strength and phase with a long sunlit path.</summary>
    public const float GodraysMaxAdd = 0.4f;
    /// <summary>Blocks of sunlit air counted past the march for a ray that reaches open sky (no terrain, tree or cloud in the way).</summary>
    public const float GodraysSkyBlocks = 250f;
    /// <summary>How far the march reaches, in blocks: inside the near shadow cascade (ShadowRadiusBlocks).</summary>
    public const float GodraysMaxDistance = 72f;
    /// <summary>Samples per marched pixel (the march runs at half resolution).</summary>
    public const int GodraysSteps = 24;
    /// <summary>Angle between the view and the sun beyond which there are no godrays.</summary>
    public const float GodraysFacingDegrees = 80f;
    /// <summary>Sine of the sun's elevation at which the shafts are strongest (a low sun).</summary>
    public const float GodraysPeakElevation = 0.2f;
    /// <summary>Share of their peak strength the shafts keep with the sun straight overhead.</summary>
    public const float GodraysNoonShare = 0.3f;
    /// <summary>How much a full cloud over the sun's disc dims the shafts (they never vanish: cloud gaps still cast them).</summary>
    public const float GodraysCloudDim = 0.7f;
    /// <summary>How much a full-thickness cloud's shadow removes from the sunlit air under it, in the march.</summary>
    public const float GodraysCloudShadow = 0.8f;
    /// <summary>Forward-scatter falloff of the shafts: cos(view, sun) raised to this.</summary>
    public const float GodraysPhaseExponent = 8f;
    /// <summary>Share of the forward peak the shafts keep looking well away from the sun.</summary>
    public const float GodraysPhaseFloor = 0.02f;
    /// <summary>How much of the way from a pixel to the sun's place on screen the composite's radial blur reaches.</summary>
    public const float GodraysBlurLength = 0.85f;
    /// <summary>Each radial blur sample's weight relative to the one before it (nearer samples count more).</summary>
    public const float GodraysBlurDecay = 0.95f;
    /// <summary>Radial blur samples per full-resolution pixel.</summary>
    public const int GodraysBlurSamples = 24;

    // Sun dazzle (SunDazzle, SunDazzleRenderer, dazzle-fragment.glsl): the blinding bloom of looking
    // straight at the sun, added over the whole frame (the foreground included) after the godrays.
    // Radii and reaches are shares of the screen height.
    /// <summary>Master switch for the dazzle's glow; with it and <see cref="LensFlareEnabled"/> both off the pass costs nothing.</summary>
    public const bool SunDazzleEnabled = true;
    /// <summary>Linear HDR light the dazzle adds right at the sun at its peak, times the sun color.</summary>
    public const float SunDazzleStrength = 1.5f;
    /// <summary>Angle between the view and the sun within which the dazzle is at full strength.</summary>
    public const float SunDazzleFullDegrees = 4f;
    /// <summary>Angle between the view and the sun beyond which there is no dazzle.</summary>
    public const float SunDazzleFacingDegrees = 34f;
    /// <summary>Radius of the bright core around the sun (a Gaussian).</summary>
    public const float SunDazzleCoreRadius = 0.09f;
    /// <summary>Share of the peak that is the soft veil reaching out across the view, rather than the core.</summary>
    public const float SunDazzleVeilShare = 0.3f;
    /// <summary>Distance from the sun over which the veil falls to 1/e.</summary>
    public const float SunDazzleVeilReach = 0.3f;
    /// <summary>Brightness of the fan of rays round the core, as a share of the peak.</summary>
    public const float SunDazzleRayShare = 0.3f;
    /// <summary>Distance from the sun over which the rays fall to 1/e.</summary>
    public const float SunDazzleRayReach = 0.3f;
    /// <summary>Depth taps across the sun's disc that measure how much of it is in open sky.</summary>
    public const int SunDazzleTaps = 32;
    /// <summary>Rate (per second) at which the dazzle follows the share of the disc in open sky, so
    /// a leaf or a block edge crossing the sun fades it instead of stepping it.</summary>
    public const float SunDazzleEaseRate = 12f;

    // Lens flare (LensFlare, drawn by the sun dazzle's pass): the row of tinted circles a lens
    // throws across the picture with the sun in view, on the line from the sun through the screen
    // center.
    /// <summary>Master switch for the lens flare's circles; off, the dazzle pass draws none.</summary>
    public const bool LensFlareEnabled = true;
    /// <summary>Light a circle adds at the flare's full strength, per unit of its brightness, times the sun color.</summary>
    public const float LensFlareLight = 1.6f;
    /// <summary>How much of the picture behind it a circle covers at the flare's full strength, per unit
    /// of its brightness: a circle is a faint film of its tint rather than pure light, so its color
    /// still reads over a bright sky or a white cloud, where added light alone would wash out to white.</summary>
    public const float LensFlareCover = 2f;
    /// <summary>Angle between the view and the sun within which there is no flare: the circles would all sit on the sun.</summary>
    public const float LensFlareStartDegrees = 2f;
    /// <summary>Angle between the view and the sun from which the flare is at full strength.</summary>
    public const float LensFlareFullDegrees = 9f;
    /// <summary>Angle between the view and the sun up to which the flare stays at full strength.</summary>
    public const float LensFlareFadeDegrees = 30f;
    /// <summary>Angle between the view and the sun beyond which there is no flare.</summary>
    public const float LensFlareGoneDegrees = 58f;
    /// <summary>The flare's circles, from the sun's side of the screen center to the far side: warm
    /// gold and orange, with a few greenish ones. At most <see cref="LensFlare.MaxGhosts"/>.</summary>
    public static readonly LensFlareGhost[] LensFlareGhosts =
    [
        new(0.62f, 0.030f, 0.2f, 0.35f, new Vector3(1.00f, 0.80f, 0.40f), 0.16f),
        new(0.38f, 0.055f, 0.5f, 0.25f, new Vector3(0.45f, 1.00f, 0.35f), 0.17f),
        new(0.15f, 0.022f, 0.0f, 0.50f, new Vector3(1.00f, 0.55f, 0.20f), 0.20f),
        new(-0.18f, 0.075f, 0.35f, 0.20f, new Vector3(1.00f, 0.72f, 0.22f), 0.14f),
        new(-0.42f, 0.045f, 0.4f, 0.30f, new Vector3(0.50f, 1.00f, 0.25f), 0.20f),
        new(-0.70f, 0.120f, 1.0f, 0.15f, new Vector3(1.00f, 0.60f, 0.25f), 0.10f),
        new(-0.95f, 0.050f, 0.2f, 0.40f, new Vector3(1.00f, 0.85f, 0.50f), 0.12f),
        new(-1.30f, 0.180f, 0.5f, 0.50f, new Vector3(0.50f, 0.95f, 0.50f), 0.06f),
    ];
}
