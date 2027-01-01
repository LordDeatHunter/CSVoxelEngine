#version 460 core
// World surface shading. Opaque terrain gets atlas color, baked voxel light, a directional
// sun with shadow-map lookup, torch light and point lights, then fog.
//
// Water (flagged by vertex alpha 254) is a small physical model instead of a tint. Its normal
// is the analytic slope of the same wave sum the vertex shader displaces by, so the shading
// ripples far more than the geometry does. What lies behind the surface is read out of a copy
// of the frame taken just before the water pass (uSceneColor/uSceneDepth), offset sideways
// along the wave normal for refraction; the distance from the surface to what that copy saw
// is how thick the water is, and Beer-Lambert absorption over that thickness plus an
// in-scattered water color is what makes shallows read clear and depth read teal; where that
// thickness runs out against a block or a bank a thin foam band rises. The planar
// reflection is mixed in by a Schlick fresnel, so the surface is transparent underfoot and a
// mirror at a graze. Opaque faces that look into water (bit 3 of the packed normal) get the
// caustic net on top, projected back up the sun direction to the sea plane.
// Seen from below (a per-fragment side test against the face normal, not the sea plane, since
// a pond stands above sea level) the surface is a Snell window: the scene copy is shown through
// it distorted by the wave normal, and the inside fresnel, scaled down by uWaterUnderMirror so
// the world above stays readable past the critical angle too, mixes in a screen-space mirror of
// the water body below (the sea-level mirror is never valid from that side). The underwater fog
// charges only the wet part of a view ray (WetShare), so what stands above the surface is not
// fogged over its whole distance.
in vec4 fColor;
in vec2 fTexCoord;
flat in uint fLayer;
in float fSun;
in float fBlock;
in vec3 fNormal;
flat in vec3 fTangent;
flat in vec3 fBitangent;
in vec3 fWorldPos;
in float fSubmerged;
// Baked fluid surface (Vertex.WaterSurface) above a submerged face.
flat in float fWaterSurfaceY;
in vec3 fWaterFlow; // flow xy * strength, z = falling, 2..3 = a fraying fall (fluid quads only; see test-vertex.glsl)
flat in float fAlpha; // per-draw fade from the vertex stage: a uniform cannot vary inside one multi-draw
#ifdef CHUNK_DRAW
const float fThrown = 0.0; // no chunk or LOD mesh holds thrown fluid
#else
in float fThrown; // fluid thrown up by a splash: 1 + how far it has torn into foam, else 0 (Vertex.Thrown)
#endif
flat in float fTintGain; // BiomeTint.Gain on a biome-tinted face (Vertex.Normal bit 4), else 1
flat in float fSwayFlag; // 1 on a leaf-sway face (Vertex.Normal bit 5: leaves, rooted plants), else 0

// One slice per block tile; UVs are tile-local and REPEAT across merged quads.
uniform sampler2DArray uTextureAtlas;
// Index-parallel to uTextureAtlas: RGB a tangent-space normal, A a metallic multiplier. Only
// the reflective tiles have real art here; every other slice is flat and fully permissive.
uniform sampler2DArray uMaterialAtlas;
// Entries in the tile-material buffer below, and the switch for the whole reflective path:
// it stays 0 wherever that buffer is not bound (DevStudio), so the buffer is never read.
uniform int uMaterialCount;
// Emissive textures (EmissiveTerm is the twin): what glows, picked per draw by uEmissiveMode -
// 0 nothing, 1 the tile table (the tile's strength in uTileMaterials[layer].w, its mask in
// uEmissiveAtlas, index-parallel to uTextureAtlas, red channel), 2 this draw's own mask
// (uEmissiveMask, layer 0, red channel) at uEmissiveStrength: an item sprite or an entity skin,
// 3 hot metal: the heat look in place of the lit color, glowing at uEmissiveStrength.
// RenderManager.SetDrawUniforms picks it from what is bound on unit 0; the chunk program is
// always 1. A glowing texel adds its color times mask times strength, unlit, and writes it to
// the glow buffer.
uniform sampler2DArray uEmissiveAtlas;
uniform sampler2DArray uEmissiveMask;
uniform int uEmissiveMode;
uniform float uEmissiveStrength;
uniform float uOreSpecScale;  // SurfaceShadingConfig.OreSpecLinearScale
// Ore glint (OreGlint is the twin): the glint strength (0, the default, switches it off); the
// material mask a sparkle's center needs to count as an ore grain, the share of texels that carry a
// sparkle, the share of its cycle a sparkle is lit and how far its color leans from the ore's hue
// toward white; the shortest and longest cycle in seconds; the distance fade.
uniform float uOreGlint;
uniform vec4 uOreGlintShape;
uniform vec2 uOreGlintPeriod;
uniform vec2 uOreGlintFade;
// Snow glints: the snow tile's atlas slice, the glint strength (0, the default and the
// DevStudio's, switches the term off) and the share of texels carrying a glinting facet.
uniform float uSnowLayer;
uniform float uSnowSparkle;
uniform float uSnowSparkleDensity;
// Leaf backlight (LeafBacklight is the twin): the strength (0, the default and the DevStudio's,
// switches it off), the exponent of the lobe around the sun, how far toward the sun the
// light-through test looks, in blocks, and the linear tint of the light a leaf lets through.
uniform float uLeafBacklight;
uniform float uLeafBacklightPower;
uniform float uLeafBacklightReach;
uniform vec3 uLeafBacklightTint;
// Grass wind shimmer (GrassShimmer is the twin): the strength (0, the default and the
// DevStudio's, switches it off), the band wavelength in blocks and the distance fade window.
uniform float uGrassShimmer;
uniform float uGrassShimmerWavelength;
uniform float uGrassShimmerFadeNear;
uniform float uGrassShimmerFadeFar;
// Sand wind ripples (SandRipple is the twin): the strength (0, the default and the DevStudio's,
// switches it off), the atlas slices of the "windRipples" tiles (-1 for an unused slot), the shape
// (x wavelength in blocks, y windward share, z meander in blocks, w ambient share), the downwind
// direction and the distance fade window.
uniform float uSandRipple;
uniform vec4 uSandRippleLayers;
uniform vec4 uSandRippleReach; // how far a slice may lie from each of those and still be that tile (a sheet's nine)
uniform vec4 uSandRippleShape;
uniform vec2 uSandRippleWind;
uniform vec2 uSandRippleFade;
// Ice glint (IceGlint is the twin): the ice tile's atlas slice, the sun highlight's strength (0, the
// default and the DevStudio's, switches the whole term off), its Blinn exponent and the share of
// the mirrored sky a face takes at a full graze.
uniform float uIceLayer;
uniform float uIceGlint;
uniform float uIceShine;
uniform float uIceSheen;
// Glass sheen (GlassSheen is the twin): the glass tile's atlas slice (glass blocks and panes share
// it) and the share of the mirrored sky a face takes at a full graze; 0, the default and the
// DevStudio's, switches it off.
uniform float uGlassLayer;
uniform float uGlassSheen;
// Forcefield (ForcefieldShimmer is the twin): the forcefield tile's atlas slice (the battle tower's roof dome), the film's
// strength (0, the default and the DevStudio's, leaves the plain tile), its linear color (lit like an albedo), the alpha weights
// (x the bare film, y the rim at a graze, z the honeycomb, w the rising band), honeycomb cells per block and the
// distance window the honeycomb and the band fade out over.
uniform float uForcefieldLayer;
uniform float uForcefield;
uniform vec3 uForcefieldColor;
uniform vec4 uForcefieldTerms;
uniform float uForcefieldCells;
uniform vec2 uForcefieldFade;
// The tower's end (ForcefieldDissolve is the twin): where the altar's beam struck the film and the seconds since (negative:
// not struck); the farthest film's distance from there and how far the dissolve has come (1 = all gone); the light's linear
// color; x the rings' speed, y their spacing, z their alpha, w the share of the dissolve a cell glows before it goes; and
// x the lit film's alpha, y its honeycomb's, z how ragged the dissolve is.
uniform vec4 uForcefieldHit;
uniform vec2 uForcefieldDissolve;
uniform vec3 uForcefieldLight;
uniform vec4 uForcefieldRings;
uniform vec3 uForcefieldCharge;
// The leaf sway's wind (test-vertex.glsl): downwind direction * WindLean and the gusts' traveled
// offset; the grass shimmer rolls its bands along it.
uniform vec2 uWind;
uniform vec2 uWindOffset;
// How reflective each atlas slice is: (metallic, roughness, normalStrength, unused). Keyed by
// tile rather than by block, which is what keeps this feature off the vertex entirely - fLayer
// already rides every vertex. See TileMaterials.
layout (std430, binding = 1) readonly buffer TileMaterialBuffer { vec4 uTileMaterials[]; };
uniform float uFlash;
#ifdef CHUNK_DRAW
// A chunk is never hurt, tinted or a champion
const float bodyHitFlash = 0.0;
const vec4 bodyStatusTint = vec4(0.0);
const vec4 bodyChampionAura = vec4(0.0);
const vec4 bodyGold = vec4(0.0);
const float bodyLitShare = 1.0;
#else
// The per-body look, handed over by the vertex stage from the per-draw uniforms or the draw's instance record
// (test-vertex.glsl): the hit flash; a mob's status-effect tint (rgb a linear color, a its mix weight, 0 = none); a
// champion mob's aura (MobPasses.ChampionAuraOf: rgb its trait's linear color, a its strength, 0 = none).
flat in float fHitFlash;
flat in vec4 fStatusTint;
flat in vec4 fChampionAura;
// Its decay (Decay below)
flat in vec4 fWither;
flat in vec4 fDissolve;
flat in vec4 fEdge;
flat in float fOvergrowth;
in float fTip;
#define bodyHitFlash fHitFlash
#define bodyStatusTint fStatusTint
#define bodyChampionAura fChampionAura
// The magnifying glass's chests (RenderManager.SetDrawFilter), plain per-draw uniforms the instanced path never sets: a
// light-free gold on those with a match (rgb a linear color, a its share, 0 = none) and the share of its lit color one
// without a match keeps (1 = all)
uniform vec4 uGold;
uniform float uLitShare;
#define bodyGold uGold
#define bodyLitShare uLitShare
#endif
// The gold's share where the texel is black (ChestConfig.FilterGoldFloor); declared in both variants, since the
// chunk variant still compiles the (constant-false) gold branch
uniform float uGoldFloor;
uniform float uAlphaCutoff;
uniform float uTime;
uniform vec3 uSunDir;
uniform vec3 uSunColor;
uniform float uSunIntensity;
uniform vec3 uAmbient;
// Ambient a downward face sees (RenderManager.GroundAmbientOf(uAmbient))
uniform vec3 uGroundAmbient;
// Light a realm layer gives every fragment whatever the sky reaches (hell's ember glow, LayerClimate.HellGlow):
// zero everywhere else
uniform vec3 uRealmGlow;
// The underground jungle, by how far the eye is in it (CaveClimate): the light its water gives off, and the color its
// greens turn to at their own brightness (rgb, a = the share). Zero anywhere else.
uniform vec3 uCaveWaterGlow;
uniform vec4 uCaveFoliage;
// The least light the wearer of a night vision visor sees anything in (Effects/Lighting/NightVision): zero without them
uniform vec3 uNightVision;
// The light the hazy air of the sky realm throws back under its islands, and the height it starts at (x) and
// one over the blocks it comes in over (y): zero below, so the surface and its caves never see it
uniform vec3 uSkyFloor;
uniform vec2 uSkyFloorRise;
// The block-light color arrives per vertex (test-vertex.glsl, decoded from the palette)
in vec3 fBlockTint;
uniform float uTorchIntensity;
uniform vec3 uFogColor;
uniform float uFogNear;
uniform float uFogFar;
// Where the fog's haze part ends, and its share: FogAmount
uniform float uFogHazeFar;
uniform float uFogHazeShare;
uniform vec3 uCameraPos;
// The sky dome's palette (SkyPalette), for fog that matches the dome in the view direction.
uniform vec3 uSkyZenith;
uniform vec3 uSkyHorizon;
uniform vec3 uSkyGlow;
uniform vec4 uSkyShape;       // x horizon band, y haze width, z haze strength, w glow exponent
uniform vec4 uSkyDeep;        // rgb the color far below the horizon, a its share there: 0 but among the sky islands
// 0 dry, 1 fully underwater/in lava: blends the dome-sampled fog back to the flat uFogColor.
uniform float uFogWet;
// Deep-water darkness (DeepWaterFog): how much the wet fog color is dimmed per channel with the
// eye's depth below the water surface; 0 (dry, in lava, and the DevStudio's default) leaves it.
uniform vec3 uDeepWaterDim;
// The path-aware underwater fog (UnderwaterPath is the twin). All inert while uUnderwater is 0
// (dry, in lava, the DevStudio): the world Y of the water surface over the eye, the fog range
// (near, far) of the air above it, and how much that water is open sea (OpenWater: 0 a pond, 1 a
// sea), which shades the fog by the view direction with uOceanFogShade (looking down, looking
// up, the |dir.y| where the shade reaches those ends).
uniform float uEyeSurfaceY;
uniform vec3 uDryFog;
uniform float uOpenWater;
uniform vec3 uOceanFogShade;
uniform int uNumPointLights;
uniform vec3 uPointPos[8];
uniform vec3 uPointColor[8];
// Point lights from index uFireLightStart on are fires (campfires, lit kilns) and get a
// bounded range window; 0 range (a program that never sets it) leaves every light unwindowed.
uniform int uFireLightStart;
uniform float uFireLightRange;
uniform sampler2DShadow uShadowMap;
uniform mat4 uLightViewProj;
uniform sampler2D uReflectionMap;
uniform mat4 uReflViewProj;
uniform float uReflValid;
uniform float uClipY;
uniform float uShadowStrength;
uniform float uShadowTexel;
uniform float uShadowWorldTexel;
uniform float uShadowSoftness;
uniform float uShadowNormalOffset;
uniform float uShadowBiasTexels;
uniform float uShadowBiasScale;
// The far cascade: a coarse, silhouette-only box sampled where the near box fades out. Two maps of it, drawn for two
// moments, blended by uShadowFarBlend (the newer one's share), so far shadows glide with the sun (FarShadowMaps).
uniform sampler2DShadow uShadowMapFar;
uniform sampler2DShadow uShadowMapFarNext;
uniform mat4 uLightViewProjFar;
uniform mat4 uLightViewProjFarNext;
uniform float uShadowFarBlend;
uniform float uShadowWorldTexelFar;
uniform float uShadowBiasScaleFar;
// Cloud shadows: an R8 coverage map baked from CloudField's level grid (unit 8), the cloud
// layer's base height, the field size and this frame's drift. uCloudShadowStrength 0 (the
// default, and the DevStudio's) switches the whole path off.
uniform sampler2D uCloudShadowMap;
uniform float uCloudShadowStrength;
uniform float uCloudHeight;
uniform float uCloudField;
uniform vec2 uCloudDrift;

// The frame as it stood just before the water pass: color to refract, depth to measure the
// water's thickness with. Plain samplers, no compare mode - uSceneDepth is read for its value.
uniform sampler2D uSceneColor;
uniform sampler2D uSceneDepth;
uniform vec2 uInvViewport;
uniform mat4 uInvViewProj;
// The same frame's forward view-projection: the SSR march projects its steps through it.
uniform mat4 uSceneViewProj;
// Screen-space reflection for water the planar mirror cannot serve. uWaterSsrMode is 0 (off:
// reflections disabled, or nothing near to reflect in), 1 (blend in by the surface's distance
// from the mirror plane uWaterPlaneY) or 2 (the mirror is invalid this frame: SSR everywhere).
uniform float uWaterSsrMode;
uniform float uWaterPlaneY;
uniform int uWaterSsrSteps;
uniform float uWaterSsrStepStart;
uniform float uWaterSsrStepGrowth;
uniform float uWaterSsrThickness;   // hit tolerance behind the depth buffer, in current steps
uniform float uWaterSsrPlaneNear;
uniform float uWaterSsrPlaneFar;
// The shadow strength before the underwater fade: the caustics still want crisp sun shadows
// even once the diffuse has stopped using them.
uniform float uShadowStrengthDry;
uniform float uUnderwater;
uniform float uWaterNormalScale;
uniform float uWaterRefractStrength;
// Multiplies the refraction offset for a face seen from behind: the Snell window squeezes the
// whole sky into ~97 degrees, so the same wave tilt swings the view through it further.
uniform float uWaterWindowRefract;
// How much of the physical inside reflection the underside of the surface keeps: below 1 the
// world above shows through the whole underside rather than only inside the Snell window.
uniform float uWaterUnderMirror;
// What the water does to the world seen up through the surface: rgb multiplies it (the water's
// blue cast), a mixes that much of the fog color over it (the haze of the water under the surface).
uniform vec4 uWaterUnderHaze;
// Past the critical angle the refraction offset from behind shrinks to this share: the far
// shore sits in a thin band there, and the full window offset tears it into ribbons.
uniform float uWaterUnderGrazeRefract;
// Water's index of refraction over air's. The window's critical angle and the total internal
// reflection past it both follow from it; it is physics, not tuning, hence not a uniform.
const float WaterEta = 1.333;
uniform vec3 uWaterAbsorb;
uniform vec3 uWaterScatter;
uniform float uWaterCausticStrength;
// Wet albedo (SH-22): a submerged face darkens its albedo by uWetDarken, but only below its
// own baked water surface, so dry ground beside or above the water keeps its color.
uniform float uWetDarken;
uniform float uWaterFancyNear;
uniform float uWaterFancyFar;
uniform float uWaterSceneStale;   // 1 while the scene copy is not this frame's: water keeps to its far look, which reads none
uniform float uWaterFlowStretch;  // fraction of the along-flow slope damped at full strength
uniform float uWaterFlowScroll;   // blocks/s the ripples travel at full strength
uniform float uWaterFlowPeriod;   // seconds per flow-map phase; 0 turns the flow map off
uniform float uWaterFallScroll;   // blocks/s the streaks run down a falling face
uniform float uWaterFallStreak;   // tangent tilt of the falling streaks; 0 turns them off
// Shore foam: the view-ray water depth at which the band ends (0, the default and the
// DevStudio's, turns it off), its opacity at the contact line and its linear albedo.
uniform float uWaterFoamWidth;
uniform float uWaterFoamStrength;
uniform vec3 uWaterFoamColor;
// Sun glitter (WaterGlitter is the twin): the sparkle strength as a multiple of the direct sun (0,
// the default and the DevStudio's, switches it off), glitter cells per block, the share of cells
// holding a sparkle, the facets' tilt off the wave normal in radians, how many times a second each
// cell re-rolls its facet, and the distance fade window.
uniform float uWaterGlitter;
uniform float uWaterGlitterCells;
uniform float uWaterGlitterDensity;
uniform float uWaterGlitterTilt;
uniform float uWaterGlitterRate;
uniform vec2 uWaterGlitterFade;
// The sun mirrored in a fluid (SunOnFluid, SurfaceShadingConfig.FluidSun*): its brightness as a multiple of the direct sun (0,
// the default, switches it off) and the mirrored disc's angular radius in radians
uniform vec2 uFluidSun;
// How steep the fine ripples that break it up are: water, oil
uniform vec2 uFluidSunRipple;
// Splash ripples (RippleField packs them, RippleWave is the twin of their shape): the wave packets
// spreading from where bodies crossed the surface this frame, nearest the eye first. Shape = center
// x, surface y, center z, leading edge radius in blocks; wave = peak slope, wavelength in blocks,
// seed, phase in cycles. uRippleTrain = the train's length, its lead ahead of the edge and its rise
// behind it (all in wavelengths) and the chirp; uRippleLevel = how far a surface may stand from the
// ripple's own and still take it. A count of 0 (the default and the DevStudio's) costs nothing.
const int MaxRipples = 16;   // == ParticleConfig.RippleShaded
uniform int uRippleCount;
uniform vec4 uRippleShape[MaxRipples];
uniform vec4 uRippleWave[MaxRipples];
uniform vec4 uRippleTrain;
uniform float uRippleLevel;
// Average opaque color of the leaves tile, for LOD foliage below: far crowns are
// drawn opaque (no cutout holes) and transparent texels fall back to this.
uniform vec3 uLodLeafColor;
// Atlas slice of the lava tile: fluid fragments on this layer glow instead of refracting.
uniform float uLavaLayer;
// The water tile's layer: its sheet's alpha is the net of light on whatever lies under any water (Caustics)
uniform float uWaterLayer;
// Oil (blocks/fluids/oil.json): its tile's layer, and the look of its calm, almost opaque surface (SurfaceShadingConfig.Oil*):
// the brown its thin edge shows (linear) and how deep that edge reaches, the strength of its faint thin-film sheen,
// its swell's normal steepness and the highlights it catches from the lights near it
uniform float uOilLayer;
uniform float uThrownDepth; // blocks of water a skin of thrown water colors as (WaterRenderConfig.ThrownDepthBlocks)
uniform vec3 uOilEdgeColor;
uniform float uOilEdgeDepth;
uniform float uOilSheen;
uniform float uOilNormalScale;
uniform float uOilCatchLight;
uniform float uOilCatchPower;
// Restoring water (blocks/garden/restoring_water.json, SurfaceShadingConfig.Restoring*): its tile's layer, the colors of its veil
// and of the light moving in it (linear), and how milky it is, how strong that light is and how much of it blooms
uniform float uRestoringLayer;
uniform vec3 uRestoringColor;
uniform vec3 uRestoringLight;
uniform vec3 uRestoringLook;
// uSheets holds the block-atlas layer, first animation layer and pattern span. uSheetPlay holds frame count
// and fps. Each frame occupies span * span consecutive layers, row by row (TextureSheet.LayerOf).
const int MaxSheets = 64;   // == SheetUniforms.MaxSheets
uniform sampler2DArray uSheetAtlas;
uniform sampler2DArray uSheetOverflow;
uniform int uSheetCount;
uniform vec4 uSheets[MaxSheets];
uniform vec4 uSheetPlay[MaxSheets];
// The water tile over the water's own look (WaterRenderConfig.WaterFilm*): its strength, and its share seen from below
uniform vec2 uWaterFilm;
uniform float uLavaNormalScale;  // slope-to-normal gain of the lava swell (SurfaceShadingConfig.LavaNormalScale)
uniform float uLavaCatchLight;   // strength of the point-light catch-light on lava
uniform float uLavaCatchPower;   // Blinn exponent of that catch-light
// How far the lava glow breathes above and below its own brightness on the slow noise field
// (LavaPulse is the twin); 0, the default and the DevStudio's, switches it off.
uniform float uLavaPulse;
// Share of the lava's own glow that goes into the glow buffer the bloom blurs
// (PostProcessConfig.LavaBloomShare): a pool fills much of the screen, so only part of it blooms.
uniform float uLavaBloom;

out vec4 FragColor;
// The glow buffer (RenderTargets.GlowTex): the light this fragment emits, which BloomRenderer blurs
// and adds back. Written with the color's alpha, so every blend mode treats it like the color: an
// opaque fragment replaces the glow behind it, a blended one fades it. Fogged with the color.
// Only a draw buffer while the world passes have it on (RenderTargets.SetGlowWrites); the mirror,
// shadow and DevStudio targets have no attachment 1 and drop it.
layout (location = 1) out vec4 FragGlow;

// Exact piecewise sRGB transfer functions (post-fragment.glsl's LinearToSrgb and the
// ColorSpace twins), used only by the fog mix below.
vec3 LinearToSrgb(vec3 c)
{
    c = max(c, 0.0);
    vec3 lo = c * 12.92;
    vec3 hi = 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055;
    return mix(hi, lo, lessThanEqual(c, vec3(0.0031308)));
}

vec3 SrgbToLinear(vec3 c)
{
    vec3 lo = c / 12.92;
    vec3 hi = pow((c + 0.055) / 1.055, vec3(2.4));
    return mix(hi, lo, lessThanEqual(c, vec3(0.04045)));
}

// Hot metal (HeatLook is the twin; test-fragment.glsl and ui-fragment.glsl carry this block verbatim), in sRGB: the texel's
// own brightness picks its heat, dull red through orange to yellow, a slow shimmer creeps over the texels, and a share of
// the metal's hue stays, so copper and silver are told apart while they glow.
float HeatShimmer(vec2 texel, float time)
{
    return sin(time * 1.3 + texel.x * 0.35 + texel.y * 0.5) * 0.6 + sin(time * 2.1 - texel.x * 0.6 + texel.y * 0.27) * 0.4;
}

vec3 HeatRamp(float heat)
{
    const vec3 dull = vec3(0.30, 0.05, 0.03);
    const vec3 red = vec3(0.78, 0.17, 0.05);
    const vec3 orange = vec3(0.97, 0.50, 0.12);
    const vec3 yellow = vec3(1.0, 0.90, 0.52);
    if (heat < 0.35) return mix(dull, red, heat / 0.35);
    if (heat < 0.7) return mix(red, orange, (heat - 0.35) / 0.35);
    return mix(orange, yellow, (heat - 0.7) / 0.3);
}

vec3 HeatLook(vec3 srgb, vec2 texel, float time)
{
    float bright = dot(srgb, vec3(0.2126, 0.7152, 0.0722));
    float heat = clamp(bright + 0.06 * HeatShimmer(texel, time), 0.0, 1.0);
    vec3 hue = srgb / max(max(srgb.r, max(srgb.g, srgb.b)), 0.001);
    return HeatRamp(heat) * mix(vec3(1.0), hue, 0.3);
}

// Twin copies: sky-fragment.glsl, test-fragment.glsl, cloud-fragment.glsl; C# reference SkyPalette.Sample - change all four together
vec3 SkySample(vec3 dir)
{
    float e = max(dir.y, 0.0);
    float az = (dir.x * uSunDir.x + dir.z * uSunDir.z)
             / sqrt(max((dir.x * dir.x + dir.z * dir.z) * (uSunDir.x * uSunDir.x + uSunDir.z * uSunDir.z), 1e-6));
    float band = smoothstep(0.0, uSkyShape.x, e);
    float lobe = pow(max(az, 0.0), uSkyShape.w) * (1.0 - band);
    float haze = uSkyShape.z * (1.0 - smoothstep(0.0, uSkyShape.y, e));
    vec3 low = mix(uSkyHorizon * (1.0 + haze), uSkyDeep.rgb, uSkyDeep.a * smoothstep(0.0, 0.7, -dir.y));
    return mix(low, uSkyZenith, band) + uSkyGlow * lobe;
}

// A short world-space reflection march against the scene copies (units 3/4): from P along R,
// each step projected through uSceneViewProj and compared with the stored depth. The compare
// is raw window depth (ndc.z * 0.5 + 0.5) against the texel, and the hit is reconstructed with
// the same * 2 - 1 as the refraction path - the projection is Direct3D-style, so never
// linearize. A ray that ends behind the scene within the thickness tolerance is a hit; one
// that ends far behind has passed behind an occluder and misses. The copy holds no water or
// glass, so SSR never reflects those - acceptable for a fallback.
// The share of the straight ray from the eye to a point that runs below the water surface
// (UnderwaterPath.WetShare): all of it at or below the surface, less the higher the point stands.
float WetShare(float eyeY, float surfaceY, float pointY)
{
    if (!(pointY > surfaceY)) return 1.0;
    return clamp((surfaceY - eyeY) / (pointY - eyeY), 0.0, 1.0);
}

// The underwater fog color along a view direction: the flat wet color, dimmed by the eye's depth
// (uDeepWaterDim), and in open water shaded darker toward the deep and brighter toward the lit
// surface (OpenWater.FogShade). Exactly uFogColor while every underwater term is zero.
vec3 WetFogColor(vec3 dir)
{
    float shade = mix(uOceanFogShade.x, uOceanFogShade.y, smoothstep(-uOceanFogShade.z, uOceanFogShade.z, dir.y));
    return uFogColor * (1.0 - uDeepWaterDim) * mix(1.0, shade, uOpenWater * uUnderwater);
}

vec3 WaterSsr(vec3 P, vec3 R, vec3 miss)
{
    vec3 p = P + R * 0.05;
    float stepLen = uWaterSsrStepStart;
    for (int i = 0; i < 8; i++) {
        if (i >= uWaterSsrSteps) break;
        p += R * stepLen;
        vec4 c = uSceneViewProj * vec4(p, 1.0);
        if (c.w <= 0.0) break;
        vec3 ndc = c.xyz / c.w;
        vec2 uv = ndc.xy * 0.5 + 0.5;
        if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) break;
        float sd = texture(uSceneDepth, uv).r;
        if (ndc.z * 0.5 + 0.5 > sd) {
            vec4 sp = uInvViewProj * vec4(uv * 2.0 - 1.0, sd * 2.0 - 1.0, 1.0);
            if (distance(sp.xyz / sp.w, p) < stepLen * uWaterSsrThickness) {
                // Fade toward the miss color near the screen border, where the copy runs out.
                vec2 e2 = min(uv, 1.0 - uv);
                float edge = smoothstep(0.0, 0.08, min(e2.x, e2.y));
                return mix(miss, texture(uSceneColor, uv).rgb, edge);
            }
            break;
        }
        stepLen *= uWaterSsrStepGrowth;
    }
    return miss;
}

// Directional sun shadows. RenderManager renders the casters depth-only through
// uLightViewProj into uShadowMap (the near cascade) and through uLightViewProjFar into
// uShadowMapFar and uShadowMapFarNext (the coarse far cascade's two maps), so a fragment's own light-space depth compared
// against what is stored there says whether something else got the sunlight first. The ortho
// projection puts clip z in 0..1 exactly like GL's depth write, so all three components
// map with *0.5+0.5 and the comparison is apples to apples.
//
// One cascade's lookup: normal offset, projection into its box, the box-edge fade (0 outside
// the box or past its far plane) and the slope-scaled bias. Returns the fade; uvz is the
// biased compare coordinate to sample with.
float CascadeLookup(mat4 vp, float worldTexel, float biasScale, vec3 wp, vec3 N, float ndl, out vec3 uvz) {
    // Normal offset: axis-aligned voxel faces at grazing angles otherwise show acne
    vec3 p = wp + N * (worldTexel * uShadowNormalOffset * (1.0 - ndl));
    vec4 lp = vp * vec4(p, 1.0);
    vec3 ndc = lp.xyz / lp.w;
    uvz = ndc * 0.5 + 0.5;                      // all three components -> [0,1]
    float edge = max(abs(ndc.x), abs(ndc.y));
    float fade = 1.0 - smoothstep(0.85, 1.0, edge);   // soften the ortho-box boundary
    if (uvz.z > 1.0) fade = 0.0;
    // Slope-scaled depth bias. One shadow texel spans texel*cot(theta) of depth on a receiver
    // whose normal sits theta off the light axis, and anything less than that makes the
    // surface shadow itself. Deriving it from the fragment's own normal is what keeps the
    // bias honest: a single constant large enough for a grazing sun also pushed every shadow
    // a whole block clear of its caster once the sun climbed, so shadows read as detached and
    // their edges wandered across the terrain's own block steps. theta is clamped at 16
    // texels (about 4 degrees off the light) - past that the fade above owns the result.
    float cot = sqrt(max(1.0 - ndl * ndl, 0.0)) / max(ndl, 0.0625);
    uvz.z -= (cot + uShadowBiasTexels) * worldTexel * biasScale;
    return fade;
}

float SampleShadow(vec3 wp, vec3 N, float ndl, float strength) {
    // Whatever the shadow dims is weighted by the skylight, so where none reaches the lookup would be lost
    if (strength <= 0.0 || fSun <= 0.0) return 1.0;
    // litN / litF are raw 0..1 comparison results; fade and strength are applied once below.
    vec3 uvzN;
    float fadeN = CascadeLookup(uLightViewProj, uShadowWorldTexel, uShadowBiasScale, wp, N, ndl, uvzN);
    float litN = 1.0;
    if (fadeN > 0.0) {
        if (uShadowSoftness <= 0.0) {
            litN = texture(uShadowMap, uvzN);
        } else {
            // Four taps on the diagonals, half a texel out. The sampler filters linearly, so each
            // fetch is already a hardware 2x2 comparison and the four overlap into a smooth ~3x3
            // tent — the same softness as the old (2s+1)^2 loop for 4 fetches instead of 9.
            float o = 0.5 * uShadowTexel * uShadowSoftness;
            litN = (texture(uShadowMap, vec3(uvzN.x - o, uvzN.y - o, uvzN.z))
                  + texture(uShadowMap, vec3(uvzN.x + o, uvzN.y - o, uvzN.z))
                  + texture(uShadowMap, vec3(uvzN.x - o, uvzN.y + o, uvzN.z))
                  + texture(uShadowMap, vec3(uvzN.x + o, uvzN.y + o, uvzN.z))) * 0.25;
        }
    }
    // The far cascade only where the near one has faded: one silhouette-only tap a map (the
    // sampler's hardware 2x2 bilinear compare), no PCF kernel by design (PERF_TODO).
    float litF = 1.0;
    if (fadeN < 1.0) {
        vec3 uvzF;
        float fadeF = CascadeLookup(uLightViewProjFar, uShadowWorldTexelFar, uShadowBiasScaleFar, wp, N, ndl, uvzF);
        if (fadeF > 0.0) litF = mix(1.0, texture(uShadowMapFar, uvzF), fadeF);
        float litNext = 1.0;
        fadeF = CascadeLookup(uLightViewProjFarNext, uShadowWorldTexelFar, uShadowBiasScaleFar, wp, N, ndl, uvzF);
        if (fadeF > 0.0) litNext = mix(1.0, texture(uShadowMapFarNext, uvzF), fadeF);
        litF = mix(litF, litNext, uShadowFarBlend);
    }
    // Inside the near core (fadeN = 1) this is exactly the old mix(1, litN, strength).
    float lit = mix(litF, litN, fadeN);
    return mix(1.0, lit, strength);
}

// How much of the direct sun the cloud layer lets through at p: follow the sun ray up to the
// cloud base and read the baked coverage there. uSunDir points toward the sun, so the cloud
// casting onto p sits sun-ward of it. Skipped at night, above the layer and wherever no sky
// light reaches (fSun 0: a sealed cave never pays the tap).
float CloudShadow(vec3 p) {
    if (uCloudShadowStrength <= 0.0 || uSunDir.y <= 0.0 || p.y >= uCloudHeight || fSun <= 0.0)
        return 1.0;
    vec2 cp = p.xz + uSunDir.xz / max(uSunDir.y, 0.2) * (uCloudHeight - p.y);
    // Mirrors CloudCopies.FieldUv; the map's REPEAT wrap tiles it like the 3x3 cloud copies.
    vec2 uv = (cp - uCloudDrift) / uCloudField;
    return 1.0 - uCloudShadowStrength * texture(uCloudShadowMap, uv).r;
}

// Analytic slope of WaveHeight (same terms, differentiated). WaveSlope is the copy of
// test-vertex.glsl's WaveHeight terms and must change with them.
vec2 WaveSlope(vec2 p, float t) {
    vec2 g = vec2(0.0);
    g += 0.035 * 0.9 * cos(dot(p, vec2(0.9, 0.4)) * 0.9 + t * 1.6) * vec2(0.9, 0.4);
    g += 0.025 * 1.4 * cos(dot(p, vec2(-0.5, 0.85)) * 1.4 + t * 2.1) * vec2(-0.5, 0.85);
    g += 0.015 * 2.6 * cos(dot(p, vec2(0.3, -0.95)) * 2.6 + t * 2.9) * vec2(0.3, -0.95);
    g += 0.010 * 4.1 * cos(dot(p, vec2(-0.8, -0.6)) * 4.1 + t * 3.7) * vec2(-0.8, -0.6);
    return g;
}

// Analytic slope of test-vertex.glsl's LavaWaveHeight (same terms, differentiated). Must change in
// lockstep with it, or the lava's shading disagrees with its swell.
vec2 LavaWaveSlope(vec2 p, float t) {
    vec2 g = vec2(0.0);
    g += 0.040 * 0.35 * cos(dot(p, vec2(0.8, 0.6)) * 0.35 + t * 0.35) * vec2(0.8, 0.6);
    g += 0.025 * 0.55 * cos(dot(p, vec2(-0.6, 0.8)) * 0.55 + t * 0.5) * vec2(-0.6, 0.8);
    g += 0.015 * 0.9 * cos(dot(p, vec2(0.2, -0.98)) * 0.9 + t * 0.7) * vec2(0.2, -0.98);
    g += 0.008 * 1.5 * cos(dot(p, vec2(-0.9, -0.4)) * 1.5 + t * 0.9) * vec2(-0.9, -0.4);
    return g;
}

// Analytic slope of test-vertex.glsl's OilWaveHeight (same terms, differentiated). Must change in
// lockstep with it.
vec2 OilWaveSlope(vec2 p, float t) {
    vec2 g = vec2(0.0);
    g += 0.018 * 0.3 * cos(dot(p, vec2(0.7, 0.71)) * 0.3 + t * 0.25) * vec2(0.7, 0.71);
    g += 0.012 * 0.5 * cos(dot(p, vec2(-0.85, 0.53)) * 0.5 + t * 0.35) * vec2(-0.85, 0.53);
    return g;
}

// The highlights a glossy fluid surface of normal n, seen along V, catches from the point lights near it (the fires,
// kilns, lit fuses and held lights): a Blinn lobe of the given power per light, with the same fire range window as the
// diffuse point-light loop. Lava and oil read it; water has its own mirror.
vec3 CatchLights(vec3 n, vec3 V, vec3 pos, float power) {
    vec3 spec = vec3(0.0);
    for (int i = 0; i < 8; i++) {
        if (i >= uNumPointLights) break;
        vec3 L = uPointPos[i] - pos;
        float pd = length(L);
        vec3 Ld = L / max(pd, 1e-4);
        float att = 1.0 / (1.0 + 0.09 * pd + 0.032 * pd * pd);
        float w = 1.0;
        if (i >= uFireLightStart && uFireLightRange > 0.0) {
            float r = clamp(1.0 - pd * pd / (uFireLightRange * uFireLightRange), 0.0, 1.0);
            w = r * r * clamp(dot(n, Ld) * 0.5 + 0.5, 0.0, 1.0);
        }
        spec += uPointColor[i] * (att * w) * pow(max(dot(n, normalize(Ld + V)), 0.0), power);
    }
    return spec;
}

// The slope scaled up into a normal: the geometry moves a few centimeters but the shading wants
// a visibly rippled surface.
vec3 WaveNormal(vec2 p, float t, float k) {
    vec2 g = WaveSlope(p, t);
    return normalize(vec3(-g.x * k, 1.0, -g.y * k));
}

// WaveNormal carried along a flow: a two-phase flow map. Each phase samples the wave slope at an
// offset that slides downstream over one period and snaps back; the two phases sit half a period
// apart with triangle weights that sum to 1, so each snap lands while its phase weighs 0. The
// offsets are bounded by span (never an unbounded world or time phase), so neighboring cells
// with different flows meet without a seam, and still water (flow 0) is exactly WaveNormal.
// Damping the along-flow slope stretches the crests along the flow without shifting their phase.
vec3 FlowWaveNormal(vec2 p, float t, float k, vec2 flow) {
    float fs = length(flow);
    if (fs < 1e-3 || uWaterFlowPeriod <= 0.0) return WaveNormal(p, t, k);
    float ph0 = fract(t / uWaterFlowPeriod);
    float ph1 = fract(ph0 + 0.5);
    vec2 span = flow * uWaterFlowScroll * uWaterFlowPeriod;
    vec2 g = WaveSlope(p - span * ph0, t) * (1.0 - abs(2.0 * ph0 - 1.0))
           + WaveSlope(p - span * ph1, t) * (1.0 - abs(2.0 * ph1 - 1.0));
    vec2 dir = flow / fs;
    g -= dir * dot(dir, g) * (uWaterFlowStretch * fs);
    return normalize(vec3(-g.x * k, 1.0, -g.y * k));
}

// Height of a splash ripple's wave packet 0..1 at u wavelengths behind its leading edge: nothing
// ahead of the edge, a quick rise just behind it, dying away toward the middle. Twin:
// RippleWave.Envelope.
float RippleEnvelope(float u) {
    if (u <= -uRippleTrain.y || u >= uRippleTrain.x) return 0.0;
    float fall = min(1.0 - u / uRippleTrain.x, 1.0);
    return smoothstep(-uRippleTrain.y, uRippleTrain.z, u) * fall * fall;
}

// Its slope there, -1..1: the waves shorten toward the back of the train (the chirp) and the phase,
// which grows with the ripple's age, runs the crests forward through it. Twin: RippleWave.Slope.
float RippleSlopeAt(float u, float phase) {
    float cycles = u * (1.0 + uRippleTrain.w * u / uRippleTrain.x);
    return RippleEnvelope(u) * sin(6.2831853 * (cycles + phase));
}

// The summed surface gradient of every splash ripple at world point p: each one a ring of waves
// around its crossing, pointing along the way out from it, so overlapping rings interfere. Only
// water at the ripple's own level takes it. The edge is not a perfect circle: a couple of slow
// lobes, different for every ripple.
vec2 RippleGradient(vec3 p) {
    vec2 g = vec2(0.0);
    for (int i = 0; i < uRippleCount; i++) {
        vec4 shape = uRippleShape[i];
        vec4 wave = uRippleWave[i];
        vec2 d = p.xz - shape.xz;
        float d2 = dot(d, d);
        // 1.08 covers the widest lobe below
        float reach = (shape.w + wave.y * uRippleTrain.y) * 1.08;
        if (d2 > reach * reach || abs(p.y - shape.y) > uRippleLevel) continue;
        float dist = sqrt(d2);
        float ang = atan(d.y, d.x);
        float wob = 1.0 + 0.045 * sin(ang * 3.0 + wave.z * 6.2831853) + 0.03 * sin(ang * 5.0 + wave.z * 17.0);
        float u = (shape.w - dist / wob) / wave.y;
        // The very middle has no way out to slope along: ease the ring in over half a wavelength
        float s = wave.x * RippleSlopeAt(u, wave.w) * smoothstep(0.0, wave.y * 0.5, dist);
        g += d / max(dist, 1e-4) * s;
    }
    return g;
}

// Lava stirs (LavaStirField, the same uniforms as test-vertex.glsl): uLavaStirShape = center x, surface y, center z,
// radius; uLavaStirFlow = drag x, drag z, swirl, heave; uLavaStirHeat = heat, ring radius, ring half width.
// uLavaStirDrag = the drag's cycles per second and the slope-to-tilt gain; uLavaStirHot = the
// tears' sRGB glow, uLavaStirCrust and uLavaStirCrustDark = the shoved plates' two sRGB shades
// (all three from the lava tile's own palette, so no texel is a color the tile lacks).
const int MaxLavaStirs = 16;
uniform int uLavaStirCount;
uniform vec4 uLavaStirShape[MaxLavaStirs];
uniform vec4 uLavaStirFlow[MaxLavaStirs];
uniform vec4 uLavaStirHeat[MaxLavaStirs];
uniform float uLavaStirLevel;
uniform vec2 uLavaStirDrag;
uniform vec3 uLavaStirHot;
uniform vec3 uLavaStirCrust;
uniform vec3 uLavaStirCrustDark;

// A stir's weight 0..1 at dist blocks from its center. Twin: LavaStir.Weight, and the copy in test-vertex.glsl.
float LavaStirWeight(float dist, vec4 shape, vec4 heat) {
    if (heat.y > 0.0) {
        float t = clamp(1.0 - abs(dist - heat.y) / heat.z, 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }
    float t = clamp(1.0 - dist * dist / (shape.w * shape.w), 0.0, 1.0);
    return t * t;
}

// What every stir does at world point p, summed: xy = the drag of the lava's texture in blocks (along each stir's
// flow, and round its center by its swirl), z = the heat that tears the crust, and in slope the tilt of the heaved
// surface (pointing uphill), which the catch-light reads.
vec3 LavaStirAt(vec3 p, out vec2 slope) {
    vec3 sum = vec3(0.0);
    slope = vec2(0.0);
    for (int i = 0; i < uLavaStirCount; i++) {
        vec4 shape = uLavaStirShape[i];
        vec4 heat = uLavaStirHeat[i];
        vec2 d = p.xz - shape.xz;
        float reach = heat.y > 0.0 ? heat.y + heat.z : shape.w;
        float d2 = dot(d, d);
        if (d2 > reach * reach || abs(p.y - shape.y) > uLavaStirLevel) continue;
        float dist = sqrt(d2);
        vec2 dir = d / max(dist, 1e-4);
        float w = LavaStirWeight(dist, shape, heat);
        vec4 flow = uLavaStirFlow[i];
        sum.xy += (flow.xy + vec2(-dir.y, dir.x) * (flow.z * smoothstep(0.0, 0.6, dist))) * w;
        sum.z += heat.x * w;
        // The weight a little farther out, for the slope: one extra evaluation instead of two derivative forms
        slope += dir * (flow.w * (LavaStirWeight(dist + 0.1, shape, heat) - w) * 10.0);
    }
    return sum;
}

vec2 Hash2(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.xx + q.yz) * q.zy);
}

// A body coming apart (BodyDecay is the twin): each texel of its skin goes once the front that sinks from the body's top
// has passed it, the ragged ones first. x of dissolve is how far that is (0 whole, 1 gone), y and z the heights it sinks
// between. Kept byte for byte in step between test-fragment.glsl and shadow-fragment.glsl.
const float DissolveRagged = 0.35;
float DecayHash(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}
// Crumbs of three texels, each with a frayed rim, 0..1
float DecayNoise(vec2 texel) {
    return mix(DecayHash(floor(texel / 3.0) + 71.0), DecayHash(texel), 0.22);
}
// Over 0 the texel is gone; just under it, it is about to go
float DissolveDepth(vec4 dissolve, float height, float noise) {
    float down = clamp((dissolve.z - height) / max(dissolve.z - dissolve.y, 0.01), 0.0, 1.0);
    return dissolve.x * (1.0 + DissolveRagged) - down - noise * DissolveRagged;
}

#ifndef CHUNK_DRAW
// Green shades and two kinds of blossom, linear: the moss that grows over a fallen body
const vec3 MossShades[4] = vec3[4](vec3(0.030, 0.068, 0.034), vec3(0.062, 0.128, 0.046), vec3(0.120, 0.215, 0.060),
    vec3(0.230, 0.330, 0.095));
const vec3 BlossomRose = vec3(0.500, 0.205, 0.235);
const vec3 BlossomStraw = vec3(0.640, 0.500, 0.230);

// What a body's decay leaves of a texel's color, on the skin's own texel grid (BodyDecay). It withers from the tips of its
// parts inward, the saturation first and then toward fWither's color; moss creeps up over it from the ground by
// fOvergrowth, breaking into small blossoms where it is thickest; and where it is about to come apart (fDissolve) its rim
// turns to fEdge's color, glowing by its a. x of the result is the share of its own glow it still has, y the rim's.
vec2 Decay(inout vec3 albedo, vec3 normal) {
    vec2 texel = floor(fTexCoord * vec2(textureSize(uTextureAtlas, 0).xy));
    float noise = DecayNoise(texel);
    float lum = dot(albedo, vec3(0.2126, 0.7152, 0.0722));
    float withered = 0.0;
    if (fWither.a > 0.0) {
        float w = smoothstep(0.0, 0.35, fWither.a * 1.35 - (1.0 - min(fTip, 1.0)) * 0.65 - noise * 0.35);
        // The texel keeps its place among the light and dark ones and a breath of its hue, so the form and the grain stay
        vec3 dry = mix(fWither.rgb * (0.12 + 2.3 * sqrt(lum)), albedo, 0.14);
        albedo = mix(albedo, vec3(lum), min(w * 1.8, 1.0));
        albedo = mix(albedo, dry, smoothstep(0.4, 1.0, w));
        withered = w;
    }
    if (fOvergrowth > 0.0) {
        float up = clamp((fWorldPos.y - fDissolve.y) / max(fDissolve.z - fDissolve.y, 0.01), 0.0, 1.0);
        // Four texels to a cushion; it takes the faces that look up before the ones below them
        float cushion = DecayHash(floor(texel / 4.0) + 19.0);
        float over = fOvergrowth * 1.55 - up - cushion * 0.45 - (0.12 - 0.12 * normal.y);
        if (over > 0.0) {
            float fine = mix(DecayHash(texel + 7.0), DecayHash(floor(texel / 4.0) + 43.0), 0.45);
            // A dark rim where it is still thin, lighter tufts in the middle of a cushion
            int shade = over < 0.05 ? 0 : fine < 0.32 ? 0 : fine < 0.55 ? 1 : fine < 0.78 ? 2 : 3;
            albedo = MossShades[shade];
            vec2 bed = floor(texel / 7.0);
            vec2 from = abs(texel - bed * 7.0 - 3.0);
            float seed = DecayHash(bed + 131.0);
            float open = smoothstep(0.3, 0.55, over);
            if (seed < 0.16 && normal.y > -0.4 && open > 0.0) {
                float reach = open < 0.5 ? 0.0 : 1.0;
                vec3 petal = seed < 0.09 ? BlossomRose : BlossomStraw;
                if (from.x + from.y <= reach) albedo = from.x + from.y < 0.5 && reach > 0.5 ? BlossomStraw * 0.6 : petal;
            }
            withered = 1.0;
        }
    }
    float rim = 0.0;
    if (fDissolve.x > 0.0) {
        float depth = DissolveDepth(fDissolve, fWorldPos.y, noise);
        if (depth > 0.0) discard;
        rim = smoothstep(-0.13, -0.02, depth);
        albedo = mix(albedo, fEdge.rgb, rim);
    }
    return vec2((1.0 - withered) * (1.0 - rim), rim * fEdge.a);
}
#endif

float Hash12(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

// Texels per block of the snow tile (32 px art), which is the grid the glints and every other texel-snapped effect sit on.
const float SnowTexels = 32.0;

// Smooth value noise on the Hash12 lattice, 0..1.
float ValueNoise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(Hash12(i), Hash12(i + vec2(1.0, 0.0)), f.x),
               mix(Hash12(i + vec2(0.0, 1.0)), Hash12(i + vec2(1.0, 1.0)), f.x), f.y);
}

// The underground jungle's glowing water: the share of its light its bed takes, and the share that blooms
const float CaveBedLight = 0.35;
const float CaveWaterBloom = 0.5;

// The shores round the eye (ShoreField) and the waves that run up them, one definition for the fluid and for the ground: the
// block down to ShoreEnd is byte for byte the same in test-vertex.glsl and test-fragment.glsl.
//   Shore s = ShoreAt(p.xz);                      where the shore is; nothing there when s.strength is 0
//   ShoreWave w = ShoreWaveAt(s, p.xz, 0.0);      the wave running now (1.0 the one before it, and so on)
// A point has the wave over it while s.dist > w.front. Everything is a function of the world's x and z and of uTime.
const int MaxShoreFluids = 8;
const float ShoreSize = 256.0;                // ShoreField.Size
const float ShoreMostClimb = 1.95;            // within the two blocks of wall ShoreSheetPass covers
const float ShoreUp = 0.34;                   // the share of its time on the land a wave runs up, the rest it slides back
uniform sampler2D uShoreMap;                  // a texel a column, wrapping: distance, strength, spill
uniform sampler2D uShoreLevel;                // level * 8 + fluid of the nearest surface
uniform vec4 uShoreEye;                       // the eye's x and z, and where the waves fade out from it
uniform float uShoreSwell;                    // 1, and more in bad weather
uniform vec4 uShoreWaves[MaxShoreFluids];     // seconds from wave to wave, blocks out it rises, blocks in it spills, crest height
uniform vec4 uShoreWash[MaxShoreFluids];      // the shares of that time by which it is at the edge and back again, foam, blocks up a wall
uniform vec4 uShoreBody[MaxShoreFluids];      // x: how thick the sheet it spills lies, blocks; 0 a film
uniform float uShoreSheetLift;                // how far over the land the sheet a wave spills lies

struct Shore {
    float dist;      // blocks to the edge: above 0 out on the fluid, under 0 in on the land; the corners rounded
    float strength;  // 0 none .. 1, by the size of the body and the distance from the eye
    float spill;     // 1 where the land is level with the fluid, so a wave washes over it, 0 where it washes up a wall
    float level;     // the row of the surface's cells: the fluid stands 8/9 into it, level land ends at level + 1
    int fluid;       // its number (ShoreFluids)
};

struct ShoreWave {
    float front;     // where its front is, in blocks to the edge as Shore.dist
    float reach;     // how far in it gets, blocks
    float climb;     // how far up a wall it gets, blocks over the surface (ShoreSurface)
    float up;        // how much of its reach and climb it has now, 0..1: up and back again
    float power;     // how strong it is, 0..1 (more in bad weather)
    float height;    // how much of its height stands, 0..1
    float phase;     // its time, 0..1; at the edge at uShoreWash.x, back at .y
    float age;       // seconds since it was back at the edge, under 0 before that
    float number;    // which wave it is
};

float ShoreHash(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float ShoreNoise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(ShoreHash(i), ShoreHash(i + vec2(1.0, 0.0)), f.x),
               mix(ShoreHash(i + vec2(0.0, 1.0)), ShoreHash(i + vec2(1.0, 1.0)), f.x), f.y);
}

Shore ShoreAt(vec2 p) {
    Shore s = Shore(0.0, 0.0, 0.0, 0.0, 0);
    float fade = 1.0 - smoothstep(uShoreEye.z, uShoreEye.w, distance(p, uShoreEye.xy));
    if (fade <= 0.0) return s;
    // No waves here, or too far out for any
    vec2 near = textureLod(uShoreMap, p / ShoreSize, 0.0).rg;
    if (near.g <= 0.0 || near.r > 8.5) return s;
    // A cubic B-spline of the columns in four taps: a staircase of blocks becomes one loose curve
    vec2 at = p - 0.5;
    vec2 f = fract(at);
    at -= f;
    vec2 g = 1.0 - f;
    vec2 w0 = g * g * g / 6.0;
    vec2 w1 = 2.0 / 3.0 - 0.5 * f * f * (2.0 - f);
    vec2 w2 = 2.0 / 3.0 - 0.5 * g * g * (2.0 - g);
    vec2 w3 = f * f * f / 6.0;
    vec2 low = w0 + w1;
    vec2 high = w2 + w3;
    vec2 a = (at - 0.5 + w1 / low) / ShoreSize;
    vec2 b = (at + 1.5 + w3 / high) / ShoreSize;
    vec3 v = (textureLod(uShoreMap, a, 0.0).rgb * low.x + textureLod(uShoreMap, vec2(b.x, a.y), 0.0).rgb * high.x) * low.y
           + (textureLod(uShoreMap, vec2(a.x, b.y), 0.0).rgb * low.x + textureLod(uShoreMap, b, 0.0).rgb * high.x) * high.y;
    float surface = texelFetch(uShoreLevel, ivec2(floor(p)) & (int(ShoreSize) - 1), 0).r;
    s.dist = v.r;
    s.strength = v.g * fade;
    s.spill = v.b;
    s.level = floor(surface / float(MaxShoreFluids));
    s.fluid = int(surface - s.level * float(MaxShoreFluids));
    return s;
}

// The way from the shore out onto the fluid at p, unit length or 0
vec2 ShoreOut(vec2 p) {
    const vec2 e = vec2(1.0, 0.0);
    vec2 d = vec2(textureLod(uShoreMap, (p + e.xy) / ShoreSize, 0.0).r - textureLod(uShoreMap, (p - e.xy) / ShoreSize, 0.0).r,
                  textureLod(uShoreMap, (p + e.yx) / ShoreSize, 0.0).r - textureLod(uShoreMap, (p - e.yx) / ShoreSize, 0.0).r);
    float l = length(d);
    return l > 1e-3 ? d / l : vec2(0.0);
}

// The wave at p that is `back` waves older than the one running. They come at other times and strengths along the shore, and no
// two alike; a wave begins and ends with nothing of it standing, so the change from one to the next never shows.
ShoreWave ShoreWaveAt(Shore s, vec2 p, float back) {
    vec4 waves = uShoreWaves[s.fluid];
    vec4 wash = uShoreWash[s.fluid];
    float turn = uTime / waves.x + 0.9 * ShoreNoise(p * 0.02) + 0.12 * ShoreNoise(p * 0.1 + 40.0);
    float number = floor(turn) - back;
    ShoreWave w;
    w.phase = fract(turn);
    w.age = (fract(turn) + back - wash.y) * waves.x;
    w.number = mod(number, 4096.0);
    float own = ShoreHash(vec2(w.number, 7.0));
    w.power = s.strength * uShoreSwell * mix(0.5, 1.0, own)
            * mix(0.55, 1.0, ShoreNoise(p * 0.11 + vec2(mod(number, 64.0) * 7.3, 3.1)));
    w.reach = waves.z * w.power * s.spill * mix(0.7, 1.15, ShoreNoise(p * 0.6 + vec2(3.7, mod(number, 64.0) * 5.9)));
    // An uneven edge: tongues within the slower rise and fall of the wave along the wall
    w.climb = (1.0 - s.spill) * min(ShoreMostClimb, wash.w * w.power
            * mix(0.5, 1.2, 0.6 * ShoreNoise(p * 0.8 + vec2(11.3, mod(number, 64.0) * 4.7)) + 0.4 * ShoreNoise(p * 2.7 + mod(number, 64.0))));
    w.up = 0.0;
    if (back > 0.5) {
        w.front = 0.0;
        w.height = 0.0;
    } else if (w.phase < wash.x) {
        float t = w.phase / wash.x;
        w.front = waves.y * (1.0 - t * mix(0.75, 1.0, t));
        w.height = smoothstep(0.0, 0.55, t);
    } else {
        // Up fast and slowing, then back slowly at first
        float t = clamp((w.phase - wash.x) / (wash.y - wash.x), 0.0, 1.0);
        float up = min(t / ShoreUp, 1.0);
        float down = smoothstep(ShoreUp, 1.0, t);
        w.up = (1.0 - (1.0 - up) * (1.0 - up)) * (1.0 - down);
        w.front = -w.reach * w.up;
        w.height = 1.0 - down;
    }
    return w;
}

// The height of the still surface. A wall is wet by the wave up to ShoreSurface(s) + w.climb * w.up
float ShoreSurface(Shore s) {
    return s.level + 8.0 / 9.0;
}

// How far in over the top of a wall that ends at height y the wave stands, blocks; under 0 when it does not get up there
float ShoreOver(Shore s, ShoreWave w, float y) {
    return (ShoreSurface(s) + w.climb * w.up - y) * 0.9;
}

// How far the wave lifts the fluid at dist from the edge, blocks: steep before the crest, a long back behind it
float ShoreLift(ShoreWave w, Shore s, float dist) {
    float behind = dist - w.front;
    float across = behind / (behind < 0.0 ? 0.45 : 1.3);
    return uShoreWaves[s.fluid].w * w.power * w.height * exp(-across * across);
}

// How far behind the wave's front p is, blocks, under 0 before it: on the fluid and level land, on a wall's top or up its face
float ShoreBehind(Shore s, ShoreWave w, vec3 p, bool onWall) {
    if (onWall) return ShoreSurface(s) + w.climb * w.up - p.y;
    if (p.y - s.level > 1.7) return ShoreOver(s, w, floor(p.y)) + s.dist;
    return s.dist - w.front;
}

// How thick the sheet lies at p, blocks: round at its front and at the ends of the land it can lie on
float ShoreThick(Shore s, ShoreWave w, vec3 p, bool onWall) {
    float t = clamp(ShoreBehind(s, w, p, onWall) / 0.45, 0.0, 1.0);
    float ends = onWall ? 1.0 : p.y - s.level > 1.7 ? smoothstep(0.0, 0.3, -s.dist) : smoothstep(0.5, 0.9, s.spill);
    return uShoreBody[s.fluid].x * sqrt(t * (2.0 - t)) * ends * smoothstep(0.0, 0.3, w.up);
}
// ShoreEnd

#ifdef CHUNK_DRAW
const int uShoreSheet = 0;
uniform vec4 uShoreDamp[MaxShoreFluids];    // the shares of a wave's time the ground dries in, fastest and slowest; how damp it stays at the edge; blocks that reaches in
uniform vec4 uShoreDampLook[MaxShoreFluids];    // how much richer the color of damp ground, its sheen, what it darkens to, and its film's colors
uniform vec4 uShoreDampGlow[MaxShoreFluids];    // the light fresh ground gives, and the share of its drying it does

// How damp the waves left the ground at p, 0 dry .. 1 under the wave or just bare of it: the top of the land as far in as each
// wave ran, a wall as far up as it climbed and the wall's top as far in as it stood there. It dries in patches from when the wave
// drew back past it. A wave has dried before it is forgotten, so nothing jumps. fluid: which one's waves they were.
float ShoreDamp(vec3 p, vec3 n, out int fluid) {
    fluid = 0;
    if (n.y < -0.5) return 0.0;
    // On the texel grid like every surface pattern, inside the block
    p = (floor((p - n * 0.01) * SnowTexels) + 0.5) / SnowTexels;
    vec2 at = p.xz;
    Shore s = ShoreAt(at);
    if (s.strength <= 0.0) return 0.0;
    fluid = s.fluid;
    vec4 dries = uShoreDamp[fluid];
    vec4 waves = uShoreWaves[s.fluid];
    vec4 washes = uShoreWash[s.fluid];
    bool top = n.y > 0.5;
    float inland = max(-s.dist, 0.0);
    float rise = p.y - s.level - 1.0;   // over level land
    if (rise < (top ? -0.2 : -0.7) || rise > washes.w * uShoreSwell * 1.2
        || inland > max(waves.z * uShoreSwell * 1.15, dries.w) + 0.2) return 0.0;
    float over = p.y - ShoreSurface(s);
    bool wall = !top && over > 0.0 && (rise > 0.0 || s.spill < 0.5);
    float patches = 0.6 * ShoreNoise(at * 1.7 + 11.0 + p.y) + 0.4 * ShoreNoise(at * 6.0 + p.y * 6.0);
    // How far the wave had to come to get here
    float far = (wall ? over : inland) - 0.16 * (ShoreNoise(at * 3.1) - 0.5);
    // Close to the edge it never dries
    float damp = dries.z * s.strength * (1.0 - smoothstep(0.2, 1.0, (far + (top ? max(rise, 0.0) : 0.0)) / dries.w));
    // A wall is wet on the face the wave met, not on the far side
    float met = wall ? 1.0 - smoothstep(0.5, 0.85, inland) : 1.0;
    damp *= met;
    float wash = (washes.y - washes.x) * waves.x;
    for (float back = 0.0; back < ceil(dries.y) + 0.5; back += 1.0) {
        ShoreWave w = ShoreWaveAt(s, at, back);
        float t = 1.0 + w.age / wash;   // its time on the land as in ShoreWaveAt, going on past 1
        if (t <= 0.0) continue;
        float up = min(t / ShoreUp, 1.0);
        w.up = 1.0 - (1.0 - up) * (1.0 - up);   // the most it had so far
        bool climbs = wall || (top && rise > 0.1);
        float got = wall ? w.climb * w.up : climbs ? ShoreOver(s, w, p.y) : w.reach * w.up;
        got *= met;
        if (got <= 0.0) continue;
        float ran = (1.0 - smoothstep(got - 0.1, got + 0.1, far)) * smoothstep(0.0, 0.15, got);
        // When it came back past here: ShoreWaveAt's way down, turned round
        float share = climbs ? (wall ? over : over + inland / 0.9) / max(w.climb, 1e-3) : inland / max(w.reach, 1e-3);
        float bare = mix(ShoreUp, 1.0, 0.5 - sin(asin(2.0 * clamp(share, 0.0, 1.0) - 1.0) / 3.0));
        float dried = max(t - bare, 0.0) * wash / (waves.x * mix(dries.x, dries.y, patches));
        damp = max(damp, ran * (1.0 - smoothstep(0.15, 1.0, dried)));
    }
    if (top || wall) return damp;
    // Down a side face from the shore's top in uneven drips
    float along = ShoreNoise(vec2(dot(at, vec2(4.0, 5.3)), s.level));
    return damp * (1.0 - smoothstep(0.45, 1.0, -rise / (0.15 + 0.45 * along)));
}
#else
uniform int uShoreSheet; // 1 on what a wave spills onto the land and throws up a wall (ShoreSheetPass)
#endif

// The shore foam's breakup pattern: two octaves drifting slowly against each other, so the
// ragged edge of the band crawls instead of sitting still. 0..1.
float FoamField(vec2 p, float t) {
    return 0.6 * ValueNoise(p * 1.8 + vec2(t * 0.21, t * 0.09))
         + 0.4 * ValueNoise(p * 4.3 + vec2(-t * 0.13, t * 0.27));
}

// The lava tile's key (its alpha; tools/generate-lava-texture.py writes it, LavaPatches is the GL-free twin): 255 is a
// vein, which never changes; below it three bands, each a first value plus a rank: a bright plate, a dark plate, a rock.
const float LAVA_KEY_BRIGHT = 160.0;
const float LAVA_KEY_DARK = 190.0;
const float LAVA_KEY_ROCK = 220.0;
const float LAVA_KEY_PLATE_STEPS = 29.0;
const float LAVA_KEY_ROCK_STEPS = 34.0;
// The melt's four stored colors, coolest first (ember, dark plate, bright plate, vein yellow), as the atlas returns
// them (linear): the generator's stored palette.
const vec3 LAVA_RAMP[4] = vec3[4](
    vec3(0.045186, 0.009134, 0.008023), vec3(0.093059, 0.028426, 0.009134),
    vec3(0.194618, 0.088656, 0.004025), vec3(0.467784, 0.361307, 0.015209));

// How hot the lake runs at a point of the face's plane (one unit per block), 0..1 around 0.5: broad patches a dozen
// blocks across. Still: a plate that changed while one watched would pop. GL-free twin: LavaPatches.Heat.
float LavaHeatField(vec2 p) {
    float n = 0.65 * ValueNoise(p * 0.085 + vec2(31.7, 12.3)) + 0.35 * ValueNoise(p * 0.21 + vec2(5.1, 47.9));
    return clamp((n - 0.5) * 2.2 + 0.5, 0.0, 1.0);
}

// The share of the rocks that float at a point: all of them over most of the lake, down to a third in a bare patch.
// GL-free twin: LavaPatches.RockShare.
float LavaRockShare(vec2 p) {
    float n = 0.6 * ValueNoise(p * 0.12 + vec2(71.3, 8.9)) + 0.4 * ValueNoise(p * 0.29 + vec2(19.4, 63.2));
    return clamp(0.3 + (n - 0.2) * 2.4, 0.0, 1.0);
}

// A plate's texel as the patch shows it: in a cool patch the higher-ranked bright plates cool one step down the
// ramp (body, heart and lit edge alike, so each becomes exactly a dark plate), in a hot one the lower-ranked dark
// plates heat a step up; at most seven in ten change, and at heat 0.5 none. GL-free twin: LavaPatches.Step.
vec3 LavaPlateAt(vec4 texel, float heat) {
    float key = texel.a * 255.0;
    bool bright = key < LAVA_KEY_DARK - 0.5;
    float rank = (key - (bright ? LAVA_KEY_BRIGHT : LAVA_KEY_DARK)) / LAVA_KEY_PLATE_STEPS;
    int move = bright ? (rank > 0.3 + heat * 1.4 ? -1 : 0) : (rank < (heat - 0.5) * 1.4 ? 1 : 0);
    if (move == 0) return texel.rgb;
    int index = 0;
    float nearest = 1e9;
    for (int i = 0; i < 4; i++) {
        vec3 d = texel.rgb - LAVA_RAMP[i];
        float distance2 = dot(d, d);
        if (distance2 < nearest) { nearest = distance2; index = i; }
    }
    return LAVA_RAMP[clamp(index + move, 0, 3)];
}

// Sheet layers follow block-atlas order. Skip ordinary tiles before searching for a sheet's first tile.
vec2 SheetOf(float layer) {
    if (uSheetCount == 0 || layer < uSheets[0].x - 0.5) return vec2(0.0);
    int lo = 0, hi = uSheetCount;
    while (lo < hi) {
        int i = (lo + hi) / 2;
        vec3 sheet = uSheets[i].xyz;
        if (layer < sheet.x - 0.5) hi = i;
        else if (layer > sheet.x + 0.5) lo = i + 1;
        else {
            float frame = mod(floor(uTime * uSheetPlay[i].y), uSheetPlay[i].x);
            return vec2(sheet.y + frame * sheet.z * sheet.z, sheet.z);
        }
    }
    return vec2(0.0);
}

// Resolve the page after adding the tile offset. Even neighbors in one lava frame can fall on different pages.
vec4 SampleSheet(vec3 at, vec2 gradX, vec2 gradY) {
    float split = float(textureSize(uSheetAtlas, 0).z);
    if (at.z < split) return textureGrad(uSheetAtlas, at, gradX, gradY);
    return textureGrad(uSheetOverflow, vec3(at.xy, at.z - split), gradX, gradY);
}

vec4 SheetTexel(ivec2 texel, float layer) {
    int split = textureSize(uSheetAtlas, 0).z;
    int z = int(layer + 0.5);
    if (z < split) return texelFetch(uSheetAtlas, ivec3(texel, z), 0);
    return texelFetch(uSheetOverflow, ivec3(texel, z - split), 0);
}

// Where in the sheet sequence a sheet's texel at a world position lies, which need not be the fragment's own (a caller may pass
// a position and a tile coordinate carried along by the same offset to look the pattern up elsewhere). sheet is
// SheetOf's, uv the tile coordinate the mesh carries (one unit per block along the face's tangent and bitangent, which is also how the pattern is laid
// out, on tops and sides alike) and worldPos says which block of the pattern that is. The block is taken from uv's
// own whole part plus the face's constant offset between uv and position, so it turns over exactly where the tile
// coordinate wraps, never a texel early.
vec3 SheetPlace(vec3 worldPos, vec2 uv, vec2 sheet, out vec2 cell) {
    vec2 along = vec2(dot(worldPos, fTangent), dot(worldPos, fBitangent));
    cell = floor(along - uv + 0.5) + floor(uv);
    vec2 block = mod(cell, sheet.y);
    return vec3(fract(uv), sheet.x + block.y * sheet.y + block.x);
}

// The texel of any fluid but the lava, its pattern carried along by the water: down a fall at a steady pace (share of the
// water's), and downstream on a flowing top by the two-phase flow map of FlowWaveNormal. Whole texels, and each texel
// shows one of the two phases, never a blend, so the pattern stays crisp. gradX/gradY as for LavaLookup.
vec4 FlowingSheet(vec3 worldPos, vec2 uv, vec2 sheet, float share, vec2 gradX, vec2 gradY) {
    vec3 shift = vec3(0.0);
    if (fThrown > 0.5) {
        // It moves as a whole already
    } else if (abs(fNormal.y) < 0.5) {
        if (fWaterFlow.z > 0.5) shift.y = -mod(uTime * uWaterFallScroll * share, sheet.y);
    } else if (dot(fWaterFlow.xy, fWaterFlow.xy) > 1e-4 && uWaterFlowPeriod > 0.0) {
        float phase = fract(uTime * share / uWaterFlowPeriod);
        if (ValueNoise(floor(fWorldPos.xz * SnowTexels) * 0.09) > 1.0 - abs(2.0 * phase - 1.0)) phase = fract(phase + 0.5);
        shift.xz = fWaterFlow.xy * (uWaterFlowScroll * uWaterFlowPeriod * (phase - 0.5));
    }
    shift = floor(shift * SnowTexels + 0.5) / SnowTexels;
    vec2 cell;
    vec3 at = SheetPlace(worldPos - shift, uv - vec2(dot(shift, fTangent), dot(shift, fBitangent)), sheet, cell);
    return SampleSheet(at, gradX, gradY);
}

// The lava's texel at a world position (SheetPlace). gradX/gradY are the undisplaced screen gradients of uv: fract()
// jumps at a block edge, and the implicit ones would pick the coarsest mip there.
vec4 LavaLookup(vec3 worldPos, vec2 uv, vec2 sheet, vec2 gradX, vec2 gradY) {
    vec2 cell;
    vec3 at = SheetPlace(worldPos, uv, sheet, cell);
    vec2 block = mod(cell, sheet.y);
    vec3 shown = SampleSheet(at, gradX, gradY).rgb;

    // The patches: over many blocks the lake runs cooler here and hotter there, and carries more rock in one place
    // than another, so the pattern's repeat does not line up into a grid from above. Whole plates and whole rocks
    // change, never a wash: the tile's alpha is a key that names what each texel belongs to and that thing's rank
    // (see LavaKey*), read unfiltered, and the change is added to the filtered color so far lava keeps its mips.
    ivec2 size = textureSize(uSheetAtlas, 0).xy;
    ivec2 texel = min(ivec2(fract(uv) * vec2(size)), size - 1);
    vec4 own = SheetTexel(texel, at.z);
    float key = own.a * 255.0;
    if (key > 254.5 || key < LAVA_KEY_BRIGHT - 0.5) return vec4(shown, 1.0);
    vec2 p = cell + (vec2(texel) + 0.5) / vec2(size);
    float heat = LavaHeatField(p);
    if (key < LAVA_KEY_ROCK - 0.5) return vec4(shown + LavaPlateAt(own, heat) - own.rgb, 1.0);

    // A rock: in a bare patch the lower ranks sink, and the melt of another block of the pattern shows in its place
    float rank = (key - LAVA_KEY_ROCK) / LAVA_KEY_ROCK_STEPS;
    if (rank <= LavaRockShare(p)) return vec4(shown, 1.0);
    vec3 under = LAVA_RAMP[1];
    for (int i = 0; i < 2; i++) {
        vec2 other = mod(block + (i == 0 ? vec2(2.0, 1.0) : vec2(1.0, 3.0)), sheet.y);
        vec4 there = SheetTexel(texel, sheet.x + other.y * sheet.y + other.x);
        float thereKey = there.a * 255.0;
        if (thereKey > LAVA_KEY_ROCK - 0.5 && thereKey < 254.5) continue;
        under = thereKey > 254.5 ? there.rgb : LavaPlateAt(there, heat);
        break;
    }
    return vec4(shown + under - own.rgb, 1.0);
}

// The lava glow pulse's field: two octaves of value noise drifting slowly against each other, so
// broad patches of the surface brighten and dim over seconds. 0..1. GL-free twin: LavaPulse.Field.
float LavaPulseField(vec2 p, float t) {
    return 0.6 * ValueNoise(p * 0.22 + vec2(t * 0.11, -t * 0.07))
         + 0.4 * ValueNoise(p * 0.47 + vec2(-t * 0.09, t * 0.13));
}

// The forcefield's honeycomb: p in lattice units, cell centers one unit apart on a triangular lattice; 0 inside a cell,
// rising to 1 on its edge (the nearest center's hexagonal distance reaches 0.5 there). GL-free twin:
// ForcefieldShimmer.HexEdge.
float ForcefieldHexEdge(vec2 p) {
    const vec2 r = vec2(1.0, 1.7320508);
    vec2 a = mod(p, r) - 0.5 * r;
    vec2 b = mod(p - 0.5 * r, r) - 0.5 * r;
    vec2 q = abs(dot(a, a) < dot(b, b) ? a : b);
    return smoothstep(0.42, 0.5, max(q.x, dot(q, vec2(0.5, 0.8660254))));
}

// The forcefield film's alpha at a face point (face: its coordinates along the face's tangent and bitangent), seen at
// cosView (V.N, from either side) from dist blocks: a bare film, a rim toward a graze, the honeycomb's edges showing only
// in patches drifting on the value noise and a narrow band climbing the dome (a crest every ~14 blocks, ~2.9 blocks a
// second); the honeycomb and the band fade out with distance before a cell turns subpixel. GL-free twin:
// ForcefieldShimmer.Alpha.
float ForcefieldAlpha(vec2 face, vec3 world, float cosView, float t, float dist) {
    float graze = 1.0 - abs(cosView);
    float film = uForcefieldTerms.x + uForcefieldTerms.y * graze * graze * graze;
    float detail = 1.0 - smoothstep(uForcefieldFade.x, uForcefieldFade.y, dist);
    float edge = ForcefieldHexEdge(face * uForcefieldCells);
    float flicker = ValueNoise(world.xz * 0.35 + vec2(t * 0.23, -t * 0.17) + world.y * 0.5);
    float band = 0.5 + 0.5 * sin(world.y * 0.45 - t * 1.3);
    band *= band;
    band *= band;
    band *= band;
    float sparkle = uForcefieldTerms.z * edge * smoothstep(0.4, 0.8, flicker) + uForcefieldTerms.w * band * (0.5 + 0.5 * edge);
    return clamp(uForcefield * (film + detail * sparkle), 0.0, 1.0);
}

// A 0..1 value of the honeycomb cell a point lies in (p in lattice units, as ForcefieldHexEdge): its center, counted in half
// steps of the lattice, hashed.
float ForcefieldCellHash(vec2 p) {
    const vec2 r = vec2(1.0, 1.7320508);
    vec2 a = mod(p, r) - 0.5 * r;
    vec2 b = mod(p - 0.5 * r, r) - 0.5 * r;
    vec2 center = p - (dot(a, a) < dot(b, b) ? a : b);
    return Hash12(floor(center * 2.0 / r + 0.5));
}

// The light in a struck forcefield at a face point (face, world and dist as in ForcefieldAlpha), as an alpha to lay over the
// film's own; negative where the film is gone. Rings run out from the hit and leave the honeycomb lit; then it dissolves from
// the hit outward, cell by cell and in patches, each cell flaring up right before it goes. heat (0..1) is how much of the
// light is a ring's crest or such a flare, which burn paler than the lit film. GL-free twin: ForcefieldDissolve (Charge,
// Ring, GoneAt).
float ForcefieldStruck(vec2 face, vec3 world, float dist, out float heat) {
    heat = 0.0;
    float reach = uForcefieldDissolve.x;
    float away = distance(world, uForcefieldHit.xyz);
    if (uForcefieldHit.w < 0.0 || away > reach + 2.0) return 0.0;

    float share = clamp(away / reach, 0.0, 1.0);
    float patches = smoothstep(0.2, 0.8, ValueNoise(world.xz * 0.38 + world.y * vec2(0.41, -0.29)));
    float noise = 0.4 * ForcefieldCellHash(face * uForcefieldCells) + 0.6 * patches;
    float left = mix(share, noise, uForcefieldCharge.z) - uForcefieldDissolve.y;
    if (left <= 0.0 || uForcefieldDissolve.y >= 1.0) return -1.0;

    float edge = mix(0.35, ForcefieldHexEdge(face * uForcefieldCells), 1.0 - smoothstep(60.0, 120.0, dist));
    float behind = uForcefieldHit.w * uForcefieldRings.x - away;
    float charge = smoothstep(0.0, 3.0, behind);
    float phase = fract(max(behind, 0.0) / uForcefieldRings.y);
    float ring = step(0.0, behind) * smoothstep(0.0, 0.08, phase) * (1.0 - smoothstep(0.08, 0.6, phase)) * (1.0 - 0.6 * share);
    // Once the dissolve runs, the film thins toward its front
    float begun = clamp(uForcefieldDissolve.y * 12.0, 0.0, 1.0);
    float thin = 1.0 - 0.6 * begun * (1.0 - smoothstep(0.0, 0.4, left));
    float flare = begun * (1.0 - smoothstep(0.0, uForcefieldRings.w, left));
    float lit = thin * charge * (uForcefieldCharge.x + uForcefieldCharge.y * edge);
    float hot = ring * thin * uForcefieldRings.z * (0.25 + 0.75 * edge) + flare * (0.3 + 0.5 * edge);
    heat = hot / max(lit + hot, 1e-4);
    return clamp(lit + hot, 0.0, 0.95);
}

// FoamField carried along a flow by the same bounded two-phase flow map FlowWaveNormal uses, so
// foam on a stream travels downstream with the ripples and cells of different flow never seam.
float FlowFoam(vec2 p, float t, vec2 flow) {
    float fs = length(flow);
    if (fs < 1e-3 || uWaterFlowPeriod <= 0.0) return FoamField(p, t);
    float ph0 = fract(t / uWaterFlowPeriod);
    float ph1 = fract(ph0 + 0.5);
    vec2 span = flow * uWaterFlowScroll * uWaterFlowPeriod;
    return FoamField(p - span * ph0, t) * (1.0 - abs(2.0 * ph0 - 1.0))
         + FoamField(p - span * ph1, t) * (1.0 - abs(2.0 * ph1 - 1.0));
}

// Block-light flicker, desynchronized by position. Each corner of a coarse xz lattice
// (FlickerCell blocks apart) flickers on its own hashed phase and the four corner VALUES are
// blended bilinearly. Blending the phase instead would turn the flicker into a wave sweeping
// across a wall (the phase gradient reads as motion) and would wrap around at 2*pi midway
// between corners; a per-cell step with no blend would put a seam on every cell edge.
const float FlickerCell = 6.0;

float FlickAt(vec2 c) {
    float ph = Hash12(c) * 6.2831853;
    return 0.9 + 0.1 * sin(uTime * 9.0 + ph) * sin(uTime * 7.3 + 1.7 + ph * 1.7);
}

float BlockFlicker(vec3 p) {
    vec2 q = p.xz / FlickerCell;
    vec2 i = floor(q);
    vec2 f = smoothstep(0.0, 1.0, fract(q));
    float a = FlickAt(i);
    float b = FlickAt(i + vec2(1.0, 0.0));
    float c = FlickAt(i + vec2(0.0, 1.0));
    float d = FlickAt(i + vec2(1.0, 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

// Scales a screen-space tap offset down to nothing as its base point nears the screen edge, so a
// refracted or reflected lookup fades back to the straight sample instead of clamping onto the
// border texel and smearing it into a streak. The fade is sized from the offset actually applied
// rather than a fixed margin, which keeps the tap on screen at any refraction slider value: the
// move stays under 0.75 * e until the edge distance e reaches 1.5 * |off|, and past that
// |off| <= e anyway.
vec2 FadeTapOffset(vec2 base, vec2 off) {
    float e = min(min(base.x, base.y), min(1.0 - base.x, 1.0 - base.y));
    return off * smoothstep(0.0, max(length(off), 1e-4) * 1.5, e);
}

// The net of sunlight the water throws on its bed, 0 (none) to about 1.5 (a knot), at a point of the water plane: the
// alpha of the water's own sheet (tools/generate-fluid-textures.py: 128 none, 255 a knot), so it is crisp texels of a few
// tones, drifting as a whole and shifting frame by frame. gradX/gradY are p's undisplaced screen gradients.
float Caustics(vec2 p, vec2 gradX, vec2 gradY) {
    vec2 sheet = SheetOf(uWaterLayer);
    if (sheet.y < 0.5) return 0.0;
    p = (floor(p * SnowTexels) + 0.5 + floor(uTime * vec2(3.0, 1.0))) / SnowTexels;
    vec2 block = mod(floor(p), sheet.y);
    float net = SampleSheet(vec3(fract(p), sheet.x + block.y * sheet.y + block.x), gradX, gradY).a;
    net = clamp(net * 2.008 - 1.008, 0.0, 1.0);
    return net * (0.6 + 0.9 * net);
}

// pcg3d (Jarzynski & Olano 2020): three well-mixed 32-bit hashes of an integer cell. Integer
// math, so a texel far from the origin hashes as well as one beside it.
uvec3 Pcg3d(uvec3 v) {
    v = v * 1664525u + 1013904223u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    v ^= v >> 16u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    return v;
}

// Snow sparkle: a few texels of the snow tile carry an ice-crystal facet tilted at random off
// the face, and a facet glints - its texel flashes with mirrored sun - while the half vector
// between the eye and the sun lines up with it. The texel and its facet are a hash of the texel's place in
// texture-pixel space on the face's own plane, so they stay put on the surface, while the half
// vector moves with the camera and the sun: glints come and go as you move. 0..1, before the
// caller's sun gate.
float SnowGlint(vec3 wp, vec3 N, vec3 T, vec3 B, vec3 V) {
    vec2 st = vec2(dot(wp, T), dot(wp, B)) * SnowTexels;
    // Which plane of faces: a face sits on a texel boundary, so the rounded depth is stable on
    // it and differs between a face and the one behind it (the sign follows the normal).
    float plane = floor(dot(wp, N) * SnowTexels + 0.5);
    vec2 texel = floor(st);
    vec3 h = vec3(Pcg3d(uvec3(ivec3(int(texel.x), int(texel.y), int(plane))))) / 4294967295.0;
    if (h.x >= uSnowSparkleDensity) return 0.0;
    // The facet: loose crystals lie every which way, so its normal is a cosine-weighted random
    // direction over the face's hemisphere, picked by the other two hashes. Some facet then
    // catches the sun from any viewpoint the face is lit from, most of them toward the sun.
    float phi = 6.2831853 * h.y;
    float sinT = sqrt(1.0 - h.z);
    vec3 facet = (T * cos(phi) + B * sin(phi)) * sinT + N * sqrt(h.z);
    vec3 H = normalize(V + uSunDir);
    // A narrow mirror lobe (full within ~5 degrees, gone past ~9): only a small share of the
    // facets catch the sun from any one place, and a step of the camera hands the glint to
    // others. The whole texel lights, a square on the art's own pixel grid.
    return smoothstep(0.988, 0.996, dot(facet, H));
}

// Ore glint: a uOreGlintShape.y share of the texels are sparkle centers, hashed from their place
// on the face's plane in texture-pixel space as the snow glint does (salted so the two never pick
// the same texels), and a center counts only on an ore grain (its material mask, sampled at the
// center, passes uOreGlintShape.x), so the stone around the grains never sparkles. Each center runs
// its own cycle (a hashed period between uOreGlintPeriod.x and .y seconds and a hashed phase) and is
// lit for a uOreGlintShape.z share of it, stepping through three pixel-art frames: a dot, a plus
// (the dot and its four neighbors) and the plus without its center, then dark again. This texel
// looks at itself and its four neighbors as possible centers. 0..1, before the caller's gates.
// GL-free twin: OreGlint.Cycle / Frame / Level (the frame levels are its constants).
float OreGlintLevel(int frame, bool center) {
    if (frame == 0) return center ? 0.6 : 0.0;
    if (frame == 1) return center ? 1.0 : 0.45;
    if (frame == 2) return center ? 0.0 : 0.3;
    return 0.0;
}

float OreGlint(vec3 wp, vec3 N, vec3 T, vec3 B, vec2 uv, float layer, float t) {
    vec2 texel = floor(vec2(dot(wp, T), dot(wp, B)) * SnowTexels);
    float plane = floor(dot(wp, N) * SnowTexels + 0.5);
    const ivec2 offsets[5] = ivec2[5](ivec2(0, 0), ivec2(1, 0), ivec2(-1, 0), ivec2(0, 1), ivec2(0, -1));
    float glint = 0.0;
    for (int i = 0; i < 5; i++) {
        vec2 c = texel - vec2(offsets[i]);
        vec3 h = vec3(Pcg3d(uvec3(ivec3(int(c.x), int(c.y), int(plane))) + uvec3(0u, 0u, 0x9E3779B9u))) / 4294967295.0;
        if (h.x >= uOreGlintShape.y) continue;
        float cyc = fract(t / mix(uOreGlintPeriod.x, uOreGlintPeriod.y, h.y) + h.z);
        if (cyc >= uOreGlintShape.z) continue;
        if (texture(uMaterialAtlas, vec3(uv - vec2(offsets[i]) / SnowTexels, layer)).a < uOreGlintShape.x) continue;
        int frame = int(cyc / uOreGlintShape.z * 3.0);
        glint = max(glint, OreGlintLevel(frame, i == 0));
    }
    return glint;
}

// The slope of the fine ripples a fluid's mirrored sun breaks on: crossed waves about a third of a block to three blocks long,
// bent by each other so they never line up into a grid. Shading only: nothing else of the surface moves with them.
vec2 SunRippleSlope(vec2 p, float t) {
    p += 0.35 * vec2(sin(p.y * 1.3 + t * 0.40), sin(p.x * 1.1 - t * 0.35));
    vec2 g = 0.45 * cos(dot(p, vec2(1.9, 0.9)) + t * 0.9) * vec2(0.90, 0.43);
    g += 0.45 * cos(dot(p, vec2(-1.6, 3.1)) + t * 1.2) * vec2(-0.46, 0.89);
    g += 0.35 * cos(dot(p, vec2(5.2, -3.4)) - t * 1.6) * vec2(0.84, -0.55);
    g += 0.25 * cos(dot(p, vec2(6.1, 7.4)) + t * 2.1) * vec2(0.64, 0.77);
    return g;
}

// The sun as a glossy fluid mirrors it: a small disc with a crisp edge, broken into bright shards by the ripples.
// A wide soft lobe instead smears over a whole pool, whose swell is far longer than the pool, and reads as a matte
// surface. Far off, where a pixel covers more of the ripples' slope than the disc is wide, the edge softens and the light
// thins with it, so the shards melt into a path instead of shimmering. 0..1, before the caller's gates.
float SunOnFluid(vec3 n, vec3 V, vec3 pos, float ripple, float t) {
    if (uFluidSun.x <= 0.0 || uSunDir.y <= 0.0) return 0.0;
    vec2 g = n.y > 0.5 ? SunRippleSlope(pos.xz, t) * ripple : vec2(0.0);
    vec3 R = reflect(-V, normalize(n - vec3(g.x, 0.0, g.y)));
    float off = sqrt(max(2.0 - 2.0 * dot(R, uSunDir), 0.0));
    float pixel = distance(uCameraPos, pos) * uInvViewport.y * 1.2 / max(V.y, 0.15);
    float radius = uFluidSun.y;
    float soft = max(radius * 0.2, pixel * ripple * 8.0);
    float disc = 1.0 - smoothstep(max(radius - soft, 0.0), radius + soft, off);
    return disc * min(1.0, 2.0 * radius / (radius + soft));
}

// Sun glitter on the waves: the water plane is cut into uWaterGlitterCells cells per block, and a
// uWaterGlitterDensity share of them carries a tiny facet tilted at random up to uWaterGlitterTilt
// off the wave normal. A facet mirrors the sun while the eye/sun half vector lines up with it, the
// snow glint's narrow lobe, so the sparkles gather where the waves already face the half vector:
// along the sun's reflection path. Each cell re-rolls its facet uWaterGlitterRate times a second on
// its own phase and fades in and out within each roll, so the sparkles dance without popping. The
// light is a small round point at a hashed spot in its cell, never the whole cell, so a near
// sparkle reads as a point of sun rather than a lit square. 0..1, before the caller's gates.
// GL-free twin: WaterGlitter.Sparkle / Life / Spot.
float WaterGlitterAt(vec2 xz, vec3 nW, vec3 H, float t) {
    vec2 g = xz * uWaterGlitterCells;
    vec2 cell = floor(g);
    ivec2 ic = ivec2(int(cell.x), int(cell.y));
    vec3 c0 = vec3(Pcg3d(uvec3(ivec3(ic, 0)) + uvec3(0u, 0u, 0x68E31DA4u))) / 4294967295.0;
    float spot = 1.0 - smoothstep(0.12, 0.28, length(fract(g) - (0.3 + 0.4 * c0.yz)));
    if (spot <= 0.0) return 0.0;
    float tt = t * uWaterGlitterRate + c0.x;
    vec3 h = vec3(Pcg3d(uvec3(ivec3(ic, int(floor(tt)))) + uvec3(0x1B56C4E9u, 0u, 0u))) / 4294967295.0;
    if (h.x >= uWaterGlitterDensity) return 0.0;
    vec3 t1 = normalize(cross(nW, vec3(0.0, 0.0, 1.0)));
    vec3 t2 = cross(nW, t1);
    float phi = 6.2831853 * h.y;
    vec3 facet = normalize(nW + (t1 * cos(phi) + t2 * sin(phi)) * (uWaterGlitterTilt * sqrt(h.z)));
    return smoothstep(0.9980, 0.9996, dot(facet, H)) * sin(3.14159265 * fract(tt)) * spot;
}

// Schlick fresnel with the water/wet-surface F0 of 0.06, shared by the ore path and the wet
// sheen. GL-free twin: SurfaceFresnel.Schlick. The water surface keeps its own inline copies,
// which carry the inside-view total-internal-reflection variants.
float Schlick(float cosT) {
    return 0.06 + 0.94 * pow(1.0 - cosT, 5.0);
}

// Ambient and sky-mirror share of a fragment: skylight itself, so a sealed room (fSun 0) gets no
// daylight bounce and is lit by torch, point and emissive light alone (twin: SkyAmbient.Gate).
float SkyGate(float sun) { return clamp(sun, 0.0, 1.0); }

// The sky realm's own ambient floor where the skylight does not reach, a little stronger from below, where the bright
// haze and the clouds lie. By the fragment's height, not the eye's. Twin: LayerClimate.SkyFloorShare.
float SkyFloorShare(float y, float sun, float up)
{
    float rise = clamp((y - uSkyFloorRise.x) * uSkyFloorRise.y, 0.0, 1.0);
    return rise * rise * (3.0 - 2.0 * rise) * (1.0 - SkyGate(sun)) * (1.0 - 0.18 * up);
}

// The distance fog's share, two squared ramps: the haze that ends at hazeFar whatever the far distance, and the fog that hides
// the last terrain at far (Effects/Sky/DistanceFog)
float FogAmount(float d, float near, float far, float hazeFar) {
    float fog = clamp((d - near) / (far - near), 0.0, 1.0);
    float haze = clamp((d - near) / (hazeFar - near), 0.0, 1.0);
    return mix(fog * fog, haze * haze, uFogHazeShare);
}

// Night vision folded into a fragment's light: the root of the sum of the squares lifts the dark to uNightVision, leaves what
// is brighter nearly alone and has no edge in between. The dim floor keeps a little of the faces' directions.
vec3 NightVision(vec3 light, vec3 n)
{
    if (uNightVision.g <= 0.0) return light;
    vec3 least = uNightVision * (0.84 + 0.12 * n.y + 0.06 * (abs(n.x) - abs(n.z)));
    return sqrt(light * light + least * least);
}

// How much of a texel is foam in a wave (0 none, 1 whole): a broken line along the front, a lace of holes torn open behind it,
// and what is left of that when it runs back. d = blocks behind the front, q = the texel's place in the pattern, which rides
// with the wave.
float ShoreFoam(Shore s, ShoreWave w, vec2 q, float d) {
    float near = 1.0 - smoothstep(0.3, uShoreWaves[s.fluid].y * 0.85, w.front);
    float foam = near * w.height * min(w.power * 1.3, 1.0) * uShoreWash[s.fluid].z;
    if (foam <= 0.01 || d < -0.12 || d > 2.6) return 0.0;
    float clump = 0.6 * ShoreNoise(q * 2.6) + 0.4 * ShoreNoise(q * 7.0 + 9.0);
    float lace = 1.0 - abs(2.0 * (0.65 * ShoreNoise(q * 1.9 + 20.0) + 0.35 * ShoreNoise(q * 4.3)) - 1.0);
    float line = smoothstep(-0.12, 0.0, d) * (1.0 - smoothstep(0.04, 0.42, d));
    float trail = smoothstep(0.0, 0.15, d) * (1.0 - smoothstep(0.4, 2.6, d));
    float whole = step(1.0 - foam * line, 0.12 + 0.88 * clump);
    float torn = step(1.0 - 0.2 * foam * trail, lace);
    return max(whole * 0.72, torn * 0.5 * foam);
}

// How much of a texel of thrown fluid is foam, 0 or 1: ragged clumps on the texel grid that ride the fluid up
float ThrownFoam() {
    vec2 texel = floor(fTexCoord * SnowTexels);
    float clump = 0.65 * ValueNoise(texel * 0.25) + 0.35 * Hash12(texel);
    return step(1.0 - (fThrown - 1.0) * 0.9, clump);
}

void main() {
    // The reflection pass clips everything below the sea surface out of the mirror.
    if (fWorldPos.y < uClipY) discard;
    // ponytail: the water flag (254) and the opaque-foliage flag (253: far LOD crowns, closed-style leaves) ride in
    // fColor.a (255 = everything else); vertex alpha is otherwise unused. Decode the
    // exact byte so the foliage flag is never mistaken for water.
    int alphaByte = int(fColor.a * 255.0 + 0.5);
#ifdef OPAQUE_ONLY
    // The opaque chunk, LOD and mirror passes' program (RenderManager.OpaqueChunks): no fluid quad is
    // ever in their meshes, so the compiler drops every water branch below
    const bool isWater = false;
#else
    bool isWater = (alphaByte == 254);
    // A one-sided translucent block (252, ice: BlockType.OneSided) is a tinted solid volume: the
    // translucent pass keeps back faces (glass, a water surface seen from below), so drop its far side
    // here, or it blends in behind the near one only where it happened to draw first.
    if (alphaByte == 252 && !gl_FrontFacing) discard;
#endif
    bool lodLeaves = (alphaByte == 253);
    // What the fragment emits on its own (lava, emissive tiles), added to the glow buffer below
    vec3 emit = vec3(0.0);
    float wob1 = 0.0;
    float wob2 = 0.0;
    if (isWater) {
        // Animated ripple phases; they wobble the lighting normal below, never the UVs
        // (shifting UVs would bleed across atlas tile borders).
        wob1 = sin(fWorldPos.x * 2.1 + uTime * 1.6 + sin(fWorldPos.z * 1.7 + uTime * 1.1));
        wob2 = sin(fWorldPos.z * 2.7 - uTime * 1.9 + sin(fWorldPos.x * 1.3 - uTime * 0.8));
    }
    bool isLava = isWater && abs(float(fLayer) - uLavaLayer) < 0.5;
    bool isOil = isWater && abs(float(fLayer) - uOilLayer) < 0.5;
    // The wave on a shore, on the texel grid as every surface pattern is. shoreFoam: how much of the texel is in the broken line
    // of its front; shoreRise: the slope it gives the surface; shorePattern: a pattern's place that rides with it
    Shore shore = Shore(0.0, 0.0, 0.0, 0.0, 0);
    ShoreWave wave;
    float shoreFoam = 0.0;
    float behindFront = 0.0;
    vec2 shoreRise = vec2(0.0);
    vec2 shorePattern = vec2(0.0);
    vec3 shoreDrag = vec3(0.0);
    bool onWall = false; // the sheet stands on a wall, and lies on the top of one it washes over
    if (isWater) {
        onWall = uShoreSheet != 0 && fThrown < 0.5 && abs(fNormal.y) < 0.5;
        if ((fNormal.y > 0.5 || onWall) && fThrown < 0.5) shore = ShoreAt(fWorldPos.xz);
        float rise = fWorldPos.y - shore.level - 1.0;
        if (uShoreSheet == 0 && abs(rise) > 0.7) shore.strength = 0.0;
        if (shore.strength > 0.0) {
            vec3 texel = (floor(fWorldPos * SnowTexels + 0.001) + 0.5) / SnowTexels;
            Shore there = ShoreAt(texel.xz);
            wave = ShoreWaveAt(there, texel.xz, 0.0);
            vec2 outward = ShoreOut(texel.xz);
            shorePattern = texel.xz - outward * wave.front;
            behindFront = ShoreBehind(there, wave, texel, onWall) + 0.16 * (ShoreNoise(texel.xz * 3.1) - 0.5);
            if (onWall) shorePattern = vec2(abs(fNormal.x) > 0.5 ? texel.z : texel.x, texel.y - ShoreSurface(there) - wave.climb * wave.up);
            // Up a wall the front has left the surface, and its line with it
            else if (rise <= 0.7) behindFront += 0.5 * (1.0 - there.spill) * smoothstep(0.0, 0.2, wave.up);
            shoreFoam = ShoreFoam(there, wave, shorePattern, behindFront);
            if (uShoreSheet == 0)
                shoreRise = ShoreOut(fWorldPos.xz)
                    * ((ShoreLift(wave, shore, shore.dist + 0.1) - ShoreLift(wave, shore, shore.dist - 0.1)) * 8.0);
            float thick = uShoreBody[shore.fluid].x;
            if (thick > 0.0) {
                // A thick fluid's skin is pushed along, and over the edge with what spills; its front is round
                shoreDrag = onWall ? vec3(0.0, wave.climb * wave.up, 0.0)
                    : vec3(outward.x, 0.0, outward.y) * (min(wave.front, 0.0) * (1.0 - smoothstep(0.0, 2.5, there.dist)));
                shoreDrag = floor(shoreDrag * SnowTexels + 0.5) / SnowTexels;
                float t = clamp(behindFront / 0.45, 0.0, 1.0);
                if (uShoreSheet != 0 && !onWall)
                    shoreRise = outward * min(thick * (1.0 - t) / (0.45 * sqrt(max(t * (2.0 - t), 0.05))), 0.8);
            }
        }
    }
    // The layer a spritesheet's fragment samples is picked by the clock (the frame) and by where it lies in the world
    // (the block of the pattern), never by the mesh.
    vec2 sheet = SheetOf(float(fLayer));
    vec4 texColor;
    // Thrown fluid carries the pattern along: where it lies is its own texture coordinate, not the world's
    vec3 sheetAt = fThrown > 0.5 ? fTangent * fTexCoord.x + fBitangent * fTexCoord.y : fWorldPos;
    vec2 sheetUv = fTexCoord;
    // A spilled sheet lies in the pattern of the fluid it came from
    if (uShoreSheet != 0 && fThrown < 0.5) sheetUv = vec2(dot(fWorldPos, fTangent), dot(fWorldPos, fBitangent));
    if (sheet.y < 0.5) {
        texColor = texture(uTextureAtlas, vec3(fTexCoord, float(fLayer)));
    } else {
        vec2 gradX = dFdx(sheetUv), gradY = dFdy(sheetUv);
        sheetAt -= shoreDrag;
        sheetUv -= vec2(dot(shoreDrag, fTangent), dot(shoreDrag, fBitangent));
#ifdef CHUNK_DRAW
        const bool inPlace = true;
#else
        bool inPlace = isWater;   // a falling chip or a carried vessel would run through the pattern
#endif
        texColor = isLava ? LavaLookup(sheetAt, sheetUv, sheet, gradX, gradY)
            : inPlace ? FlowingSheet(sheetAt, sheetUv, sheet, isOil ? 0.3 : 1.0, gradX, gradY)
            : SampleSheet(vec3(fract(fTexCoord), sheet.x), gradX, gradY);
        // The waters' tile alpha is no opacity (Caustics, the film): standing in a vessel they are plain opaque liquids
        if (!isWater) texColor.a = 1.0;
    }
    if (uShoreSheet != 0) {
        if (fThrown > 0.5 ? distance((floor(fTexCoord * 5.0) + 0.5) / 5.0, vec2(0.5)) > 0.45 // a drop, five texels across
            : shore.strength <= 0.0 || behindFront < 0.0 || wave.up < 0.01) discard;
    }
    // A stirred lava surface: its texture is dragged along the flow, snapped to the texel grid like every surface
    // effect. Two copies of the drag half a cycle apart, each texel showing one of them (never a blend of both), so
    // the pattern keeps moving without ever stretching for good.
    vec3 lavaStir = vec3(0.0);
    vec2 lavaStirSlope = vec2(0.0);
    float lavaStirPhase = 0.0;
    if (isLava && uLavaStirCount > 0 && fNormal.y > 0.5) {
        vec2 stirTexel = floor(fWorldPos.xz * SnowTexels);
        lavaStir = LavaStirAt(vec3((stirTexel.x + 0.5) / SnowTexels, fWorldPos.y, (stirTexel.y + 0.5) / SnowTexels),
            lavaStirSlope);
        if (dot(lavaStir.xy, lavaStir.xy) > 1e-5) {
            float ph = fract(uTime * uLavaStirDrag.x);
            lavaStirPhase = Hash12(stirTexel) < 1.0 - abs(2.0 * ph - 1.0) ? ph : fract(ph + 0.5);
            // A whole number of texels, so the dragged pattern stays on the grid
            vec3 drag = floor(vec3(lavaStir.x, 0.0, lavaStir.y) * (lavaStirPhase * SnowTexels) + 0.5) / SnowTexels;
            texColor = LavaLookup(fWorldPos - drag, fTexCoord - vec2(dot(drag, fTangent), dot(drag, fBitangent)),
                sheet, dFdx(fTexCoord), dFdy(fTexCoord));
        }
    }
    // Leaf tiles have transparent holes; cut them out so the canopy sees through instead of
    // blending ghosts. The cutoff is a uniform: the opaque pass uses 0.5 for the leaf holes,
    // the translucent pass uses 0 so glass's faint interior blends instead of vanishing.
    // Far LOD crowns are opaque instead: holes fall back to the average leaf color so no
    // sky shows through the magnified texels. Chunk leaves take the same path while the Fancy
    // Leaves setting is off (LeafStyle), whose crowns are hollow behind their culled inner faces.
    if (lodLeaves) {
        // A biome-tinted canopy falls back to its textureless tile's gray (sRGB 98/255,
        // SurfaceShadingConfig.BiomeTintTextureGray, decoded) so the tint still applies in the holes.
        vec3 leafRgb = texColor.a < 0.5 ? (fTintGain > 1.0 ? vec3(0.1221) : uLodLeafColor) : texColor.rgb;
        texColor = vec4(leafRgb, 1.0);
    } else if (texColor.a < uAlphaCutoff) discard;
    vec3 albedo = texColor.rgb * fColor.rgb * fTintGain; // biome tint gain, see test-vertex.glsl
    if (uCaveFoliage.a > 0.0) {
        float green = fTintGain > 1.0 ? 1.0 : 0.0;
#ifdef CHUNK_DRAW
        // The moss and the vines are green in their own tiles; a blue-green (the duskfig) stays as it is
        green = max(green, smoothstep(0.1, 0.5, (albedo.g - max(albedo.r, albedo.b)) / max(albedo.g, 1e-4)));
#endif
        albedo = mix(albedo, uCaveFoliage.rgb * dot(albedo, vec3(0.2126, 0.7152, 0.0722)), uCaveFoliage.a * green * (1.0 - SkyGate(fSun)));
    }
    // The share of its own glow a decaying body still has, and its rim's
    vec2 decayGlow = vec2(1.0, 0.0);
#ifndef CHUNK_DRAW
    if (fWither.a > 0.0 || fDissolve.x > 0.0 || fOvergrowth > 0.0) decayGlow = Decay(albedo, normalize(fNormal));
#endif
    // Hit flash tints the albedo before lighting, so it goes dark with the scene instead of
    // glowing like the emissive uFlash mix at the end. A status tint goes under it, so a hit
    // still reads on a burning or frozen mob.
    albedo = mix(albedo, bodyStatusTint.rgb, bodyStatusTint.a);
    albedo = mix(albedo, vec3(1.0, 0.0, 0.0), bodyHitFlash * 0.6);
    vec3 N = normalize(fNormal);
    float ndl = max(dot(N, uSunDir), 0.0);
    float shadow = SampleShadow(fWorldPos, N, ndl, uShadowStrength);
    // Clouds dim the direct sun only; the ambient below stays untouched.
    float cloudShadow = CloudShadow(fWorldPos);
    shadow *= cloudShadow;
    // Blend between flat and directional so sides stay readable while the sun orbits;
    // the shadow term only ever dims the direct sun, never the ambient below
    vec3 sun = uSunColor * (fSun * uSunIntensity * (0.35 + 0.65 * ndl) * shadow);
    // Gated so unlit fragments (and the LOD horizon, which carries no block light) skip the
    // four-corner flicker lookup entirely
    float flick = fBlock > 0.0 ? BlockFlicker(fWorldPos) : 1.0;
    // The block-light ramp was tuned as a display-space gradient; raising it to ~2.2 in linear
    // light reproduces that falloff instead of letting every lamp pool spread twice as far.
    vec3 torch = fBlockTint * pow(fBlock * uTorchIntensity * flick, 2.2);
    vec3 pl = vec3(0.0);
    for (int i = 0; i < 8; i++) {
        if (i >= uNumPointLights) break;
        vec3 L = uPointPos[i] - fWorldPos;
        float pd = length(L);
        float att = 1.0 / (1.0 + 0.09 * pd + 0.032 * pd * pd);
        // Fires get a range window instead of a literal fBlock gate: a lit campfire or kiln
        // bakes no emission (its lit state is block-entity state), so fBlock is 0 around it
        // and a gate would switch the light off. The window bounds how far a fire leaks
        // through walls, and the half-Lambert facing term darkens a wall's back face while
        // keeping the floor pool bright. Lit fuses (below uFireLightStart) are untouched.
        float w = 1.0;
        if (i >= uFireLightStart && uFireLightRange > 0.0) {
            float r = clamp(1.0 - pd * pd / (uFireLightRange * uFireLightRange), 0.0, 1.0);
            w = r * r * clamp(dot(N, L / max(pd, 1e-4)) * 0.5 + 0.5, 0.0, 1.0);
        }
        pl += uPointColor[i] * (att * w);
    }
    // Ambient is skylight bounce, so it only reaches fragments the sky reaches (fSun).
    // Without this every sealed cave renders at full ambient brightness in daytime.
    // Block and point lights fill in where the sun doesn't reach but never stack on top of
    // it: the direct term is the stronger of the two, so a lamp can't push sunlit ground
    // past white at noon yet still lights caves and the night.
    // Hemispheric ambient: floors face the sky, while ceilings and overhangs see the warm,
    // darker bounce off the ground; side faces get the average of the two.
    vec3 hemi = mix(uGroundAmbient, uAmbient, 0.5 + 0.5 * N.y);
    vec3 light = hemi * SkyGate(fSun) + max(sun, torch + pl) + uRealmGlow
        + uSkyFloor * SkyFloorShare(fWorldPos.y, fSun, N.y);
    // The bed under glowing water is lit by it
    if (fSubmerged > 0.5) light += uCaveWaterGlow * (CaveBedLight * (1.0 - SkyGate(fSun)));
    light = NightVision(light, N);
    // The reflective tiles (the ores) carry their own sheen, so the wet and rim terms skip them
    // rather than stacking a second fresnel on top. fLayer is flat: this resolves per quad.
    bool oreTile = !isWater && uMaterialCount > 0 && int(fLayer) < uMaterialCount
        && uTileMaterials[fLayer].x > 0.0;
    // Wet albedo: a submerged face is wet only at or below its own baked water surface
    // (fWaterSurfaceY), so the dry top of a side face poking out of a thin flow keeps its color.
    // Water darkens what it soaks, so the albedo drops exactly once, here before the light
    // multiply, and the caustics below see the wet albedo too. GL-free twin:
    // SurfaceFresnel.WetWeight.
    float wet = (isWater || oreTile || fSubmerged < 0.5) ? 0.0 : step(fWorldPos.y, fWaterSurfaceY);
    float damp = 0.0;
#ifdef CHUNK_DRAW
    int dampFluid = 0;
    // Ground a wave ran over darkens too, by a strength of its own, and its color gets richer
    if (!isWater && !oreTile && wet <= 0.0) {
        damp = ShoreDamp(fWorldPos, N, dampFluid);
        vec4 look = uShoreDampLook[dampFluid];
        albedo = max(mix(vec3(dot(albedo, vec3(0.2126, 0.7152, 0.0722))), albedo, 1.0 + look.x * damp), vec3(0.0))
            * mix(1.0, look.z, damp);
    }
#endif
    albedo *= mix(1.0, uWetDarken, wet);
    vec3 col = albedo * light;
#ifdef CHUNK_DRAW
    // The film of water still on it mirrors a little of the sky and the sun; it is gone well before the ground is dry
    if (damp > 0.0 && N.y > 0.5) {
        vec3 Vd = normalize(uCameraPos - fWorldPos);
        float sheen = uShoreDampLook[dampFluid].y * damp * damp;
        vec3 skyD = mix(SkySample(reflect(-Vd, N)), uFogColor, uFogWet) * SkyGate(fSun);
        col = mix(col, skyD, sheen * Schlick(max(dot(Vd, N), 0.0)));
        col += uSunColor * (uSunIntensity * fSun * shadow * sheen * 0.35 * pow(max(dot(N, normalize(Vd + uSunDir)), 0.0), 60.0));
    }
#endif
#ifdef CHUNK_DRAW
    if (damp > 0.0 && uShoreDampLook[dampFluid].w > 0.0) {
        // Oil's stain: the muted hues of a thin film in slow bands, which turn with the eye
        vec3 texel = (floor((fWorldPos - N * 0.01) * SnowTexels) + 0.5) / SnowTexels;
        float graze = 1.0 - abs(dot(N, normalize(uCameraPos - fWorldPos)));
        float phase = 2.2 * ShoreNoise(texel.xz * 1.3 + texel.y) + 0.5 * ShoreNoise(texel.xz * 4.0 - texel.y) + 0.9 * graze;
        vec3 film = 0.5 + 0.5 * cos(6.2832 * (phase + vec3(0.0, 0.33, 0.67)));
        film = mix(vec3(dot(film, vec3(0.333))), film, 0.45);
        col += film * light * (0.09 * uShoreDampLook[dampFluid].w * damp * damp * (0.4 + graze));
    }
    if (damp > 0.0 && uShoreDampGlow[dampFluid].w > 0.0) {
        // Ground a glowing fluid lay on glows on, longest in a net of cracks, and reddens as it cools
        vec4 glowing = uShoreDampGlow[dampFluid];
        vec3 onTexel = (floor((fWorldPos - N * 0.01) * SnowTexels) + 0.5) / SnowTexels;
        vec2 q = vec2(dot(onTexel, fTangent), dot(onTexel, fBitangent));
        float crack = 1.0 - abs(2.0 * (0.7 * ShoreNoise(q * 3.3) + 0.3 * ShoreNoise(q * 9.0)) - 1.0);
        float heat = clamp((damp - 1.0) / glowing.w + 1.0, 0.0, 1.0);
        // The cracks close as it cools
        float open = mix(0.95, 0.4, heat);
        heat *= mix(0.08, 0.6, heat) + (1.0 - mix(0.08, 0.6, heat)) * smoothstep(open - 0.15, open + 0.1, crack);
        vec3 own = pow(glowing.rgb, vec3(1.0 + 1.5 * (1.0 - heat))) * heat;
        col += own;
        emit += own * 0.5;
    }
#endif
    // Wanted by the caustics and the refraction below as well as by the fog at the end
    float dist = distance(fWorldPos, uCameraPos);

    // Reflective surfaces: the ores. fLayer is a flat varying, so this branch resolves the same
    // way for every fragment of a quad and the diffuse tiles never pay for the texture fetch.
    if (oreTile) {
        vec4 tileMat = uTileMaterials[fLayer];
        // Highlights on a 32px tile alias hard once a texel goes subpixel, so the whole path
        // fades out with distance instead of sparkling along the horizon and through the LOD.
        float nearFade = 1.0 - smoothstep(48.0, 112.0, dist);
        if (nearFade > 0.0) {
            vec4 matSample = texture(uMaterialAtlas, vec3(fTexCoord, float(fLayer)));
            float metallic = tileMat.x * matSample.a;
            float roughness = clamp(tileMat.y, 0.02, 1.0);

            // Tangent-space normal. T and B are Chunk.TiledUv's u and v directions, which is
            // the convention the generator writes against (+G = +v).
            vec3 tn = matSample.rgb * 2.0 - 1.0;
            tn.xy *= tileMat.z;
            vec3 Nm = normalize(fTangent * tn.x + fBitangent * tn.y + N * tn.z);
            vec3 Vm = normalize(uCameraPos - fWorldPos);

            // Blinn-Phong exponent from roughness. The textbook 2/r^4 - 2 puts polished obsidian
            // past 150000, where only texels aimed exactly at the half vector light up and the
            // highlight aliases into single-pixel sparkle on a 32px tile; squaring lands it near
            // 550, right alongside the water glitter's own pow(ndh, 300). This is about aliasing,
            // not headroom, so it stays in linear/HDR.
            float shine = 2.0 / (roughness * roughness) - 2.0;
            vec3 Hm = normalize(Vm + uSunDir);
            // Gated by skylight and the shadow exactly as the water glitter is, or the highlight
            // shines through solid rock into sealed caves.
            // Scaled by metallic like the sky term below, and for the same reason: a rough
            // surface's lobe is broad enough to cover most of a face, so an unscaled one adds a
            // near-flat wash instead of a highlight - it turned coal into bright silver.
            float spec = pow(max(dot(Nm, Hm), 0.0), shine) * metallic * fSun * shadow
                       * smoothstep(0.0, 0.2, uSunIntensity);

            // Metals tint what they reflect. Taking the albedo's hue at full brightness rather
            // than the albedo itself matters here: these ores are very dark (obsidian's luma sits
            // near 0.1), so tinting by the raw color would extinguish the highlight it is meant
            // to color.
            float peak = max(max(albedo.r, albedo.g), max(albedo.b, 0.001));
            vec3 tint = mix(vec3(1.0), albedo / peak, metallic);

            // Grazing-weighted Schlick, the same one the water surface uses. An F0 derived from
            // metallic would instead mirror the flat sky color at full strength head-on and
            // flatten obsidian into a pale slab with no material left in it. Dimmed by skylight
            // so there is no sky to reflect underground.
            float F = Schlick(max(dot(Vm, Nm), 0.0));
            vec3 skyColor = uFogColor * SkyGate(fSun);

            // Metal is a dark body with a bright specular: the body pays for the highlight, so
            // the diffuse darkens by the same 0.6 it did before linear lighting. Easing that off
            // let the lifted body and the broad lobe below smear coal's specks into a gray wash.
            col *= 1.0 - metallic * 0.6 * nearFade;
            // The sky is mixed in, not added. A reflection replaces what the surface would
            // otherwise show, and adding it instead piled a whole extra sky on top of the albedo
            // at grazing angles, where F approaches 1 - obsidian came out pale blue rather than
            // black glass catching the sky. Capped below a full mirror so it keeps its own color.
            // Mixed in display space, like the dry-air fog: a linear mix of the sky over the
            // near-black ore body read as a pale blue slab once the sRGB encode lifted it.
            col = SrgbToLinear(mix(LinearToSrgb(min(col, vec3(1.0))), LinearToSrgb(min(skyColor, vec3(1.0))),
                                   F * metallic * 0.65 * nearFade));
            // Added in linear light, where the display encode lifts a small add on these
            // near-black texels far more than the same add did in display space; uOreSpecScale
            // (SurfaceShadingConfig.OreSpecLinearScale) brings the lift back to the old look.
            col += uSunColor * (spec * uSunIntensity * uOreSpecScale) * tint * nearFade;

            // Ore glint: now and then a grain sparkles, a dot that opens into a plus and fades as a
            // ring of four (see OreGlint). Only centered on the grains the material mask paints. Gated
            // like the snow glint by the direct sun the face really gets - skylight, a thresholded
            // shadow and cloud shadow, the sun on the face's side - and faded out with distance well
            // before a texel turns subpixel. Faint and in the ore's own hue leaned a little toward
            // white, so it reads as the ore catching light rather than a white pixel on top of it.
            if (uOreGlint > 0.0) {
                float gate = fSun * smoothstep(0.6, 0.95, shadow) * smoothstep(0.0, 0.15, ndl)
                           * smoothstep(0.0, 0.2, uSunIntensity) * (1.0 - smoothstep(uOreGlintFade.x, uOreGlintFade.y, dist));
                if (gate > 0.0) {
                    vec3 hue = mix(albedo / peak, vec3(1.0), uOreGlintShape.w);
                    col += uSunColor * hue * (uSunIntensity * uOreGlint * gate
                                              * OreGlint(fWorldPos, N, fTangent, fBitangent, fTexCoord, float(fLayer), uTime));
                }
            }
        }
    }

    // Snow sparkle, on the snow tile only (see SnowGlint). Gated by the direct sun the face
    // really gets - skylight, the shadow map and the cloud shadow (both already in shadow), the
    // sun on the face's own side and up - so the glints vanish in shadow and at night. A glint
    // mirrors the sun disc itself, so it wants nearly the full sun: the shadow term is
    // thresholded rather than scaled, or a shadow the low sun has faded (its strength drops as
    // the sun sets) or a thin cloud would still let dimmed glints through. Faded out
    // with distance before a texel turns subpixel and the glints would only shimmer, and at a
    // graze where the texels squash. Added in linear light like the ore highlight, so on snow
    // already past the tonemap clip (most of a sunny day's flat tops) it is swallowed by the clip.
    if (uSnowSparkle > 0.0 && !isWater && abs(float(fLayer) - uSnowLayer) < 0.5) {
        vec3 Vs = normalize(uCameraPos - fWorldPos);
        float gate = fSun * smoothstep(0.6, 0.95, shadow) * smoothstep(0.0, 0.15, ndl) * smoothstep(0.0, 0.2, uSunIntensity)
                   * (1.0 - smoothstep(14.0, 36.0, dist)) * smoothstep(0.08, 0.3, dot(N, Vs));
        if (gate > 0.0)
            col += uSunColor * (uSunIntensity * uSnowSparkle * gate
                                * SnowGlint(fWorldPos, N, fTangent, fBitangent, Vs));
    }

    // Leaf backlight, on leaf-sway faces only (canopy leaves and rooted plants, bit 5): a leaf
    // between the eye and the sun glows warm, lit through. The lobe is a power of how directly
    // the view ray points at the sun. Whether sunlight reaches this leaf at all is the shadow map
    // read a little toward the sun from it, with the sun as the normal: the faces the eye sees
    // from the dark side face away from the sun and read as self-shadowed at their own position,
    // so only a crown's thin, sunlit rim lets light through while leaves deep in its own shadow
    // stay dark. The shadow pass is untouched. GL-free twin: LeafBacklight.Weight.
    if (uLeafBacklight > 0.0 && fSwayFlag > 0.5) {
        float forward = dot((fWorldPos - uCameraPos) / max(dist, 1e-4), uSunDir);
        float gate = pow(max(forward, 0.0), uLeafBacklightPower) * fSun * cloudShadow
                   * smoothstep(0.0, 0.1, uSunDir.y) * smoothstep(0.0, 0.2, uSunIntensity) * (1.0 - uUnderwater);
        if (gate > 0.001) {
            float through = SampleShadow(fWorldPos + uSunDir * uLeafBacklightReach, uSunDir, 1.0, uShadowStrength);
            col += albedo * uLeafBacklightTint * uSunColor * (uSunIntensity * uLeafBacklight * gate * through);
        }
    }

    // Grass wind shimmer, on biome-tinted up faces only (the grass tops: bit 4, face 4; never the
    // swaying canopy nor the far crowns): soft bright bands lie across the wind and roll downwind
    // with the leaf sway's gusts. The pattern is read at the position carried back by the gusts'
    // traveled offset (uWindOffset), exactly as the sway samples its gust wave, and weighted by
    // that same gust, so the bands travel and swell with the canopy. It brightens the lit grass by
    // a share of its own light, so it darkens with shade and night, and fades out with distance
    // before a band turns into shimmering pixels. GL-free twin: GrassShimmer.
    if (uGrassShimmer > 0.0 && fTintGain > 1.0 && fSwayFlag < 0.5 && !lodLeaves && N.y > 0.5) {
        float fade = 1.0 - smoothstep(uGrassShimmerFadeNear, uGrassShimmerFadeFar, dist);
        if (fade > 0.0) {
            vec2 wd = uWind / max(length(uWind), 1e-6);
            vec2 g = fWorldPos.xz - uWindOffset;
            float along = dot(g, wd);
            float across = dot(g, vec2(-wd.y, wd.x));
            float k = 6.2831853 / uGrassShimmerWavelength;
            float wave = sin(along * k + 1.5 * sin(across * k * 0.31 + along * k * 0.17));
            float gust = 0.6 + 0.4 * sin(uTime * 0.5 + g.x * 0.08 + g.y * 0.06);
            col += albedo * light * (uGrassShimmer * fade * gust * smoothstep(0.35, 1.0, wave));
        }
    }

    // Sand wind ripples, on the up faces of the "windRipples" tiles (sand): stripes across the
    // wind, each a long windward rise and a short lee drop, meandering on a slow noise and snapped
    // to the tile's texel grid. A sun-free share lights the crests and darkens the troughs; the
    // rest is the sun on the ripple's tilted sides, so a low sun along the wind draws them
    // strongest and the night and shadows leave only the faint crest term. Static. GL-free twin:
    // SandRipple.
    if (uSandRipple > 0.0 && !isWater && fSwayFlag < 0.5 && N.y > 0.5
        && any(lessThan(abs(vec4(float(fLayer)) - uSandRippleLayers), uSandRippleReach))) {
        float fade = 1.0 - smoothstep(uSandRippleFade.x, uSandRippleFade.y, dist);
        if (fade > 0.0) {
            vec2 p = (floor(fWorldPos.xz * SnowTexels) + 0.5) / SnowTexels;
            vec2 wd = normalize(uSandRippleWind);
            float along = dot(p, wd);
            float across = dot(p, vec2(-wd.y, wd.x));
            float meander = uSandRippleShape.z * (ValueNoise(p * 0.09) - 0.5) + 0.35 * sin(across * 0.41);
            float phase = fract((along + meander) / uSandRippleShape.x);
            float stoss = uSandRippleShape.y;
            float h = phase < stoss ? phase / stoss : (1.0 - phase) / (1.0 - stoss);
            float tilt = phase < stoss ? 0.45 : -1.0;
            float toward = -dot(wd, uSunDir.xz);
            float sunGate = fSun * shadow * smoothstep(0.0, 0.2, uSunIntensity);
            float amp = 0.45 + 0.55 * ValueNoise(p * 0.05 + vec2(17.3, 4.1));
            float ripple = clamp(uSandRippleShape.w * (2.0 * h - 1.0)
                                 + (1.0 - uSandRippleShape.w) * tilt * toward * sunGate, -1.0, 1.0);
            col *= 1.0 + uSandRipple * fade * amp * ripple;
        }
    }

    // Ice glint, on the ice tile only (a separate tile term like the snow sparkle, not the ore
    // material path): a Schlick-weighted mirror of the sky in the reflected direction, mixed in like
    // the ore's sky so a grazing face turns sky-colored rather than piling a sky on top, and a Blinn
    // sun highlight added in linear light. The sky is dimmed by skylight (nothing to mirror
    // underground) and the highlight is gated by the direct sun the face really gets: skylight, the
    // shadow and cloud shadow, the sun on the face's own side. GL-free twin: IceGlint.
    // Ice is see-through, so like the glass sheen below the sky is folded into the blend (alpha
    // a + F - aF) and the highlight is divided by that alpha, so both show at full strength over
    // whatever the ice lets through.
    float iceAlpha = -1.0;
    if (uIceGlint > 0.0 && !isWater && abs(float(fLayer) - uIceLayer) < 0.5) {
        vec3 Vi = normalize(uCameraPos - fWorldPos);
        vec3 skyR = mix(SkySample(reflect(-Vi, N)), uFogColor, uFogWet) * fSun;
        float F = Schlick(max(dot(Vi, N), 0.0)) * uIceSheen;
        float a = texColor.a;
        iceAlpha = a + F - a * F;
        col = (col * (a * (1.0 - F)) + skyR * F) / max(iceAlpha, 1e-4);
        float spec = pow(max(dot(N, normalize(Vi + uSunDir)), 0.0), uIceShine)
                   * fSun * shadow * smoothstep(0.0, 0.15, ndl) * smoothstep(0.0, 0.2, uSunIntensity);
        col += uSunColor * (uSunIntensity * uIceGlint * spec) / max(iceAlpha, 1e-4);
    }

    // Glass sheen, on the glass tile only (glass blocks and panes), which draws blended in the
    // translucent pass: at a graze the pane mirrors the sky. Glass is mostly see-through, so tinting
    // its color alone would vanish under its low alpha; instead the sky is folded into the blend
    // itself, raising the alpha to a + F - aF and the color to (c a (1 - F) + sky F) / alpha, which
    // over any background is exactly the plain glass composite mixed toward the sky by F (the Schlick
    // fresnel times uGlassSheen). abs() reads a face seen from inside the cube the same way, and the
    // mirrored sky is dimmed by skylight, so there is nothing to mirror underground. GL-free twin:
    // GlassSheen.
    float glassAlpha = -1.0;
    if (uGlassSheen > 0.0 && !isWater && abs(float(fLayer) - uGlassLayer) < 0.5) {
        vec3 Vg = normalize(uCameraPos - fWorldPos);
        float side = dot(Vg, N);
        vec3 Ng = side < 0.0 ? -N : N;
        float F = Schlick(abs(side)) * uGlassSheen;
        vec3 skyG = mix(SkySample(reflect(-Vg, Ng)), uFogColor, uFogWet) * fSun;
        float a = texColor.a;
        glassAlpha = a + F - a * F;
        col = (col * (a * (1.0 - F)) + skyG * F) / max(glassAlpha, 1e-4);
    }

    // Forcefield, on the forcefield tile only (the battle tower's roof dome), which draws blended in the translucent pass:
    // a faint film whose own color stands in for the albedo under the scene's light, so it dims at night and in shadow
    // with everything round it (a self-lit film glowed through the night once eye adaptation lifted it), and whose alpha
    // replaces the tile's (fieldAlpha, like glassAlpha). The light is the shared term with the face's normal taken out
    // (the ambient halfway between sky and ground, the sun at its mean side weight): a film catches light alike from every
    // side, so no down-facing step of the dome reads as a dark square. The honeycomb lies in each face's own plane
    // (fTangent, fBitangent), so merged quads keep one lattice. GL-free twin: ForcefieldShimmer.
    float fieldAlpha = -1.0;
    if (uForcefield > 0.0 && !isWater && abs(float(fLayer) - uForcefieldLayer) < 0.5) {
        vec3 Vf = normalize(uCameraPos - fWorldPos);
        vec2 face = vec2(dot(fWorldPos, fTangent), dot(fWorldPos, fBitangent));
        fieldAlpha = ForcefieldAlpha(face, fWorldPos, dot(Vf, N), uTime, dist);
        vec3 fieldLight = 0.5 * (uAmbient + uGroundAmbient) * SkyGate(fSun)
                        + max(uSunColor * (fSun * uSunIntensity * 0.5 * shadow), torch + pl);
        col = uForcefieldColor * fieldLight;
        // The altar's beam lights the film from within, then takes it away
        float heat;
        float struck = ForcefieldStruck(face, fWorldPos, dist, heat);
        if (struck < 0.0) discard;
        if (struck > 0.0) {
            float whole = struck + fieldAlpha * (1.0 - struck);
            vec3 light = uForcefieldLight * mix(vec3(0.3, 0.55, 0.95), vec3(1.0), heat);
            col = mix(col, light, struck / whole);
            emit += light * (0.5 * heat * struck / whole);
            fieldAlpha = whole;
        }
    }

    if (fSubmerged > 0.5 && !isWater && dist < 96.0 && fWorldPos.y <= fWaterSurfaceY) {
        // Where on the surface did this sunlight come through? Follow the sun back up to this
        // face's own water surface (baked by the mesher), not the sea plane, so a pond above sea
        // level gets its net too and walls match the floor beside them.
        float below = max(fWaterSurfaceY - fWorldPos.y, 0.0);
        vec2 slant = uSunDir.xz / max(uSunDir.y, 0.2);
        vec2 cp = fWorldPos.xz - slant * below;
        vec2 cpX = dFdx(cp), cpY = dFdy(cp);
        // On the face's own texels, so the net is as crisp on a wall as on the floor
        vec3 onTexel = (floor((fWorldPos - N * 0.01) * SnowTexels) + 0.5) / SnowTexels;
        cp = onTexel.xz - slant * (fWaterSurfaceY - onTexel.y);
        float causticShadow = SampleShadow(fWorldPos, N, ndl, uShadowStrengthDry);
        float fade = (1.0 - smoothstep(48.0, 96.0, dist)) * exp(-0.06 * below);
        // Caustics redistribute the sunlight: the cells lose a little and the filaments gain
        // focused sun on top. In the HDR target the filaments may go past 1 and roll off
        // through the tonemap clamp, so the net reads on brightly lit sand too.
        // Seen from above, the surface adds its own glitter on top, so the net backs off
        float w = fSun * causticShadow * cloudShadow * fade * uWaterCausticStrength
            * smoothstep(0.1, 0.6, uSunIntensity) * mix(0.9, 1.0, uUnderwater);
        col *= 1.0 - 0.25 * w;
        col += albedo * uSunColor * (uSunIntensity * w * Caustics(cp, cpX, cpY) * 2.8);
    }

    float waterSpec = 0.0;
    if (isLava) {
        // Molten rock glows on its own instead of refracting: albedo-tinted emission with
        // a slow pulse, flat in shadow and at night. Fog still closes in below.
        // Only the molten part of the tile glows: the additive floor is a saturated orange
        // constant, so applying it to every texel lifted the dark rock blobs in the lava
        // tile into a pale salmon (their near-neutral albedo plus the orange floor adds a
        // near-equal amount to all three channels). Weigh it by how orange the texel is -
        // rock stays near-neutral, so it keeps its own dark color and only magma glows.
        // The glow is evaluated on the display-space (sRGB) albedo and clipped to 1 there, then
        // decoded, exactly as 28198cc's 8-bit target saw it: doubling the *linear* albedo and
        // adding a decoded floor pushes red far past green, so the tonemap clamp left the lava
        // saturated red instead of the old orange-yellow.
        vec3 albedoS = LinearToSrgb(albedo);
        float molten = clamp((albedoS.r - max(albedoS.g, albedoS.b)) * 4.0, 0.0, 1.0);
        // Where the lava is stirred its skin breaks up, in ragged clumps that ride the drag: plates of dark crust
        // shoved together, and between them tears down to the hot glow. The harder the stir, the more of both and
        // the less of the calm surface is left, so the churn reads against the bright lava round it.
        if (lavaStir.z > 0.0) {
            vec2 stirTexel = floor(fWorldPos.xz * SnowTexels);
            float clump = 0.75 * ValueNoise((stirTexel - lavaStir.xy * (lavaStirPhase * SnowTexels)) * 0.17)
                        + 0.25 * Hash12(stirTexel);
            float churn = min(lavaStir.z, 1.0);
            float tear = step(1.0 - churn * 0.4, clump);
            float plate = step(clump, churn * 0.4);
            albedoS = mix(albedoS, uLavaStirHot, tear);
            albedoS = mix(albedoS, Hash12(stirTexel + 7.0) < 0.5 ? uLavaStirCrust : uLavaStirCrustDark, plate);
            molten = mix(max(molten, tear), 0.12, plate);
        }
        // A wave on a shore stretches the skin: it tears down to the heat along its front, and what it pushed onto the land
        // crusts over in plates while it lies there
        if (shore.strength > 0.0) {
            float torn = step(0.05, shoreFoam);
            float cooled = clamp((wave.phase - uShoreWash[shore.fluid].x) / (uShoreWash[shore.fluid].y - uShoreWash[shore.fluid].x), 0.0, 1.0);
            float crust = uShoreSheet != 0 ? 0.2 + 0.4 * cooled : 0.0;
            float plate = step(0.75 * ShoreNoise(shorePattern * 4.5) + 0.25 * ShoreNoise(shorePattern * 13.0), crust)
                * step(0.12, behindFront) * (1.0 - torn);
            albedoS = mix(albedoS, uLavaStirHot, torn);
            albedoS = mix(albedoS, Hash12(floor((fWorldPos.xz + fWorldPos.y - shoreDrag.xz - shoreDrag.y) * SnowTexels + 0.001)) < 0.5 ? uLavaStirCrust : uLavaStirCrustDark, plate);
            molten = mix(max(molten, torn), 0.12, plate);
        }
        // Lava torn thin at a splash's rim shows its heat, and so does a drop off a wall
        if (fThrown > 0.5) {
            float torn = uShoreSheet != 0 ? 1.0 : ThrownFoam();
            albedoS = mix(albedoS, uLavaStirHot, torn);
            molten = max(molten, torn);
        }
        float pulse = 0.9 + 0.1 * sin(uTime * 2.0 + fWorldPos.x * 1.3 + fWorldPos.z * 1.7);
        col = SrgbToLinear(min(mix(albedoS, albedoS * 2.0 + vec3(0.55, 0.13, 0.01), molten) * pulse, vec3(1.0)));
        // Glow pulse: the whole surface breathes in brightness on a slow noise field, in linear
        // light after the display-space clip above, so the dimming phase reaches the clipped molten
        // texels too while the brightening one pushes them toward white through the tonemap.
        if (uLavaPulse > 0.0)
            col *= 1.0 + uLavaPulse * (2.0 * LavaPulseField(fWorldPos.xz, uTime) - 1.0);
        // Only the molten texels bloom, never the dark crust
        emit += col * (molten * uLavaBloom);
        // A glossy crust catches the nearby fires, kilns and lit fuses as small highlights riding the
        // swell, plus a faint fresnel sheen of the sky. The torch/block channel is excluded:
        // lava's own emission saturates fBlock on every lava fragment, so it carries no direction.
        vec2 lg = LavaWaveSlope(fWorldPos.xz, uTime) + lavaStirSlope * uLavaStirDrag.y + shoreRise * 0.4;
        vec3 nL = N.y > 0.5 ? normalize(vec3(-lg.x * uLavaNormalScale, 1.0, -lg.y * uLavaNormalScale)) : N;
        vec3 Vl = normalize(uCameraPos - fWorldPos);
        vec3 spec = CatchLights(nL, Vl, fWorldPos, uLavaCatchPower);
        spec += uAmbient * fSun * (0.04 + 0.96 * pow(1.0 - max(dot(nL, Vl), 0.0), 5.0)) * 0.25;
        col += spec * uLavaCatchLight * (1.0 - 0.6 * molten);
    } else if (isOil) {
        // Oil: almost opaque and near black, lit like a dark diffuse surface, with a brown edge where it lies thin
        // over its bed. Its calm surface (a slow swell only: no ripples, foam, flow streaks or glitter) shows a
        // fresnel sheen of the sky, a faint thin-film tint riding slow swirls, the sun's crisp mirror image and the lights
        // near it, so it reads as oil at noon, at dusk and by a torch.
        vec3 geomN = normalize(fNormal);
        vec3 Vo = normalize(uCameraPos - fWorldPos);
        bool fromBehind = dot(geomN, Vo) < 0.0;
        vec2 og = OilWaveSlope(fWorldPos.xz, uTime) * uOilNormalScale + shoreRise;
        vec3 nO = geomN.y > 0.5 && fThrown < 0.5 ? normalize(vec3(-og.x, 1.0, -og.y)) : geomN;
        if (fromBehind) nO = -nO;
        float cosO = max(dot(Vo, nO), 0.0);
        float fresO = 0.04 + 0.96 * pow(1.0 - cosO, 5.0);
        // How much oil the eye looks through, from the scene copy's depth behind the surface (none from inside,
        // and a deep pool where the copy is stale): only the first part of a block shows the brown edge
        float edge = 0.0;
        if (!fromBehind && uWaterSceneStale < 0.5 && geomN.y > 0.5 && fThrown < 0.5) {
            vec2 uvO = gl_FragCoord.xy * uInvViewport;
            float depthO = texture(uSceneDepth, uvO).r;
            vec4 hpO = uInvViewProj * vec4(uvO * 2.0 - 1.0, depthO * 2.0 - 1.0, 1.0);
            edge = 1.0 - smoothstep(0.0, uOilEdgeDepth, distance(hpO.xyz / hpO.w, fWorldPos));
        }
        // Oil thrown up is as thin at its torn rim as over its bed
        if (fThrown > 0.5) edge = 0.12 + 0.5 * ThrownFoam();
        // What a wave spilled is thin at its front alone
        else if (uShoreSheet != 0) edge = 0.7 * (1.0 - smoothstep(0.0, 0.25, behindFront));
        float skyO = SkyGate(fSun);
        col = mix(albedo, uOilEdgeColor, edge) * light;
        if (!fromBehind) {
            vec3 R = reflect(-Vo, nO);
            R.y = max(R.y, 0.02);
            col = mix(col, mix(SkySample(normalize(R)), uFogColor, uFogWet) * skyO, fresO * 0.85);
            // The thin film: a muted hue cycle over slow swirls and the view angle, in the sky's light
            float filmPhase = ValueNoise(fWorldPos.xz * 0.35 + vec2(uTime * 0.02, -uTime * 0.015)) * 1.6 + cosO * 0.9;
            // A wave stretches the film, so its hues run along with it
            if (shore.strength > 0.0) filmPhase += 0.8 * wave.height * exp(-abs(behindFront));
            vec3 film = 0.5 + 0.5 * cos(6.2832 * (filmPhase + vec3(0.0, 0.33, 0.67)));
            vec3 skyLight = uAmbient * skyO + uSunColor * (uSunIntensity * fSun * shadow * 0.35);
            col += film * skyLight * (uOilSheen * (0.35 + 0.65 * fresO));
            // Slow, thick ripples: the sun wobbles in them in a few large shards, never a glitter
            col += uSunColor * (uSunIntensity * shadow * fSun * uFluidSun.x
                                * SunOnFluid(nO, Vo, fWorldPos, uFluidSunRipple.y, uTime * 0.5));
        }
        col += CatchLights(nO, Vo, fWorldPos, uOilCatchPower) * uOilCatchLight;
    } else if (isWater) {
        // A fraying fall: streaks of white water that run down faster than they fade, with ever more holes torn between
        // them the thinner the fall is. The holes are cut before any water is shaded.
        float white = 0.0;
        if (fWaterFlow.z > 1.5) {
            float thin = clamp(fWaterFlow.z - 2.0, 0.0, 1.0);
            // Snapped to texels near by, and with the fine strands left out where they would only shimmer
            vec3 q = dist < 64.0 ? (floor(fWorldPos * SnowTexels + 0.001) + 0.5) / SnowTexels : fWorldPos;
            if (fNormal.y > 0.5) {
                // The lip, where the stream breaks into ever more foam before it goes over
                white = smoothstep(0.38, 0.6, FoamField(q.xz * 1.6, uTime * 4.0) - thin * 0.45) * 0.85;
            } else {
                float across = abs(fNormal.x) > 0.5 ? q.z : q.x;
                float run = q.y + uTime * uWaterFallScroll * 1.6;
                float fine = 1.0 - smoothstep(60.0, 180.0, dist);
                float strands = mix(0.5, ValueNoise(vec2(across * 6.5, run * 0.55)), fine);
                float n = 0.62 * ValueNoise(vec2(across * 1.9 + 7.0, run * 0.17)) + 0.38 * strands;
                if (n < thin * 0.92 - 0.06) discard;
                white = clamp(0.1 + smoothstep(0.36, 0.68, n) * 0.6 + thin * 0.7, 0.0, 0.94);
            }
        } else if (fNormal.y > 0.5 && fWaterFlow.z > 0.0) {
            // Flat water a fall comes down on (the mesher marks its corners falling): foam churns round the foot in hard
            // patches of the texel grid. The puffs over it are particles (WaterFoam)
            vec2 q = dist < 64.0 ? (floor(fWorldPos.xz * SnowTexels + 0.001) + 0.5) / SnowTexels : fWorldPos.xz;
            float churn = fWaterFlow.z * 1.15 - FoamField(q * 1.7, uTime * 5.0);
            white = 0.35 * step(0.0, churn) + 0.3 * step(0.22, churn);
        }
        // Far water skips the wave/reflection/refraction model below: past the full-detail
        // ring each pixel covers meters of surface, so a geometric-normal fresnel between
        // saturated scatter and the sky mirror reads the same for no texture fetches. The
        // Near->Far band blends the two so the switch never pops; lava keeps its glow path
        // above regardless of distance.
        float fancy = (1.0 - smoothstep(uWaterFancyNear, uWaterFancyFar, dist)) * (1.0 - uWaterSceneStale);
        vec3 waterLightCheap = uAmbient * SkyGate(fSun) + uSunColor * (uSunIntensity * fSun * shadow * 0.6)
                     + (torch + pl) * 0.6;
        waterLightCheap = NightVision(waterLightCheap, N);
        float skyDim = SkyGate(fSun);
        float foam = 0.0;
        vec3 vCheap = normalize(uCameraPos - fWorldPos);
        float cosTcheap = max(dot(vCheap, N), 0.0);
        float fCheap = 0.06 + 0.94 * pow(1.0 - cosTcheap, 5.0);
        vec3 cheap = mix(uWaterScatter * waterLightCheap, uFogColor * skyDim, fCheap);
        // The tile lies over the water's own look as a film: a quiet skin of ripple cells, each texel as strong as it is
        // bright (restoring water's as its alpha says, 128 nothing; water's alpha is the net on the bed, see Caustics).
        // Broad patches of it fade, and all of it far away, so its repeat makes no grid from above.
        vec3 filmColor = texColor.rgb * waterLightCheap;
        bool restoring = abs(float(fLayer) - uRestoringLayer) < 0.5;
        float cover = restoring ? clamp(texColor.a * 2.0 - 1.0, 0.0, 1.0) : smoothstep(0.08, 0.75, texColor.g);
        if (fWaterFlow.z > 0.5) cover = min(cover * 1.6, 1.0);
        float film = cover * uWaterFilm.x * (1.0 - 0.85 * smoothstep(40.0, 180.0, dist))
                   * clamp(0.35 + 1.1 * ValueNoise(fWorldPos.xz * 0.13), 0.0, 1.0);
        cheap = mix(cheap, filmColor, film * (1.0 - 0.6 * fCheap));
        if (fancy <= 0.0) {
            col = cheap;
            waterSpec = 0.0;
        } else {
        // WaveNormal always points up: correct for the surface top, but using it for a
        // vertical waterfall pins V.N near 0, so the Schlick fresnel below saturates to 1
        // and every underground fall becomes a full mirror of the (daytime) sky fallback.
        // Tops keep the wave normal; sides keep their geometric normal and borrow only
        // the wave tilt, so a fall viewed head-on mostly refracts instead of mirroring.
        vec3 geomN = normalize(fNormal);
        vec3 V = normalize(uCameraPos - fWorldPos);
        // Which side of this face the eye is on, per fragment rather than against the sea plane:
        // a pond stands above sea level, and one frame can hold several bodies at different heights.
        bool fromBehind = dot(geomN, V) < 0.0;
        vec3 nWup = FlowWaveNormal(fWorldPos.xz, uTime, uWaterNormalScale, fWaterFlow.xy);
        // Splash ripples tilt the same normal, so the mirror, the refraction, the fresnel and the sun
        // glints below all bend with them: the rings are waves in the water, never a drawn line.
        if (uRippleCount > 0 && geomN.y > 0.5) {
            vec2 rg = RippleGradient(fWorldPos);
            nWup = normalize(vec3(nWup.x / nWup.y - rg.x, 1.0, nWup.z / nWup.y - rg.y));
        }
        // A wave's slope, toward the shore before its crest and away behind it
        if (shore.strength > 0.0 && uShoreSheet == 0)
            nWup = normalize(vec3(nWup.x / nWup.y - shoreRise.x, 1.0, nWup.z / nWup.y - shoreRise.y));
        nWup = normalize(nWup + vec3(wob1 * 0.09, 0.0, wob2 * 0.09));   // fine glitter on top of the swell
        vec2 tilt = nWup.xz / max(nWup.y, 0.2);
        vec3 nW;
        if (geomN.y > 0.5 && fThrown < 0.5) {
            nW = nWup;
        } else {
            vec3 sideN = geomN + vec3(tilt.x, 0.0, tilt.y) * 0.35 + vec3(wob1 * 0.03, 0.0, wob2 * 0.03);
            // Falling water: vertical streaks running down the face, faster than any ripple.
            // Keyed off the per-quad falling bit, so a still or merely flowing side takes nothing.
            if (fWaterFlow.z > 0.5 || onWall) {
                vec3 tangent = vec3(-geomN.z, 0.0, geomN.x);
                float u = dot(fWorldPos.xz, tangent.xz);
                float v = fWorldPos.y + uTime * uWaterFallScroll;
                float streak = sin(u * 7.3 + sin(v * 0.9) * 1.5) * 0.6 + sin(u * 13.1 - v * 0.4) * 0.4;
                sideN += tangent * (streak * uWaterFallStreak)
                       + vec3(0.0, sin(v * 2.3) * uWaterFallStreak * 0.3, 0.0);
            }
            nW = normalize(sideN);
        }
        // Seen from behind the wave normal has to face the eye as well, or V.N pins at 0 and the
        // fresnel saturates into a full mirror - which from under the sea was a flat sheet of fog.
        if (fromBehind) nW = -nW;
        float cosT = max(dot(V, nW), 0.0);
        float F;
        if (fromBehind) {
            // Inside looking out: Snell's window. Past the critical angle (sin > 1/eta, ~48.6
            // degrees off the normal) the true underside is a full mirror of the water below;
            // inside it, Schlick on the TRANSMITTED angle, which is what a dense-to-thin
            // interface reflects by. The rise is steep but continuous, and the wave normal
            // ripples its edge. Kept only in part (uWaterUnderMirror): a full mirror hides
            // everything above the water from a swimmer, so past the critical angle the
            // underside is the world above with the seabed mirrored over it.
            float sinT2 = WaterEta * WaterEta * (1.0 - cosT * cosT);
            F = (sinT2 >= 1.0 ? 1.0 : 0.06 + 0.94 * pow(1.0 - sqrt(1.0 - sinT2), 5.0)) * uWaterUnderMirror;
        } else {
            F = 0.06 + 0.94 * pow(1.0 - cosT, 5.0);
        }

        // Refraction: look up the scene copy a little off to the side of this pixel, along the
        // wave normal. If that spot is in front of the surface (a post, the shore) it is not
        // behind the water, so fall back to the straight-down sample.
        vec2 uv = gl_FragCoord.xy * uInvViewport;
        float refractStrength = uWaterRefractStrength
            * (fromBehind ? uWaterWindowRefract * mix(uWaterUnderGrazeRefract, 1.0, smoothstep(0.35, 0.75, cosT)) : 1.0);
        vec2 off = nW.xz * (refractStrength / (1.0 + dist * 0.15));
        vec2 ruv = uv + FadeTapOffset(uv, off);
        // Safety net only: the edge fade above is what keeps the tap off the border texel (and
        // with it the stretched-edge streak); this narrow clamp never engages in practice.
        ruv = clamp(ruv, vec2(0.0005), vec2(0.9995));
        float refrDepth = texture(uSceneDepth, ruv).r;
        if (refrDepth < gl_FragCoord.z) { ruv = uv; refrDepth = texture(uSceneDepth, uv).r; }
        vec3 behind = texture(uSceneColor, ruv).rgb;
        // Looking up and out, the world above takes the water's blue cast and a little of its haze
        if (fromBehind)
            behind = mix(behind, mix(behind * uWaterUnderHaze.rgb, WetFogColor(-V), uWaterUnderHaze.a), uUnderwater);

        // How much water the eye looks through: the distance from this surface point to what the
        // scene copy saw behind it. The reconstruction inverts the exact projection that wrote
        // the depth (Direct3D 0..1 style from System.Numerics), so no near/far formula is needed.
        vec4 hp = uInvViewProj * vec4(ruv * 2.0 - 1.0, refrDepth * 2.0 - 1.0, 1.0);
        vec3 scenePos = hp.xyz / hp.w;
        // From behind, the scene copy beyond the surface is air: there is no water to absorb
        // through. The water between the eye and the surface is what the underwater fog
        // (uFogNear/uFogFar) already charges for.
        float thickness = fromBehind ? 0.0 : distance(scenePos, fWorldPos) * (1.0 - uUnderwater);

        // A thrown skin has no bed behind it to measure to: it colors as so much water, more where the eye grazes it
        if (fThrown > 0.5) thickness = uThrownDepth * (1.0 + 1.5 * (1.0 - cosT));
        // Nor has a spilled sheet: next to nothing at its front, more toward the water it came from
        if (uShoreSheet != 0 && fThrown < 0.5) {
            thickness = mix(0.6, 3.5, smoothstep(0.0, 1.2, behindFront));
            behind *= 0.72;
        }

        // Shore foam: a thin pale band that rises as that depth goes to zero, i.e. where the
        // surface meets a block, a bank or a thin trickle. Bounded by uWaterFoamWidth, so open
        // water never foams; never from below (the Snell window) nor on a side face, and never
        // with the eye submerged. The ripple phases (wob) jiggle it and the flow map carries it
        // downstream, so the ragged edge moves; the contact line itself stays mostly solid, with
        // a gap wherever the pattern peaks (the threshold reaches past 1 there). It fades
        // out over the same 64..160 blocks as the vertex waves: a band a third of a block wide
        // turns subpixel out there and would only shimmer.
        float foamFade = 1.0 - smoothstep(64.0, 160.0, dist);
        if (fThrown > 0.5) {
            foam = ThrownFoam() * uWaterFoamStrength;
        } else if (uShoreSheet == 0 && !fromBehind && geomN.y > 0.5 && uWaterFoamWidth > 0.0 && foamFade > 0.0) {
            float edge = 1.0 - distance(scenePos, fWorldPos) / uWaterFoamWidth;
            // Where a wave climbs the wall its own foam shows and no line along the foot
            if (shore.strength > 0.0) edge -= (1.0 - shore.spill) * smoothstep(0.0, 0.25, wave.up);
            if (edge > 0.0) {
                vec2 fp = fWorldPos.xz + vec2(wob1, wob2) * 0.08;
                float n = mix(0.15, 1.05, FlowFoam(fp, uTime, fWaterFlow.xy));
                foam = smoothstep(n - 0.1, n + 0.1, edge) * uWaterFoamStrength * (1.0 - uUnderwater) * foamFade;
            }
        }

        vec3 waterLight = uAmbient * SkyGate(fSun) + uSunColor * (uSunIntensity * fSun * shadow * 0.6)
                          + (torch + pl) * 0.6;
        waterLight = NightVision(waterLight, N);
        vec3 refr = behind * exp(-uWaterAbsorb * thickness)
                  + uWaterScatter * waterLight * (1.0 - exp(-0.1 * thickness));

        // The fallback when there is no mirror: the fog color (dimmed by skylight just below).
        // The sea-level mirror is only valid for a face seen from above, whatever height the
        // eye is at; a face seen from behind takes the mirror of the water body further down.
        vec3 refl = uFogColor * (1.0 - uDeepWaterDim);
        if (uReflValid > 0.5 && !fromBehind) {
            vec4 rp = uReflViewProj * vec4(fWorldPos, 1.0);
            vec2 rbase = rp.xy / rp.w * 0.5 + 0.5;
            vec2 rr = rbase + FadeTapOffset(rbase, nW.xz * 0.08);
            // Same safety net as the refraction tap; the fade is what prevents the streak.
            refl = texture(uReflectionMap, clamp(rr, 0.0005, 0.9995)).rgb;
        }
        // No sky to mirror underground: dim the reflection (fallback or stale mirror
        // alike) by the voxel skylight, or sealed caves glow sky-blue in daytime.
        refl *= skyDim;   // the cheap path's SkyGate(fSun) above
        // From behind the underside mirrors the water body below: a short screen-space march
        // down the reflected ray finds the seabed and what grows on it in the scene copy (already
        // lit and fogged, so it stays undimmed), and a miss is the open water, the fog color
        // that way.
        if (fromBehind) {
            vec3 Rd = reflect(-V, nW);
            Rd.y = min(Rd.y, -0.02);
            Rd = normalize(Rd);
            refl = WaterSsr(fWorldPos, Rd, WetFogColor(Rd) * skyDim);
        }
        // Off the sea plane (a pond above sea level) the planar mirror reflects the wrong
        // height, so a short screen-space march takes over by the surface's plane error.
        // Fluid quads carry flow codes rather than fWaterSurfaceY, so the fragment's own Y is
        // its local surface. Hits are already-lit scene color and stay undimmed - a torch-lit
        // cave pool must not reflect black; only the miss color takes the skylight dim.
        if (!fromBehind && uWaterSsrMode > 0.5) {
            float planeErr = abs(fWorldPos.y - uWaterPlaneY);
            float ssrW = uWaterSsrMode > 1.5 ? 1.0 : smoothstep(uWaterSsrPlaneNear, uWaterSsrPlaneFar, planeErr);
            if (ssrW > 0.001) {
                vec3 R = reflect(-V, nW);
                R.y = max(R.y, 0.02);
                R = normalize(R);
                vec3 miss = mix(SkySample(R), uFogColor, uFogWet) * skyDim;
                refl = mix(refl, WaterSsr(fWorldPos, R, miss), ssrW);
            }
        }
        vec3 fancyCol = mix(mix(refr, refl, F), filmColor, film * (fromBehind ? uWaterFilm.y : 1.0 - 0.6 * F));

        vec3 H = normalize(V + uSunDir);
        // Sun glitter needs skylight to exist: without the fSun gate it shines through rock.
        // From below the sun is seen refracted through the window (it is in the scene copy),
        // not mirrored off it, so there is no glitter on that side.
        waterSpec = fromBehind ? 0.0 : uFluidSun.x * SunOnFluid(nW, V, fWorldPos, uFluidSunRipple.x, uTime) * shadow * fSun;
        col = mix(cheap, fancyCol, fancy);
        waterSpec *= fancy;
        col += uSunColor * (waterSpec * uSunIntensity);
        // Sun glitter: hashed sparkles of mirrored sun on the wave tops along the reflection path
        // (see WaterGlitterAt). Never from below (the sun is seen refracted through the window there,
        // not mirrored) nor with the eye underwater, never on a side face, and gated like the
        // glitter above by the shadow and skylight, plus a risen sun and a distance fade that ends
        // well before a cell turns subpixel. GL-free twin: WaterGlitter.Gate.
        if (uWaterGlitter > 0.0 && !fromBehind && geomN.y > 0.5 && fThrown < 0.5) {
            float gate = shadow * fSun * smoothstep(0.0, 0.05, uSunDir.y) * smoothstep(0.0, 0.2, uSunIntensity)
                       * (1.0 - uUnderwater) * (1.0 - smoothstep(uWaterGlitterFade.x, uWaterGlitterFade.y, dist)) * fancy;
            if (gate > 0.0)
                col += uSunColor * (uSunIntensity * uWaterGlitter * gate * WaterGlitterAt(fWorldPos.xz, nW, H, uTime));
        }
        // The foam is a pale diffuse film over the surface: lit exactly like an opaque face (the
        // shared light term, so it darkens in shadow, cloud shadow and at night), mixed over the
        // composed water in linear light like the fresnel mix above, and fogged by the common
        // fog below. It covers the glitter it sits on. (foamFade ends well inside the fancy
        // band, so the cheap far path never needs it.)
        col = mix(col, uWaterFoamColor * light, foam);
        }
        white = max(white, shoreFoam);
        if (uShoreSheet != 0 && fThrown > 0.5) white = 0.8; // a drop is too small for the surface's patterns
        // Spray scatters the light round it, so a fall never turns gray with its back to the sun or in an island's shade
        if (white > 0.0)
            col = mix(col, uWaterFoamColor * max(light, uAmbient * SkyGate(fSun) + uSunColor * (uSunIntensity * fSun * mix(0.35, 0.55, shadow)) + torch + pl), white);
        // The underground jungle's water glows: faint slow swirls on a pool or a river, bright strands down a fall, and
        // brightest in the foam along the banks and where a fall comes down (the mesher marks those corners falling)
        if (uCaveWaterGlow.b > 0.0) {
            vec3 q = dist < 64.0 ? (floor(fWorldPos * SnowTexels + 0.001) + 0.5) / SnowTexels : fWorldPos;
            float own;
            if (abs(fNormal.y) > 0.5) {
                float swirl = ValueNoise(q.xz * 0.9 + vec2(uTime * 0.11, -uTime * 0.08) + 1.4 * ValueNoise(q.xz * 1.7 - vec2(uTime * 0.06)));
                float churn = clamp(fWaterFlow.z, 0.0, 1.0) * (0.6 + 0.8 * ValueNoise(q.xz * 5.0 + vec2(uTime * 1.3, -uTime * 1.1)));
                own = 0.13 + 0.18 * smoothstep(0.45, 0.85, swirl) + 0.7 * foam + churn;
            } else {
                float across = abs(fNormal.x) > 0.5 ? q.z : q.x;
                float run = q.y + uTime * uWaterFallScroll;
                float strands = 0.6 * ValueNoise(vec2(across * 2.3, run * 0.22)) + 0.4 * ValueNoise(vec2(across * 7.0, run * 0.6));
                own = fWaterFlow.z > 0.5 ? 0.28 + 0.8 * smoothstep(0.4, 0.8, strands) : 0.25;
            }
            vec3 ownLight = uCaveWaterGlow * (own * (1.0 - skyDim));
            col += ownLight;
            emit += ownLight * CaveWaterBloom;
        }
        // Restoring water: a milky veil over the water, and in it a light of its own, where its tile is bright: the
        // blossoms opening on a pool and running down with a fall.
        if (restoring) {
            col = mix(col, uRestoringColor * light, uRestoringLook.x);
            float lit = max(cover, shoreFoam);   // the front of a wave shines too
            vec3 ownLight = mix(uRestoringColor * 0.3, uRestoringLight, lit * lit) * uRestoringLook.y;
            col += ownLight;
            emit += ownLight * uRestoringLook.z;
        }
    }

    // With the eye in water the fog is the water itself, so it charges only the wet part of the
    // view ray. An opaque fragment above the eye's water surface is seen through the surface,
    // whose own fragment (drawn over it, at the full distance to the surface) pays for that wet
    // part; what is left for this fragment is the air beyond, fogged by the dry range toward the
    // dome. Water fragments always take the full distance: a wave crest stands above the plane.
    // The hand-over rises over the first block above the surface, so what sits in the waterline
    // with no water face over it (an ice lid, a bank's lip) still fogs.
    // Emissive texels glow on their own: their color times the mask times the strength is added
    // whatever the light, and is the fragment's glow (EmissiveTerm.Emit). Never on water or lava,
    // whose surfaces compose their own light above.
#ifdef CHUNK_DRAW
    const int emissiveMode = 1;
#else
    int emissiveMode = uEmissiveMode;
#endif
    if (emissiveMode == 3) {
        // The metal is its own light, so only a little of its form is left to the faces' directions
        vec3 heat = SrgbToLinear(HeatLook(LinearToSrgb(texColor.rgb),
            floor(fTexCoord * vec2(textureSize(uTextureAtlas, 0).xy)), uTime));
        col = heat * (0.9 + 0.1 * N.y);
        emit = heat * uEmissiveStrength;
    } else if (!isWater && emissiveMode != 0) {
        float strength = 0.0;
        float mask = 0.0;
        if (emissiveMode == 1) {
            if (uMaterialCount > 0 && int(fLayer) < uMaterialCount) {
                strength = uTileMaterials[fLayer].w;
                if (strength > 0.0) mask = texture(uEmissiveAtlas, vec3(fTexCoord, float(fLayer))).r;
            }
        } else {
            strength = uEmissiveStrength;
            mask = texture(uEmissiveMask, vec3(fTexCoord, 0.0)).r;
        }
#ifdef CHUNK_DRAW
        vec3 glowColor = texColor.rgb;
#else
        // A plain draw's vertex color is its tint (a molten metal's), never baked shade
        vec3 glowColor = texColor.rgb * fColor.rgb;
#endif
        vec3 glow = glowColor * (mask * strength * decayGlow.x);
        col += glow;
        emit += glow;
    }
#ifndef CHUNK_DRAW
    if (decayGlow.y > 0.0) {
        vec3 rim = fEdge.rgb * decayGlow.y;
        col += rim;
        emit += rim;
    }
#endif
    // A champion's aura: its color glowing on the faces the eye grazes (the silhouette) with a faint band sweeping up
    // the body. Emissive, so it reads at night too, and fogged with the rest; it leaves the body's own colors alone.
    if (bodyChampionAura.a > 0.0) {
        vec3 Vc = normalize(uCameraPos - fWorldPos);
        float rim = pow(1.0 - abs(dot(N, Vc)), 2.5);
        float sweep = smoothstep(0.85, 1.0, 0.5 + 0.5 * sin(fWorldPos.y * 4.0 - uTime * 3.0));
        vec3 aura = bodyChampionAura.rgb * (rim * 0.8 + sweep * 0.3) * bodyChampionAura.a;
        col += aura;
        emit += aura;
    }
    // Everything the lights made of a chest without a match, so none of them can cancel the dimming
    col *= bodyLitShare;
    emit *= bodyLitShare;
    // The gold tint replaces the lit color outright, so it looks the same in the dark, by a torch and in daylight: the
    // gold scaled by the texel's brightness (stretched, so the planks' grain and the latch stay readable) over a floor,
    // and by a fixed shade per face direction (top full, sides less, bottom least) that gives the box its form without
    // any light. It glows a little in the bloom so it still reads in the dark; the fog still takes it with distance.
    if (bodyGold.a > 0.0) {
        float bright = clamp(dot(texColor.rgb, vec3(0.2126, 0.7152, 0.0722)) * 4.0, 0.0, 1.0);
        float form = 0.8 + 0.2 * N.y;
        vec3 gold = bodyGold.rgb * (uGoldFloor + (1.0 - uGoldFloor) * bright) * form;
        col = mix(col, gold, bodyGold.a);
        emit = mix(emit, gold * 0.25, bodyGold.a);
    }
    vec3 fogDir = (fWorldPos - uCameraPos) / max(dist, 1e-4);
    float wetDist = dist;
    if (uUnderwater > 0.0 && !isWater && fWorldPos.y > uEyeSurfaceY) {
        float above = smoothstep(0.25, 1.25, fWorldPos.y - uEyeSurfaceY) * uUnderwater;
        float dryDist = dist * (1.0 - WetShare(uCameraPos.y, uEyeSurfaceY, fWorldPos.y));
        wetDist = dist * (1.0 - above);
        float fd = FogAmount(dryDist, uDryFog.x, uDryFog.y, uDryFog.z) * above * above;
        if (fd > 0.0)
            col = SrgbToLinear(mix(LinearToSrgb(min(col, vec3(1.0))),
                                   LinearToSrgb(min(SkySample(fogDir), vec3(1.0))), fd));
    }
    // How much of the fragment the fog takes, and with it of its glow
    float fogged = FogAmount(wetDist, uFogNear, uFogFar, uFogHazeFar);
    // Fog toward the dome's own color in the view direction, so a fully fogged fragment is
    // exactly the sky behind it (seamless LOD edge against the graded sky). The outer branch
    // keeps the cost at zero inside FogNear; underwater (uFogWet ~1) the sample would be
    // thrown away, so it is skipped. In the mirror pass uCameraPos is the mirrored eye.
    if (fogged > 0.0) {
        // Deep-water darkness: underwater the flat fog color darkens and loses red with the eye's
        // depth below the surface (uDeepWaterDim, from DeepWaterFog; zero dry and in lava), and in
        // open water it is shaded by the view direction (WetFogColor).
        vec3 wetFogColor = WetFogColor(fogDir);
        vec3 fogCol = wetFogColor;
        if (uFogWet < 0.999)
            fogCol = mix(SkySample(fogDir), wetFogColor, uFogWet);
        // Squared ramp, mixed in display space in dry air: the same mix done in linear
        // light reads visibly hazier (a half-fogged dark forest lands far brighter once
        // encoded), so the dry mix encodes both ends, mixes, and decodes again - the pre-SH-10
        // look. The display mix clamps the fogged color to 1 first (only fogged fragments pay
        // that clamp). Underwater and in lava (uFogWet 1) it stays the linear mix; the two are
        // blended by uFogWet rather than branched, so the wet transition never pops. Both still
        // reach exactly fogCol at uFogFar, which is what keeps the LOD edge seamless.
        vec3 linearMix = mix(col, fogCol, fogged);
        vec3 displayMix = SrgbToLinear(mix(LinearToSrgb(min(col, vec3(1.0))),
                                           LinearToSrgb(min(fogCol, vec3(1.0))), fogged));
        col = mix(displayMix, linearMix, uFogWet);
    }
    // Tile alpha carries the translucent mesh's translucency; fAlpha is the chunk fade-in.
    // The discard above still removes the leaf tiles' fully transparent holes in the
    // opaque pass, while the translucent pass keeps every faint texel.
    // Water composited the refracted scene itself, so nothing is left for the blender to
    // show through: its only alpha is the chunk's stream-in fade.
    float texAlpha = texColor.a;
    // The glass sheen folded the mirrored sky into the blend (see above)
    if (glassAlpha >= 0.0) texAlpha = glassAlpha;
    // So did the ice sheen
    if (iceAlpha >= 0.0) texAlpha = iceAlpha;
    // The forcefield's film is all the alpha it has (see above)
    if (fieldAlpha >= 0.0) texAlpha = fieldAlpha;
#ifdef CHUNK_DRAW
    // The atlas samples its mips, so a leaf texel that survived the cutoff can still carry a
    // filtered alpha below 1; blended as-is the sky would tint the canopy through it. In the
    // alpha-tested opaque chunk pass a surviving fragment is opaque. Only the chunk program:
    // the plain one also draws the kiln's molten pool, whose tile alpha is meant to blend.
    if (uAlphaCutoff > 0.0) texAlpha = 1.0;
#endif
    float alpha = texAlpha * fAlpha;
    if (isWater) alpha = fAlpha;
    // An HDR white well past 1, so a primed block strobes to display white after the clamp.
    vec3 outCol = mix(col, vec3(4.0), uFlash);
    // No dither here: the frame is dithered once, after the tonemap, in post-fragment.glsl.
    FragColor = vec4(outCol, alpha);
    FragGlow = vec4(emit * (1.0 - fogged), alpha);
}
