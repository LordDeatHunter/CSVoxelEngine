using System.Numerics;

namespace VoxelEngine.Config;

/// <summary>
/// Per-tile surface shading tuning: the ore highlight and twinkle, snow sparkle, leaf backlight,
/// grass shimmer, ice glint, glass sheen, forcefield, wet albedo, lava and oil terms, the biome tint palette, the
/// far LOD's sky exposure and the leaf sway.
/// </summary>
public static class SurfaceShadingConfig
{
    // Lava swell normal steepness: LavaWaveHeight's slopes are gentle (broad, low-frequency
    // blobs), so the gain is higher than water's to keep the catch-light visibly riding the heave
    public const float LavaNormalScale = 6f;
    // Strength of the point-light (fire, kiln, lit fuse) catch-light and sky sheen on the lava crust;
    // backed off over the molten texels, which already glow past it
    public const float LavaCatchLightStrength = 0.6f;
    // Blinn exponent of that catch-light: high, so a nearby fire reads as a small glint
    public const float LavaCatchLightPower = 48f;
    // Lava glow pulse (test-fragment.glsl, LavaPulse): how far the lava's brightness breathes above
    // and below itself on a slow noise field, as a fraction (0.2 = 80..120 %); 0 switches it off
    public const float LavaPulseStrength = 0.2f;

    // --- Oil (test-fragment.glsl's oil branch, uOil*): an almost opaque, near-black surface. Where it lies thinner than
    // OilEdgeDepthBlocks over its bed it shows OilEdgeColor (sRGB) instead of its tile; OilSheenStrength is its faint
    // thin-film tint in the sky's light; OilNormalScale steepens its calm swell (OilWaveHeight) for the sheen and the
    // highlights, which it catches from the lights near it like the lava crust (OilCatchLight*). ---
    public static readonly Vector3 OilEdgeColor = new(0.36f, 0.22f, 0.11f);
    public const float OilEdgeDepthBlocks = 0.7f;
    public const float OilSheenStrength = 0.07f;
    public const float OilNormalScale = 10f;
    public const float OilCatchLightStrength = 0.7f;
    public const float OilCatchLightPower = 64f;

    // --- The sun mirrored in water and oil (test-fragment.glsl, SunOnFluid): a crisp disc that fine ripples
    // break into shards. FluidSunStrength is its brightness as a multiple of the direct sun, the radius how wide
    // the disc is in the mirror (well over the real sun's, to be seen); the ripples are how steep the fine
    // waves are: steeper scatters more, smaller shards over a wider patch ---
    public const float FluidSunStrength = 1.6f;
    public const float FluidSunRadiusRadians = 0.04f;
    public const float WaterSunRipple = 0.09f;
    public const float OilSunRipple = 0.13f;

    // --- Restoring water (the end of test-fragment.glsl's water branch, uRestoring*): water with a milky veil and a light of its
    // own. RestoringMilk is how much of the water behind the veil it hides, RestoringColor (sRGB) the veil and the calm
    // glow, RestoringLight (sRGB) the slow swirls on a pool and the bands running down a fall; RestoringGlow is their
    // strength and RestoringBloom the share of it that blooms. ---
    public static readonly Vector3 RestoringColor = new(0.42f, 0.84f, 0.70f);
    public static readonly Vector3 RestoringLight = new(1.0f, 0.93f, 0.64f);
    public const float RestoringMilk = 0.28f;
    public const float RestoringGlow = 0.42f;
    public const float RestoringBloom = 0.35f;

    // --- Lava stirs (LavaStir, LavaStirSystem, LavaStirField; uLavaStir* in test-vertex.glsl and test-fragment.glsl):
    // what moves in the lava (the Magma Elemental) heaves its surface, drags its texture and tears its crust. At most
    // LavaStirMax at once (const MaxLavaStirs in both shaders); only lava within LavaStirLevelBlocks of a stir's own
    // height takes it, and one farther than LavaStirViewBlocks from the eye is not uploaded. A lifted surface stops
    // LavaStirCeiling short of its cell's top (the vertex shader's clamp), so it never stands over footing level with
    // the cell and no seam opens there (ReflectionCull need not count the lift: it stays under the cell top its chunk
    // already records). The dragged texture cycles
    // LavaStirDragCyclesPerSecond times a second between two copies, each texel showing one of them, so nothing
    // blends; LavaStirGradientScale turns a stir's slope into the tilt the catch-light sees; the skin breaks into
    // plates of LavaStirCrustColor and LavaStirCrustDarkColor with tears of LavaStirHotColor between them: sRGB, the
    // lava tile's own palette as the tile stores it (the glow shows #b6a221 as #ffc928, #3d3540 as #37303a and
    // #28222c as #241f28: LavaGlow), because they are mixed in before the glow. ---
    public const int LavaStirMax = 16;
    public const float LavaStirLevelBlocks = 1.5f;
    public const float LavaStirViewBlocks = 96f;
    public const float LavaStirCeiling = 0.005f;
    public const float LavaStirDragCyclesPerSecond = 0.45f;
    public const float LavaStirGradientScale = 1.5f;
    public static readonly System.Numerics.Vector3 LavaStirHotColor = new(0xb6 / 255f, 0xa2 / 255f, 0x21 / 255f);
    public static readonly System.Numerics.Vector3 LavaStirCrustColor = new(0x3d / 255f, 0x35 / 255f, 0x40 / 255f);
    public static readonly System.Numerics.Vector3 LavaStirCrustDarkColor = new(0x28 / 255f, 0x22 / 255f, 0x2c / 255f);

    // --- Ore highlight (test-fragment.glsl) ---
    /// <summary>
    /// Scale on the ore sun highlight (uOreSpecScale). The highlight is added in linear light,
    /// where the sRGB encode lifts a small add on the near-black ore body far more than the same
    /// add did in display space before linear lighting; at full strength the broad lobe washed
    /// coal's specks into gray. 0.1 matches the pre-linear look side by side.
    /// </summary>
    public const float OreSpecLinearScale = 0.1f;

    // --- Ore glint (test-fragment.glsl, OreGlint) ---
    /// <summary>
    /// Brightness of an ore sparkle at its peak, as a multiple of the direct sun in the ore's own hue
    /// (uOreGlint): faint, so it blends into the ore instead of sitting on it. 0 switches the term off.
    /// </summary>
    public const float OreGlintStrength = 0.25f;
    /// <summary>Material mask (the material atlas alpha) a sparkle's center needs to count as an ore
    /// grain: the stone around the grains never sparkles.</summary>
    public const float OreGlintGrainMask = 0.5f;
    /// <summary>Share of the texels that are sparkle centers at all.</summary>
    public const float OreGlintDensity = 0.03f;
    /// <summary>Share of its cycle a sparkle is lit, split evenly over its three frames (dot, plus,
    /// plus without its center); dark for the rest.</summary>
    public const float OreGlintActiveShare = 0.12f;
    /// <summary>Shortest and longest sparkle cycle, in seconds; each center hashes its own between.</summary>
    public const float OreGlintPeriodMinSeconds = 3f;
    public const float OreGlintPeriodMaxSeconds = 7f;
    /// <summary>How far a sparkle's color leans from the ore's hue toward white (0 the pure hue).</summary>
    public const float OreGlintWhiteMix = 0.25f;
    /// <summary>Distances from the eye, in blocks, over which the glint fades out, before a 32 px
    /// texel turns subpixel and a glint would only shimmer.</summary>
    public const float OreGlintFadeNearBlocks = 12f;
    public const float OreGlintFadeFarBlocks = 28f;

    // --- Snow sparkle (test-fragment.glsl) ---
    /// <summary>
    /// Brightness of a snow glint (uSnowSparkle), as a multiple of the direct sun: the sun
    /// mirrored by one ice-crystal facet, added in linear light. A glint is a single texel, so
    /// unlike the ore highlight's broad lobe it cannot wash a face gray, and it is meant to reach
    /// white. Sunlit snow already sits past the tonemap clip for most of the day (the sun's linear
    /// gain is ~2.7 at noon), so the glints read only where it does not: a low sun, whose n.l on
    /// the flat tops is small. 0 switches the term off.
    /// </summary>
    public const float SnowSparkleStrength = 1.5f;
    /// <summary>Share of the snow tile's texels that carry a glinting facet at all (uSnowSparkleDensity).</summary>
    public const float SnowSparkleDensity = 0.15f;

    // --- Leaf backlight (test-fragment.glsl, LeafBacklight) ---
    /// <summary>
    /// Brightness of the light a leaf lets through when it stands between the eye and the sun, as a
    /// multiple of the direct sun on its tinted albedo (uLeafBacklight). 0 switches the term off.
    /// </summary>
    public const float LeafBacklightStrength = 0.9f;
    /// <summary>Exponent of the backlight's lobe around the sun: higher keeps the glow closer to the
    /// sun's direction (6 is about half strength 25 degrees off it).</summary>
    public const float LeafBacklightPower = 6f;
    /// <summary>How far toward the sun, in blocks, the shadow map is read to decide whether sunlight
    /// reaches a leaf from behind: a crown thinner than this along the sun glows, a thicker one stays dark.</summary>
    public const float LeafBacklightReachBlocks = 1.5f;
    /// <summary>Tint of the transmitted light over the leaf's own albedo, authored in sRGB (warm).</summary>
    public static readonly Vector3 LeafBacklightTint = new(1f, 0.9f, 0.6f);

    // --- Grass wind shimmer (test-fragment.glsl, GrassShimmer) ---
    /// <summary>
    /// How much a shimmer band brightens the grass tops, as a share of their own light at a band's
    /// crest and a full gust (uGrassShimmer). 0 switches the term off.
    /// </summary>
    public const float GrassShimmerStrength = 0.5f;
    /// <summary>Distance between two shimmer bands along the wind, in blocks.</summary>
    public const float GrassShimmerWavelengthBlocks = 7f;
    /// <summary>Distance from the eye, in blocks, at which the shimmer starts to fade out.</summary>
    public const float GrassShimmerFadeNearBlocks = 48f;
    /// <summary>Distance from the eye, in blocks, past which there is no shimmer: a band a few blocks
    /// wide turns into shimmering pixels well inside the full-detail ring.</summary>
    public const float GrassShimmerFadeFarBlocks = 112f;

    // --- Sand wind ripples (test-fragment.glsl, SandRipple): stripes on the up faces of "windRipples" blocks ---
    /// <summary>
    /// How strongly the ripples shade the sand (uSandRipple): the largest share of its own lit color a
    /// ripple face gains or loses. 0 switches the term off.
    /// </summary>
    public const float SandRippleStrength = 0.62f;
    /// <summary>Crest to crest distance of the ripples along the wind, in blocks.</summary>
    public const float SandRippleWavelengthBlocks = 1.75f;
    /// <summary>Share of a ripple's wavelength on its long, gentle windward side; the rest is the short lee.</summary>
    public const float SandRippleStossShare = 0.7f;
    /// <summary>How far, in blocks, the slow meander noise shifts a ripple along the wind, so the crests curve.</summary>
    public const float SandRippleMeanderBlocks = 2.6f;
    /// <summary>Share of the shading that is the sun-free crest-light, trough-dark term (the rest follows the sun).</summary>
    public const float SandRippleAmbientShare = 0.4f;
    /// <summary>The downwind direction the ripples lie across, in the xz plane (the sand sea's wind, TerrainErg).</summary>
    public static readonly Vector2 SandRippleWind = new(0.8f, 0.6f);
    /// <summary>Distance from the eye, in blocks, at which the ripples start to fade out.</summary>
    public const float SandRippleFadeNearBlocks = 56f;
    /// <summary>Distance from the eye, in blocks, past which there are no ripples (a stripe turns subpixel).</summary>
    public const float SandRippleFadeFarBlocks = 150f;

    // --- Ice glint (test-fragment.glsl, IceGlint) ---
    /// <summary>
    /// Brightness of the sun highlight on ice, as a multiple of the direct sun (uIceGlint), added in
    /// linear light. 0 switches the whole ice term off, the sky sheen included.
    /// </summary>
    public const float IceGlintStrength = 1f;
    /// <summary>Blinn exponent of the ice sun highlight: high, since ice is a smooth, flat face.</summary>
    public const float IceGlintShine = 96f;
    /// <summary>Share of the mirrored sky an ice face shows at a full graze (scaled by the Schlick fresnel).</summary>
    public const float IceSheenStrength = 0.6f;

    // --- Glass sheen (test-fragment.glsl, GlassSheen) ---
    /// <summary>
    /// Share of the mirrored sky a glass (or pane) face shows at a full graze, scaled by the Schlick
    /// fresnel and folded into the blend (uGlassSheen). 0 switches the term off.
    /// </summary>
    public const float GlassSheenStrength = 0.6f;

    // --- Forcefield (test-fragment.glsl, ForcefieldShimmer): the battle tower's roof dome ---
    /// <summary>Scale on the whole forcefield film's alpha (uForcefield). 0 switches the term off and the block shows its
    /// plain tile.</summary>
    public const float ForcefieldStrength = 1f;
    /// <summary>Alpha of the bare film seen head-on: barely there.</summary>
    public const float ForcefieldFilmAlpha = 0.01f;
    /// <summary>Alpha the film gains at a full graze (times the cube of 1 - |V.N|), so the dome's outline reads.</summary>
    public const float ForcefieldRimAlpha = 0.04f;
    /// <summary>Alpha of the honeycomb's edges inside one of the drifting patches where it shows.</summary>
    public const float ForcefieldHexAlpha = 0.05f;
    /// <summary>Alpha of the soft band that keeps rising up the dome, at its crest.</summary>
    public const float ForcefieldBandAlpha = 0.05f;
    /// <summary>Honeycomb cells per block along a face (the lattice spacing is its inverse).</summary>
    public const float ForcefieldHexCellsPerBlock = 2.5f;
    /// <summary>Distance, in blocks, where the honeycomb and the band start fading out, before a cell turns subpixel.</summary>
    public const float ForcefieldDetailFadeNearBlocks = 24f;
    /// <summary>Distance, in blocks, past which only the film and its rim are left.</summary>
    public const float ForcefieldDetailFadeFarBlocks = 72f;
    /// <summary>sRGB color of the film, standing in for an albedo under the shared light term, so the film dims at night
    /// and in shadow with everything round it.</summary>
    public static readonly Vector3 ForcefieldColor = new(0.6f, 0.85f, 1f);
    /// <summary>Linear brightness multiplier on <see cref="ForcefieldColor"/>: a little past a white face, so the film reads
    /// as light catching a sheet rather than paint.</summary>
    public const float ForcefieldGlow = 1.5f;

    // --- Wet albedo (test-fragment.glsl, SH-22) ---
    // Albedo multiplier on a submerged face below its own baked water surface. Dry faces beside or
    // above the water are never darkened: the old wet band tinted dry beach tops and banks.
    public const float WetDarken = 0.62f;

    // --- Biome tint (BiomeTint: grass and foliage color from climate) ---
    // sRGB target colors of a flat, fully lit tinted face, one palette per tint kind: three rows
    // along TerrainGenerator.Climate's wetness (0 = Dry, 0.5 = Mid, 1 = Wet), each with a cold
    // (warmth 0) and a warm (warmth 1) corner, interpolated piecewise (BiomeTint.PaletteSrgb).
    // Wetness 0.5 is the band between the dry and the semi-dry humidity ramps, so the Dry row sits
    // on frozen tundra and desert, the Mid row on steppe, savanna and the dry taiga edge, and the
    // Wet row on taiga and forest; the temperate band is the midpoint of each row's two corners.
    // Each Mid corner lies between its Dry and Wet corners on the red/green ratio but yellower
    // than their plain average, so the grass dries monotonically and the steppe and savanna read
    // as dry grassland rather than as a muted forest. At full wetness the grass midpoint
    // (70, 132, 77) lands near grass_top's measured mean, so near-spawn grass matches the
    // inventory icon. Every channel must stay under the ceiling BiomeTint.Gain reaches against
    // the gray tiles (about sRGB 183), which BiomeTintTests enforces.
    public static readonly Vector3 GrassColorColdDry = new Vector3(116f, 144f, 106f) / 255f;
    public static readonly Vector3 GrassColorColdMid = new Vector3(103f, 140f, 99f) / 255f;
    public static readonly Vector3 GrassColorColdWet = new Vector3(76f, 130f, 91f) / 255f;
    public static readonly Vector3 GrassColorWarmDry = new Vector3(151f, 154f, 68f) / 255f;
    public static readonly Vector3 GrassColorWarmMid = new Vector3(134f, 153f, 64f) / 255f;
    public static readonly Vector3 GrassColorWarmWet = new Vector3(71f, 149f, 62f) / 255f;
    // Foliage (leaves, spruce leaves): the same climate axes and rows, a little darker than the grass.
    public static readonly Vector3 FoliageColorColdDry = new Vector3(104f, 136f, 96f) / 255f;
    public static readonly Vector3 FoliageColorColdMid = new Vector3(90f, 134f, 88f) / 255f;
    public static readonly Vector3 FoliageColorColdWet = new Vector3(62f, 122f, 78f) / 255f;
    public static readonly Vector3 FoliageColorWarmDry = new Vector3(140f, 150f, 50f) / 255f;
    public static readonly Vector3 FoliageColorWarmMid = new Vector3(122f, 150f, 46f) / 255f;
    public static readonly Vector3 FoliageColorWarmWet = new Vector3(60f, 146f, 50f) / 255f;
    // The marsh row (wetness 2): a wetland's tint climate runs its wetness past the Wet row by its wetland weight
    // (TerrainGenerator.TintClimate), toward this darker olive green, so a swamp and a mangrove read murky beside
    // the forest around them, blending in across their fringe.
    public static readonly Vector3 GrassColorColdMarsh = new Vector3(70f, 90f, 52f) / 255f;
    public static readonly Vector3 GrassColorWarmMarsh = new Vector3(78f, 98f, 44f) / 255f;
    public static readonly Vector3 FoliageColorColdMarsh = new Vector3(52f, 76f, 44f) / 255f;
    public static readonly Vector3 FoliageColorWarmMarsh = new Vector3(58f, 84f, 36f) / 255f;
    // The sky palette (sky grass, the islands' tall grass): no climate, one axis, the sky frost weight
    // (SkyBiomes.FrostWeight, 0 deep in a meadow, 1 deep in a frost highland), from a soft, muted mint to
    // the frosted turf's cold gray-blue. Under the same Gain ceiling as the rows above.
    // The sky grass icon tiles are painted at the meadow end: keep the two in step.
    public static readonly Vector3 SkyGrassColorMeadow = new Vector3(78f, 114f, 91f) / 255f;
    public static readonly Vector3 SkyGrassColorFrost = new Vector3(98f, 124f, 136f) / 255f;
    // The sRGB gray every textureless tile averages to (the two supplied grass tiles measure 98.4
    // and 97.4, and every leaf tile is normalized to it), so the
    // one BiomeTint.Gain fits them all.
    public const float BiomeTintTextureGray = 98f / 255f;

    // --- Canopy wind (leaf-wave vertex shader) ---
    // Master strength of the leaf sway, 0 disables it; wavelengths and gusts live in
    // test-vertex.glsl next to the wave itself
    public const float LeafSwayStrength = 1f;

    // --- Leaf fringe (LeafFringe, the bushy canopy outline) ---
    // How far a fringe fin sticks out of its leaf face, in blocks: each face picks a hashed height in
    // [min, max] so the tufts along a canopy's side are uneven
    public const float LeafFringeHeightMin = 0.25f;
    public const float LeafFringeHeightMax = 0.45f;
    // How deep a fin roots behind its face, so it reads as growing out of the leaves (seen through
    // their holes) rather than glued onto them
    public const float LeafFringeInset = 0.3f;
    // Half the length of a fin along its face's diagonal, from the face center, in blocks: past the
    // face's corners (0.707) so the tufts spill over the canopy's edges. Must stay above
    // 0.5 / sin(45 deg - LeafFringeJitterDegrees) so a fin's every corner stays off its cell, and
    // with the height under ReflectionCull.MeshOverhangBlocks (LeafFringe.ReachBlocks).
    public const float LeafFringeHalfSpan = 1f;
    // How far each fin turns off its diagonal around the face normal, either way, in degrees: fins of
    // neighboring faces along one diagonal line would otherwise share a plane and z-fight where they overlap
    public const float LeafFringeJitterDegrees = 10f;

    // --- Grass skirt (GrassSkirt, the long blades hanging off a grass block's open sides) ---
    // How much of its tile the skirt draws from the top, which is also its length along the slope in blocks: the
    // rows the skirt tile fills (18 of 32)
    public const float GrassSkirtLength = 18f / 32f;
    // How far the skirt swings out from the block's side, in degrees off straight down
    public const float GrassSkirtDegrees = 22f;

    // --- Grass spread (TopSpread, turf lying on the tops of the blocks beside it) ---
    // How far from the eye a chunk still draws it, in blocks to the nearest point of its box. Measured at 1080p, on
    // against off: plain at 64, a few faint pixels at 88 to 112, none past that from any height
    public const float TopSpreadReachBlocks = 96f;

    // --- Face clusters (FaceCluster, what grows out of a block's open faces) ---
    // No part of a spike or a rock gets further from the face's center than this along either edge, so a cluster never
    // pierces a wall beside its face. Under half a block, with room for the root that starts behind the face.
    public const float ClusterHalfSpan = 0.46f;
    // How deep a piece roots behind its face, enough to bury the raised side of a leaning one's base
    public const float ClusterInset = 0.06f;
    // Brightness of a piece's root against its tip, on top of the face's ambient occlusion
    public const float ClusterRootShade = 0.7f;

    // --- Crystals (ClusterShape.Spikes) ---
    // A cluster is one lead spike and 2-5 companions. How big the lead is decides how the whole cluster reads: this
    // share of the faces grows a tall one, the next share a medium one and the rest stay low, so a wall of crystal
    // has peaks and quiet spots. Lengths and radii are in blocks.
    public const float CrystalTallShare = 0.35f;
    public const float CrystalMediumShare = 0.4f;
    public const float CrystalTallLengthMin = 0.54f;
    public const float CrystalTallLengthMax = 0.68f;
    public const float CrystalMediumLengthMin = 0.36f;
    public const float CrystalMediumLengthMax = 0.5f;
    public const float CrystalLowLengthMin = 0.24f;
    public const float CrystalLowLengthMax = 0.32f;
    // The lead's radius is this share of its length plus a base, so a long spike is slimmer for its size
    public const float CrystalRadiusBase = 0.075f;
    public const float CrystalRadiusPerLength = 0.12f;
    // Companions, as shares of the lead's length and radius
    public const int CrystalCompanionsMin = 2;
    public const int CrystalCompanionsMax = 5;
    public const float CrystalCompanionLengthMin = 0.45f;
    public const float CrystalCompanionLengthMax = 0.8f;
    public const float CrystalCompanionRadiusMin = 0.6f;
    public const float CrystalCompanionRadiusMax = 0.85f;
    // How far from the face's center a spike roots, and the sine of how far it leans: the lead stands near the middle
    // and almost straight, the companions ring it and lean outward
    public const float CrystalLeadOffsetMax = 0.09f;
    public const float CrystalLeadLeanMax = 0.18f;
    public const float CrystalCompanionOffsetMin = 0.2f;
    public const float CrystalCompanionOffsetMax = 0.34f;
    public const float CrystalCompanionLeanMin = 0.2f;
    public const float CrystalCompanionLeanMax = 0.5f;
    // A spike at least this long is a tapering shaft with a point, a shorter one a plain point; the point starts at this
    // share of the length, where the shaft has narrowed to this share of its radius
    public const float CrystalShaftLength = 0.26f;
    public const float CrystalShoulderShare = 0.68f;
    public const float CrystalShoulderRadius = 0.8f;
    // Length of the item model's spikes (icon, drop, hand) against the world's
    public const float CrystalItemScale = 0.65f;

    // --- Ore rocks (ClusterShape.Rocks) ---
    // How many a face carries is what ores cost, since they are all over the cave walls: every face has a big rock and a
    // second one, this share a third, and this share of all faces (counted within the third's) a fourth. To make a cave
    // full of ore cheaper, lower the fourth's share first, then the third's.
    public const float RockThirdShare = 0.6f;
    public const float RockFourthShare = 0.15f;
    // Radius of the big rock in blocks, and each further rock's as a share of the one before it, so no two are alike.
    // The rock tile's side strips are 8 texels wide: at most a quarter block to a side at the base
    public const float RockRadiusMin = 0.225f;
    public const float RockRadiusMax = 0.25f;
    public const float RockShrinkMin = 0.6f;
    public const float RockShrinkMax = 0.7f;
    // How far a rock stands out: a base and a share of its radius, of which a hash takes some off. The biggest stays
    // under a fifth of a block, and every rock is wider than it is tall
    public const float RockHeightBase = 0.035f;
    public const float RockHeightPerRadius = 0.62f;
    public const float RockHeightJitterMin = 0.8f;
    // The flat top's radius against the base's, and how far in a corner may sit, as a share of the radius
    public const float RockTopShareMin = 0.66f;
    public const float RockTopShareMax = 0.8f;
    public const float RockUneven = 0.3f;
    // How far off the face's center the big rock sits along each edge, the sine a rock tilts by at most (its raised side
    // must stay buried, see ClusterInset), and how many places a smaller one tries before it overlaps another
    public const float RockBigOffsetMax = 0.16f;
    public const float RockLeanMax = 0.13f;
    public const int RockPlaceTries = 6;
}
