using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Effects.Post;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Effects.Water;
using VoxelEngine.Entities;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Atmosphere;
using VoxelEngine.Settings;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.UI;
using VoxelEngine.UI.Hud;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.Rendering;

/// <summary>
/// The frame's light, sky, fog and eye state: the key light and the sky's sun, the ambient,
/// fog and sky palette, the shadow strengths, the point lights, the underwater and opaque-fluid fades,
/// the eye's exposure and grade and the clock and wind. Computed once a frame by
/// <see cref="SetLighting"/> and read live by every pass. Issues no GL call.
/// </summary>
internal sealed class FrameLighting
{
    private readonly RenderManager _owner;

    // The sun disc's visibility: SkyPasses.RenderSun fades it out below the horizon and underwater.
    private float _sunVisibility;
    // The moon disc's (SkyPasses.RenderMoon) visibility, faded with the stars and out in an opaque fluid, and
    // its phase (MoonPhase).
    private float _moonVisibility;
    private float _moonPhase = MoonPhase.FirstNightPhase;

    // This frame's godray strength (Godrays.Intensity), set by SetLighting; 0 skips the pass
    private float _godrayStrength;

    // This frame's sun dazzle strength (SunDazzle.Intensity), set by SetLighting; 0 skips the pass
    private float _dazzleStrength;

    // This frame's lens flare strength (LensFlare.Intensity), set by SetLighting; drawn by the dazzle's pass
    private float _flareStrength;

    // Per-frame lighting state, pushed once per frame via SetLighting and uploaded to the
    // world shader once per frame by RenderManager.ApplyFrameUniforms
    // _sunDir is the world's key light (Moonlight): the sun by day, the moon (the sun negated) once
    // the sun is well down. Everything that lights or shadows the world reads it; the sky (the dome,
    // the sun and moon discs, the stars' turn, the glare) reads the true sun, _skySunDir.
    private Vector3 _sunDir = Vector3.UnitY;
    private Vector3 _skySunDir = Vector3.UnitY;
    // The sun disc's own color (linear); _sunColor is the key light's, the moonlight's at night
    private Vector3 _sunDiscColor = Vector3.One;
    private Vector3 _sunColor = Vector3.One;
    private float _sunIntensity = 1f;
    private Vector3 _ambient = new(0.42f, 0.45f, 0.52f);
    // Linear-light curve on the direct sun (SH-10): intensity = gain * (old ramp)^exponent. The
    // sun term was tuned in display space, where a sunlit top came out at ~1.6x albedo; linear
    // light needs roughly that gain raised to 2.2 at noon (gain 2.0 keeps noon tops within a few
    // percent of the old shots), while the exponent pulls the low end down so dusk does not turn
    // brighter and redder than before. The ambient (what shaded faces see) only needed decoding;
    // its night end is lifted a touch because the decoded blue night sun no longer props it up.
    private const float SunLinearGain = 2.0f;
    private const float SunLinearExponent = 1.4f;
    private Vector3 _fogColor = new(0.3f, 0.6f, 0.9f);
    private Vector3 _skyColor = new(0.3f, 0.6f, 0.9f);
    // The sky dome's palette for this frame (SkyPalette), plus what the dome fades toward in
    // an opaque fluid (_skyTint by _skyTintAmount; it stays dry in water so the Snell window shows sky),
    // and how far the fog has closed in to the underwater tint.
    private SkyPalette _sky = SkyPalette.Compute(1f, 0f);
    // The dome's night sky this frame (stars and the eye their cloud cover is measured from) and
    // the sun's lens glare, plus the eased cloud cover over the sun the glare fades with
    private SkyDomeFrame _skyFrame;
    private float _glareCloud;
    // How cold it is at the eye, eased (Aurora.Ease): what fades the aurora in and out
    private (float Warmth, float Wetness)? _eyeClimate;
    private float? _groundUnderEye;
    private float _eyeColdness;
    // The eye adaptation's exposure multiplier (EyeAdaptation), eased toward the voxel light at the
    // eye each frame by SetLighting and applied by ScreenPasses.RenderPostProcess; 1 in any lit place
    private float _eyeExposure = 1f;
    // How far the night vision visor's view has come on (NightVision), 0 without them
    private float _nightVision;
    // The voxel sky light at the eye (0..1) and how far the eye is below the top of its column (blocks, 0 when
    // above it or unknown), read by the surface sounds (RainAmbience) to muffle and fade underground
    private float _eyeSkyLight = 1f;
    private float _eyeDepth;
    // The biome color grade (BiomeGrade), eased toward the climate at the eye; (1, 1, 1) is neutral
    private Vector3 _grade = Vector3.One;
    // Display-space (sRGB) light at the pre-SH-10 values, set by SetLighting: the sun color
    // (the cloud layer and the underwater shafts), and the cloud layer's sun intensity and
    // ambient (see CloudRenderer.Render and ScreenPasses.RenderUnderwaterRays).
    private Vector3 _sunSrgb = Vector3.One;
    private float _cloudSunIntensity = 1f;
    private Vector3 _cloudAmbientSrgb = Vector3.One;
    private Vector3 _skyTint;
    private float _skyTintAmount;
    // The dome below the horizon with the eye in water: the fog color there (rgb) by how far the
    // eye is under (a); zero dry and in an opaque fluid (sky-fragment.glsl's uSkyWaterBelow)
    private Vector4 _skyWaterBelow;
    private float _fogWet;
    private float _fogNear = LightingConfig.FogNearBlocks;
    private float _fogFar = LightingConfig.FogFarBlocks;
    // Whether the eye wears clear water sight (the goggles) this frame; never in an opaque fluid
    private bool _waterSight;
    // The fog range before the water closes it in: what the air above the surface still fogs by
    // when it is seen from below (uDryFog, and the cloud pass under water)
    private float _dryFogNear = LightingConfig.FogNearBlocks;
    private float _dryFogFar = LightingConfig.FogFarBlocks;
    // Where the haze part of each range ends (DistanceFog): as far as the fog itself does at the shortest far distance
    private float _dryHazeFar = LightingConfig.FogFarBlocks;
    private float _hazeFar = LightingConfig.FogFarBlocks;
    // The eased open-water weight at the eye (OpenWater, 0 a pond to 1 a sea): picks the ocean fog
    private float _openWater;
    private Vector3 _cameraPos;
    private float _time;
    // The same lighting clock in double, for the cloud drift: Wind.Offset needs the precision a
    // large VOXEL_TIME would lose in float.
    private double _timeD;
    // The shared wind (Wind.cs) at the lighting clock, refreshed in SetLighting: the unit
    // downwind direction and how far the leaf gusts have rolled along it.
    private Vector2 _wind = new(1f, 0f);
    private Vector2 _windOffset;

    /// <summary>Unit downwind direction (x, z) this frame, for wind consumers such as future rain or snow.</summary>
    internal Vector2 WindDirection => _wind;

    // 0 at night (and fully underwater), 1 with the sun well up: how much of the direct
    // sun term the shadow lookup is allowed to take away
    private float _shadowStrength;

    // The same value before the underwater fade. Caustics and the sun shafts are exactly the
    // effects a submerged eye is supposed to see, so they (and the shadow map itself) keep
    // using this while the world diffuse fades with _shadowStrength.
    private float _shadowStrengthDry;

    // How high the sun is, 0 at night and 1 well into the day; the ray pass scales with it
    private float _dayness;
    /// <summary>0 at night, 1 in full day; drives the ambience crossfade.</summary>
    internal float Dayness => _dayness;

    // Inverse of the current view-projection, for the shaders that reconstruct a world
    // position out of the depth texture (see the depth-convention note in test-fragment.glsl)
    private Matrix4x4 _invViewProj = Matrix4x4.Identity;
    // The forward twin of _invViewProj: the water's SSR march projects its steps through it
    // into the scene copies.
    private Matrix4x4 _sceneViewProj = Matrix4x4.Identity;

    // Underwater tint: the eye state is a hard flag, so it is eased into _underwaterT
    // (0 = above water, 1 = fully submerged) over UnderwaterFadeSeconds
    internal static readonly Vector3 UnderwaterFogColor = new(0.05f, 0.22f, 0.42f);
    private static readonly Vector3 UnderwaterAmbientTint = new(0.55f, 0.75f, 1f);
    // An opaque fluid's fog is its own (flow.eyeFog, Camera.EyeMurk); the ambient under it warms in a glowing one
    // (lava) and goes dark and brown in a dull one (oil)
    private static readonly Vector3 LavaAmbientTint = new(1.2f, 0.6f, 0.4f);
    private static readonly Vector3 MurkAmbientTint = new(0.55f, 0.42f, 0.3f);
    // Linear twins for SetLighting, which feeds pre-tonemap shaders. The gamma fog colors above
    // stay for UiPasses.RenderUI's wash rect, which draws after the tonemap onto the gamma
    // framebuffer.
    private static readonly Vector3 UnderwaterFogColorLinear = ColorSpace.SrgbToLinear(UnderwaterFogColor);
    private static readonly Vector3 OceanFogColorLinear = ColorSpace.SrgbToLinear(WaterRenderConfig.OceanFogColor);
    private static readonly Vector3 UnderwaterAmbientTintLinear = ColorSpace.SrgbToLinear(UnderwaterAmbientTint);
    private static readonly Vector3 LavaAmbientTintLinear = ColorSpace.SrgbToLinear(LavaAmbientTint);
    private static readonly Vector3 MurkAmbientTintLinear = ColorSpace.SrgbToLinear(MurkAmbientTint);

    // Point-light hues (sRGB-authored, decoded once); SetLighting scales them as linear intensities
    private static readonly Vector3 FuseLightColor = ColorSpace.SrgbToLinear(new Vector3(1f, 0.45f, 0.15f));
    private static readonly Vector3 FuseFlashColor = ColorSpace.SrgbToLinear(new Vector3(1f, 0.9f, 0.8f));
    internal static readonly Vector3 CampfireLightColor = ColorSpace.SrgbToLinear(new Vector3(1f, 0.5f, 0.15f));
    private double _prevTime;
    private float _underwaterT;
    // Whether the eye is in an opaque fluid (lava, oil: Camera.EyeMurk), its fog (sRGB) and whether that fluid glows
    private bool _eyeInMurk;
    private Vector3 _murkColor;
    private bool _murkGlows;
    // Eases the opaque-fluid-only fades (sky clear color, sun disc) exactly as _underwaterT eases the
    // water ones: _eyeInMurk is a hard flag that drops the frame the eye leaves the fluid while
    // _underwaterT is still fading out, which would otherwise pop the sky back in one frame.
    private float _murkT;
    // The eased realm-layer amounts at the eye (LayerClimate): hell's red tint and the altitude shift
    // of the sky over the cloud slab
    private float _hellT;
    private float _altitudeT;
    // The eased cave biome atmosphere at the eye (CaveClimate, CB-3): fog color and distances, ambient tint
    private CaveAtmosphere _cave = CaveAtmosphere.None;
    // The eased glow of the underground jungle's haze at the eye (CaveClimate.Glow)
    private float _caveGlow;
    // How far the eye is in the underground jungle, dark pockets included, eased: its water's glow and its foliage
    private float _underJungle;
    // The open air at the eye (EyeAtmosphere): the surface biome's own sky, fog and mist and the weather there, eased
    private readonly EyeAtmosphere _air = new();
    // This frame's mist (MistParams.None under water, in lava, in hell and indoors), drawn by ScreenPasses.RenderMist
    private MistParams _mist = MistParams.None;
    // How far inside a drawn cloud the eye is, eased (CloudInterior): fades the cloud layer out and _veil in
    private float _inCloud;
    // This frame's uniform veil (the inside of a cloud), laid over the mist by ScreenPasses.RenderMist
    private MistVeil _veil = MistVeil.None;

    private readonly Vector3[] _pointPos = new Vector3[LightingConfig.MaxPointLights];
    private readonly Vector3[] _pointColors = new Vector3[LightingConfig.MaxPointLights];
    private int _pointCount;
    /// <summary>Index of the first fire point light; the explosive strobes fill the slots before it.</summary>
    private int _fireLightStart;
    // The lights above that may light something the current view draws (CullPointLights): what the world shaders get
    private readonly Vector3[] _viewPointPos = new Vector3[LightingConfig.MaxPointLights];
    private readonly Vector3[] _viewPointColors = new Vector3[LightingConfig.MaxPointLights];
    private int _viewPointCount;
    private int _viewFireLightStart;

    /// <summary>
    /// Where a fire cell's warm point light sits inside it: a block above the cell origin, so a
    /// campfire lights what stands around it rather than only its own pile. Deliberately higher
    /// than <see cref="FireParticleSystem.SpawnOffset"/>, which is where the flame itself is —
    /// a caller passing an off-cell flame (the kiln) gets its light that same 0.65 higher.
    /// </summary>
    internal static readonly Vector3 FireLightOffset = new(0.5f, 1.0f, 0.5f);

    // Live views of the frame's state for the passes that upload or draw with it.
    internal Vector3 SunDir => _sunDir;
    internal Vector3 SkySunDir => _skySunDir;
    internal Vector3 SunDiscColor => _sunDiscColor;
    internal Vector3 SunColor => _sunColor;
    internal float SunIntensity => _sunIntensity;
    internal Vector3 Ambient => _ambient;

    /// <summary>The linear light the eye's realm layer gives every fragment, sky or no sky: hell's ember glow
    /// (<see cref="LayerClimate.HellGlow"/>), the underground jungle's haze (<see cref="CaveClimate.Glow"/>), zero
    /// elsewhere.</summary>
    internal Vector3 RealmGlow => LayerClimate.HellGlow(_hellT) + CaveClimate.Glow(_caveGlow * (1f - _hellT));

    /// <summary>The underground jungle's glowing water and muted greens at the eye (<see cref="CaveClimate.WaterGlow"/>,
    /// <see cref="CaveClimate.Foliage"/>), zero anywhere else.</summary>
    internal Vector3 CaveWaterGlow => CaveClimate.WaterGlow(_underJungle);

    /// <inheritdoc cref="CaveWaterGlow"/>
    internal Vector4 CaveFoliage => CaveClimate.Foliage(_underJungle);

    /// <summary>The least linear light the wearer of a night vision visor sees anything in (<see cref="NightVision"/>), zero
    /// without them.</summary>
    internal Vector3 NightVisionLight => NightVision.Light(_nightVision);

    /// <summary>How far night vision has come on (0..1), which the post pass's green view and the bloom follow.</summary>
    internal float NightVisionFade => _nightVision;

    /// <summary>The linear light the sky realm gives the undersides of its islands (<see cref="LayerClimate.SkyFloor"/>).</summary>
    internal Vector3 SkyFloor => LayerClimate.SkyFloor(_ambient);
    internal Vector3 FogColor => _fogColor;
    internal Vector3 SkyColor => _skyColor;
    internal SkyPalette Sky => _sky;
    internal SkyDomeFrame SkyFrame => _skyFrame;
    internal float EyeExposure => _eyeExposure;
    internal Vector3 Grade => _grade;
    internal Vector3 SunSrgb => _sunSrgb;
    internal float CloudSunIntensity => _cloudSunIntensity;
    internal Vector3 CloudAmbientSrgb => _cloudAmbientSrgb;
    internal Vector3 SkyTint => _skyTint;
    internal float SkyTintAmount => _skyTintAmount;
    internal Vector4 SkyWaterBelow => _skyWaterBelow;
    internal float FogWet => _fogWet;
    internal float FogNear => _fogNear;
    internal float FogFar => _fogFar;
    internal float DryFogNear => _dryFogNear;
    internal float DryFogFar => _dryFogFar;
    internal float DryHazeFar => _dryHazeFar;
    internal float HazeFar => _hazeFar;
    internal float OpenWaterAmount => _eyeInMurk ? 0f : _openWater;
    internal MistParams Mist => _mist;
    internal MistVeil Veil => _veil;
    internal EyeAtmosphere Air => _air;

    /// <summary>The deep-water dim of the wet fog at an eye depth, as the wearer sees it (<see cref="WaterGoggles"/>).</summary>
    internal Vector3 DeepWaterDim(float depthBlocks) => WaterGoggles.Dim(DeepWaterFog.Dim(depthBlocks), _waterSight);
    // Settable: the water mirror swaps in its mirrored eye around its own frame uniforms.
    internal Vector3 CameraPos { get => _cameraPos; set => _cameraPos = value; }
    internal float Time => _time;
    internal double TimeD => _timeD;
    internal Vector2 WindOffset => _windOffset;
    internal float ShadowStrength => _shadowStrength;
    internal float ShadowStrengthDry => _shadowStrengthDry;
    internal float SunVisibility => _sunVisibility;
    internal float MoonVisibility => _moonVisibility;
    internal float MoonPhaseFraction => _moonPhase;
    internal float GodrayStrength => _godrayStrength;
    internal float DazzleStrength => _dazzleStrength;
    internal float FlareStrength => _flareStrength;
    internal Matrix4x4 InvViewProj => _invViewProj;
    internal Matrix4x4 SceneViewProj => _sceneViewProj;
    internal float UnderwaterT => _underwaterT;
    internal float EyeSkyLight => _eyeSkyLight;
    internal float EyeDepthBelowGround => _eyeDepth;
    internal bool EyeInMurk => _eyeInMurk;
    /// <summary>The fog (sRGB) of the opaque fluid the eye is in, for the UI wash; meaningful while <see cref="EyeInMurk"/>.</summary>
    internal Vector3 MurkColor => _murkColor;
    // The point lights of the current view (CullPointLights), as uploaded
    internal Vector3[] PointPos => _viewPointPos;
    internal Vector3[] PointColors => _viewPointColors;
    internal int PointCount => _viewPointCount;
    internal int FireLightStart => _viewFireLightStart;

    internal FrameLighting(RenderManager owner)
    {
        _owner = owner;
    }

    /// <summary>
    /// Narrows this frame's point lights to those that may light something drawn through <paramref name="view"/> from
    /// <paramref name="eye"/> (<see cref="PointLightCull"/>; every light when <paramref name="view"/> is null). The
    /// camera's view is applied by <see cref="SetLighting"/>; the water mirror swaps in its own around its render.
    /// </summary>
    internal void CullPointLights(Frustum? view, Vector3 eye)
    {
        // A view-less frame (no camera) treats every light as reaching: no fire range window drops anything
        _viewPointCount = PointLightCull.Compact(_pointPos, _pointColors, _pointCount, _fireLightStart,
            view.HasValue ? LightingConfig.FireLightRange : 0f, view ?? default, eye, _viewPointPos, _viewPointColors,
            out _viewFireLightStart);
    }

    // One burning fuse's point light, whitening with its flash; nothing once the lights are full. Linear intensities: the
    // hues are the old sRGB ones decoded
    private void AddFuseLight(Vector3 position, float strength, float flash)
    {
        if (_pointCount >= LightingConfig.MaxPointLights) return;
        _pointPos[_pointCount] = position;
        _pointColors[_pointCount] = FuseLightColor * strength + FuseFlashColor * (flash * 3f);
        _pointCount++;
    }

    /// <summary>
    /// Advances the day/night cycle and pushes the resulting sun, sky and point-light
    /// state into the per-frame fields. Called once per frame before <see cref="RenderManager.BeginFrame"/>,
    /// which uploads the result to the world shader through <see cref="RenderManager.ApplyFrameUniforms"/>.
    /// <paramref name="underwater"/> is whether the camera's eye sits below a fluid surface;
    /// it fades the underwater tint in and out. <paramref name="eyeFluid"/> is the fluid it is under: one with an
    /// <c>eyeFog</c> (lava, oil) closes the view in to that color instead of water's blue. <paramref name="eyeCaveBiome"/> is
    /// the cave biome at the eye (<c>World.EyeCaveBiome</c>), whose atmosphere the fog, palette and ambient ease
    /// toward (<see cref="CaveClimate"/>); plain, the default, leaves them as they were. <paramref name="eyeCaveGlow"/> (0..255) is how strongly the underground
    /// jungle's haze glows there (<see cref="CaveClimate.Glow"/>). <paramref name="eyeSurfaceBiome"/>
    /// is the surface biome under the eye (<c>World.EyeSurfaceBiome</c>) and <paramref name="weather"/> the world's
    /// weather (<c>World.WeatherNow</c>; clear when null), which the open air around the eye eases toward
    /// (<see cref="EyeAtmosphere"/>).
    /// </summary>
    internal void SetLighting(double time, Camera? camera, ExplosionManager? explosions, bool underwater, ushort eyeFluid,
        IReadOnlyList<FireLight>? campfires = null, CaveBiome eyeCaveBiome = CaveBiome.Plain, byte eyeCaveGlow = 0,
        Biome eyeSurfaceBiome = Biome.Forest, WeatherState? weather = null)
    {
        // The window clock is the only time source this pass has; clamp the step so a hitch
        // (or the very first frame) cannot jump the fade
        var dt = (float)MathUtils.Clamp(time - _prevTime, 0.0, 0.25);
        _prevTime = time;

        _time = (float)time;
        _timeD = time;
        ClockFace.Time = time;
        // Both from the double clock: the offset is bounded but its phase needs the precision
        _wind = Wind.Direction(time);
        _windOffset = Wind.Offset(time, SkyConfig.WindGustSpeed);
        if (camera != null)
        {
            _cameraPos = camera.RenderEye;
            // Inverting the exact matrix the depth was written with is what makes the shaders'
            // position reconstruction independent of the clip-depth convention.
            _sceneViewProj = camera.GetViewProjection();
            if (!Matrix4x4.Invert(_sceneViewProj, out _invViewProj))
                _invViewProj = Matrix4x4.Identity;
        }

        // The sun orbits once per DayLengthSeconds; the phase puts time 0 at mid-morning (DayCycle,
        // which gameplay keyed to the hour reads too)
        _skySunDir = DayCycle.SunDirection(time);
        var elevation = _skySunDir.Y;
        // The world's key light: the sun, or the moon once the sun is well down (Moonlight). The
        // handover happens with both at zero strength, so neither the light nor its shadows pop.
        var moonLit = Moonlight.IsMoonLit(elevation);
        _sunDir = Moonlight.Direction(_skySunDir);

        // The shadow camera fades itself out as the key light sets: at a grazing elevation the
        // shadows stretch to the horizon and the ortho box cannot hold them. The moon, the key
        // light at night, climbs from the handover on, so its shadows fade in as it does.
        _shadowStrength = GameSettings.Shadows
            ? Smooth01((_sunDir.Y - 0.02f) / 0.12f)
            : 0f;

        // The disc itself fades over a much narrower band than the light does, so it sinks
        // out of sight shortly after the horizon instead of hanging in the night sky
        _sunVisibility = Smooth01((elevation + 0.08f) / 0.14f);

        // The moon stands opposite the sun and fades in and out with the stars; its phase steps
        // once a day, at noon, while it is below the horizon (MoonPhase)
        _moonVisibility = MoonPhase.Visibility(elevation);
        _moonPhase = MoonPhase.Fraction(time);

        var dayness = DayCycle.Dayness(elevation);
        _dayness = dayness;
        var duskAmount = MathUtils.Clamp01(1f - MathF.Abs(elevation) * 5f);

        _sunColor = Mix(LightingConfig.NightSunSrgb, LightingConfig.DaySunSrgb, dayness);
        _sunColor = Mix(_sunColor, new Vector3(1f, 0.5f, 0.25f), duskAmount * 0.55f);
        // Every palette color here is authored in sRGB (display) space and decoded once, where
        // it is computed, so fog, the clear color, clouds, the mirror and the rays all see linear
        // light (SH-10).
        // The cloud layer and the underwater shafts are still lit in display space
        // (cloud-fragment.glsl, rays-upsample-fragment.glsl), with the exact pre-SH-10 sun,
        // intensity and ambient: the world's retuned linear constants below would light them
        // differently than they were.
        _sunDiscColor = ColorSpace.SrgbToLinear(_sunColor);
        _cloudAmbientSrgb = Mix(new Vector3(0.06f, 0.07f, 0.11f), new Vector3(0.42f, 0.45f, 0.52f), dayness);
        if (moonLit)
        {
            // Moonlight: a faint cool key light from the moon, eased in as it climbs from the
            // handover and fuller with a fuller moon (Moonlight.Intensity). The clouds take the
            // same share of their own night floor.
            _sunSrgb = Moonlight.ColorSrgb;
            _sunColor = Moonlight.ColorLinear;
            _sunIntensity = Moonlight.Intensity(elevation, _moonPhase);
            _cloudSunIntensity = (0.05f + 1.2f * dayness) * Moonlight.Rise(elevation) * Moonlight.PhaseShare(_moonPhase);
        }
        else
        {
            // The sun's light, easing out below the horizon to nothing at the handover
            // (Moonlight.SunFade), instead of lighting the night from under the ground
            var fade = Moonlight.SunFade(elevation);
            _sunSrgb = _sunColor;
            _sunColor = _sunDiscColor;
            _sunIntensity = SunLinearGain * MathF.Pow(0.05f + 1.2f * dayness, SunLinearExponent) * fade;
            _cloudSunIntensity = (0.05f + 1.2f * dayness) * fade;
        }
        // Thin cloud edges near the sun light up, never with the sun at or below the horizon
        if (_owner.Clouds != null)
            _owner.Clouds.SilverLining = CloudSilverLining.Strength(elevation);

        // The skylight a shaded face sees: cool against the warm sun by day, so shade keeps its color, and the moonlit
        // sky's blue at night
        _ambient = ColorSpace.SrgbToLinear(Mix(LightingConfig.NightAmbientSrgb, LightingConfig.DayAmbientSrgb, dayness));

        // The realm layers color the sky around the eye: hell turns it (and with it the fog and the
        // clear color) red, the heights above the cloud slab a deeper blue; both eased like the
        // underwater tint so a teleport or a long fall fades (LayerClimate)
        if (camera != null)
        {
            _hellT = LayerClimate.Ease(_hellT, LayerClimate.HellTarget(camera.RenderEye.Y), dt);
            _altitudeT = LayerClimate.Ease(_altitudeT, LayerClimate.AltitudeTarget(camera.RenderEye.Y), dt);
            _cave = CaveClimate.Ease(_cave, eyeCaveBiome, dt);
            _caveGlow = MathUtils.Damp(_caveGlow, eyeCaveGlow / 255f, SkyConfig.CaveFogEaseRate, dt);
            _underJungle = MathUtils.Damp(_underJungle, eyeCaveBiome == CaveBiome.UnderJungle ? 1f : 0f, SkyConfig.CaveFogEaseRate, dt);
        }
        // The cave biome's atmosphere (CaveClimate), gated by hell as a safeguard (a hell eye is plain anyway);
        // its ambient tint lands before the wet mix below, so water and lava still win
        var cave = _cave with { Strength = _cave.Strength * (1f - _hellT) };
        _ambient *= CaveClimate.AmbientFactor(cave);
        // Nothing of the sky shows through hell's rock: the sun, moon, stars, glare and godrays go
        var open = 1f - _hellT;
        _sunVisibility *= open;
        _moonVisibility *= open;

        // The climate at the eye's column, read from the stored corner climate (never worldgen noise, so a client
        // reads what its server streamed): the aurora, the biome grade and the weather's form read it
        // The last answer holds while the column is not in yet (a teleport): generating it here would stall the frame
        var columns = _owner.LightSource?.ColumnSource;
        if (columns == null || camera == null) _eyeClimate = null;
        else if (EyeClimate.TryPeekAt(columns, camera.Position.X, camera.Position.Z, out var warmth, out var wetness))
            _eyeClimate = (warmth, wetness);
        var eyeClimateKnown = _eyeClimate != null;
        var (eyeWarmth, eyeWetness) = _eyeClimate ?? (0.5f, 0.5f);
        var eyeLight = camera != null ? EntityLight.Sample(_owner.LightSource, camera.Position) : EntityLightSample.Default;
        // The open air: the surface biome's sky, fog and mist and the weather, faded away from the open surface. The
        // cloud cover dims the sun, its discs and its shadows and grays the clouds; lightning flashes the ambient
        var groundY = GroundUnderEye(camera);
        _eyeSkyLight = eyeLight.Sun;
        _eyeDepth = groundY is { } ground && camera != null ? MathF.Max(0f, ground - camera.Position.Y) : 0f;
        _air.Update(dt, time, eyeSurfaceBiome, weather ?? WeatherState.Clear, eyeClimateKnown, eyeWarmth, eyeWetness,
            _altitudeT, _hellT, eyeLight.Sun, groundY, duskAmount);
        var sunShare = _air.SunShare;
        _sunIntensity *= sunShare;
        _sunVisibility *= sunShare;
        _moonVisibility *= sunShare;
        _shadowStrength *= _air.ShadowShare;
        _cloudSunIntensity *= _air.CloudLight;
        _cloudAmbientSrgb *= _air.CloudLight;
        _ambient *= _air.AmbientBoost;

        // The warm glow toward the sun only while it crosses the horizon (the day sky stays flat). The cave
        // atmosphere shifts the palette last: the dry fog, the dome and the clear color all read it
        _sky = CaveClimate.Apply(LayerClimate.Apply(
            _air.ApplyPalette(SkyPalette.Compute(dayness, duskAmount, SkyPalette.GlowAmount(elevation))), _altitudeT, _hellT), cave);
        // SkyPalette stays authored (and tested) in sRGB; the dome and fog want it linear
        _sky = _sky with
        {
            Zenith = ColorSpace.SrgbToLinear(_sky.Zenith),
            Horizon = ColorSpace.SrgbToLinear(_sky.Horizon),
            Glow = ColorSpace.SrgbToLinear(_sky.Glow),
            Deep = new Vector4(ColorSpace.SrgbToLinear(new Vector3(_sky.Deep.X, _sky.Deep.Y, _sky.Deep.Z)), _sky.Deep.W),
        };
        // The stars twinkle on the lighting clock, wrapped hourly so the float keeps its
        // precision, and turn about +Z with the sun; their cloud cover follows the drawn clouds' drift
        _skyFrame = new SkyDomeFrame(StarField.Visibility(elevation) * open * sunShare, (float)(_timeD % 3600.0), _cameraPos,
            CloudCopies.Drift(_timeD, SkyConfig.CloudFieldSize), Vector3.Zero, StarAngle: DayCycle.OrbitAngle(_timeD));
        // The flat sky/fog color is the dome's no-glow horizon sample
        _skyColor = _sky.HazedHorizon;
        // Fog melts the far terrain (and the LOD edge) into the sky, day and night
        _fogColor = _skyColor;

        // Whatever burns a fuse feeds the dynamic point lights; lamp glow is baked voxel light
        _pointCount = 0;
        if (explosions != null)
        {
            // A spark flickers twice as fast as a fire, each on its own phase
            for (var i = 0; i < explosions.Primed.Count; i++)
                AddFuseLight(explosions.Primed[i].Spark, ExplosionConfig.PrimedLight * LightFlicker.Campfire(_time * 2f, i * 2.3f),
                    explosions.Primed[i].WhiteFlash);
            for (var i = 0; i < explosions.Sticks.Count; i++)
                AddFuseLight(explosions.Sticks[i].Spark, ExplosionConfig.StickLight * LightFlicker.Campfire(_time * 2f, i * 1.7f),
                    explosions.Sticks[i].WhiteFlash * 0.5f);
        }
        // Lit campfires each add a warm flickering point light above the pile, each on its own
        // phase hashed from its cell so neighboring fires do not pulse in unison
        _fireLightStart = _pointCount;
        if (campfires != null)
        {
            Span<int> nearest = stackalloc int[LightingConfig.MaxPointLights - _pointCount];
            var nearestCount = FireLightSelection.Nearest(campfires, _cameraPos, nearest);
            for (var n = 0; n < nearestCount; n++)
            {
                var light = campfires[nearest[n]];
                var flicker = LightFlicker.Campfire(_time, LightFlicker.CellPhase(light.Cell));
                _pointPos[_pointCount] = light.Cell + FireLightOffset;
                _pointColors[_pointCount] = light.Color * (2.0f * light.Strength * flicker);
                _pointCount++;
            }
        }
        CullPointLights(camera?.GetViewFrustum(), _cameraPos);

        // Underwater the fog closes in to a few blocks and goes blue-green and the light dims
        // and cools, so a submerged view reads as being inside the water rather than looking
        // at a blue filter. Scaled by dayness so night water stays dark. The clear color and
        // the sun disc stay dry in water: they are what the surface's Snell window shows from
        // below, so only the fog closes in. An opaque fluid still fades both to its own fog (eased through _murkT):
        // lava's red stays bright at night, a dull fluid's (oil) darkens like water.
        var murk = underwater && eyeFluid != 0 ? BlockType.ById[eyeFluid]?.EyeFog : null;
        _eyeInMurk = murk.HasValue;
        if (murk is { } murkColor)
        {
            _murkColor = murkColor;
            _murkGlows = BurningFluid.Is(eyeFluid);
        }
        // Open water eases while the eye swims from a bay into the sea, but a fresh dive starts at
        // the body it dove into: the camera's value is stale while the eye is dry
        var openTarget = camera?.EyeOpenWater ?? 0f;
        _openWater = _underwaterT <= 0f
            ? openTarget
            : MathUtils.Damp(_openWater, openTarget, WaterRenderConfig.OpenWaterEaseRate, dt);
        _underwaterT = MathUtils.Clamp01(
            _underwaterT + (underwater ? dt : -dt) / WaterRenderConfig.UnderwaterFadeSeconds);
        var wet = MathUtils.SmoothStep(_underwaterT);
        _murkT = MathUtils.Clamp01(_murkT + (_eyeInMurk ? dt : -dt) / WaterRenderConfig.UnderwaterFadeSeconds);
        var murkWet = wet * MathUtils.SmoothStep(_murkT);

        // Underwater the sun is a diffuse glow, so the crisp shadow edges go with the tint.
        // This has to run before the early return below, or a submerged view would keep them.
        // _shadowStrengthDry keeps the unfaded value: the caustics and the underwater sun
        // shafts are exactly what a submerged eye should see, and both need the shadow map
        // to still be rendered and sampled while the world diffuse fades.
        _shadowStrengthDry = _shadowStrength;
        _shadowStrength *= 1f - wet;
        // The disc stays in water: the surface's Snell window shows it refracted from below
        // (the scene copy captures it). Only an opaque fluid still hides it.
        _sunVisibility *= 1f - murkWet;
        _moonVisibility *= 1f - murkWet;
        UpdateShadowCamera(camera, moonLit);

        // Inside a drawn cloud the layer fades out and a uniform mist lit like the cloud closes in (CloudInterior, the
        // veil below); the sun's camera effects go with the view of it
        var inCloud = _owner.CloudShadow == null || camera == null
            ? 0f
            : CloudInterior.Target(CloudInterior.Depth(_owner.CloudShadow.Coverage, CloudField.Cells, _cameraPos,
                _skyFrame.CloudDrift), GameSettings.CloudOpacity) * (1f - wet);
        _inCloud = CloudInterior.Ease(_inCloud, inCloud, dt);
        if (_owner.Clouds != null) _owner.Clouds.Fade = CloudInterior.LayerVisibility(_inCloud);
        sunShare *= 1f - _inCloud;
        _sunVisibility *= 1f - _inCloud;
        _moonVisibility *= 1f - _inCloud;
        // The lens glare (SunGlare) is a camera effect, so it fades out with the eye underwater or
        // in lava: the dome stays dry there for the Snell window, and a lens flare seen through the
        // surface from below would read as a bug. The cloud over the sun's disc is eased, so a
        // drifting edge fades it smoothly. The mirror draws the dome without it
        // (ReflectionPass.RenderReflection).
        var glareCover = 0f;
        if (_owner.CloudShadow != null && elevation > 0f)
            glareCover = CloudCover.AcrossDisc(_owner.CloudShadow.Coverage, CloudField.Cells, _cameraPos, _skySunDir,
                MathUtils.ToRadians(GameSettings.SunSize), _skyFrame.CloudDrift, CloudCover.Blocking(GameSettings.CloudOpacity));
        _glareCloud = MathUtils.Damp(_glareCloud, glareCover, SkyConfig.SunGlareCloudEaseRate, dt);
        var glare = camera == null
            ? 0f
            : SunGlare.Intensity(Vector3.Dot(camera.ViewDirection, _skySunDir), elevation, _glareCloud) * (1f - wet) * open * sunShare;
        // Godrays: strongest facing a low sun, a fraction at noon, dimmed by the cloud over it and
        // gone under water, where the underwater shafts take over (Godrays.Intensity)
        _godrayStrength = camera == null || !GameSettings.Godrays
            ? 0f
            : Godrays.Intensity(Vector3.Dot(camera.ViewDirection, _skySunDir), elevation, _glareCloud, wet) * open * sunShare;
        // The dazzle: the blinding bloom of looking straight at the sun, over the whole frame. It
        // goes with the disc (below the horizon, in hell, in an opaque fluid) and, like the glare, under water;
        // what hides the disc on screen (terrain, clouds) the pass measures itself (SunDazzleRenderer)
        _dazzleStrength = camera == null || !PostProcessConfig.SunDazzleEnabled
            ? 0f
            : SunDazzle.Intensity(Vector3.Dot(camera.ViewDirection, _skySunDir), _sunVisibility, wet);
        // The lens flare: the circles the sun throws across the picture once it is off to one side,
        // where the dazzle fades; it goes with the disc and under water the same way
        _flareStrength = camera == null || !PostProcessConfig.LensFlareEnabled
            ? 0f
            : LensFlare.Intensity(Vector3.Dot(camera.ViewDirection, _skySunDir), _sunVisibility, wet);
        // The aurora shows only from cold lands, eased so walking across a border fades it; an unknown column eases
        // it out
        _eyeColdness = Aurora.Ease(_eyeColdness, Aurora.TargetColdness(eyeClimateKnown, eyeWarmth), dt);
        // The biome color grade reads the same climate (neutral, eased back, when it is unknown)
        _grade = BiomeGrade.Ease(_grade, BiomeGrade.Target(eyeClimateKnown, eyeWarmth, eyeWetness), dt);
        // Eye adaptation: the exposure eases up in the dark, read from the voxel light at the eye's
        // cell (no GPU readback); open sky and lit rooms keep it at 1. Behind a night vision visor the eye sees no
        // darkness to adapt to
        _nightVision = NightVision.Step(_nightVision, camera is { GearNightVision: true }, dt);
        _eyeExposure = EyeAdaptation.Step(_eyeExposure,
            MathUtils.Lerp(EyeAdaptation.Target(eyeLight.Sun, eyeLight.Block), 1f, _nightVision), dt);
        _skyFrame = _skyFrame with
        {
            GlareColor = _sunDiscColor * glare,
            MoonVisibility = _moonVisibility,
            Aurora = Aurora.Visibility(_eyeColdness, StarField.Visibility(elevation)) * open * sunShare,
            AuroraDrift = Aurora.Drift(time),
        };

        // A cave biome, the sky's haze and hell's caverns close the dry fog in; water closes it further
        float DryFar(float reach) => MathUtils.Lerp(LayerClimate.HazeFogFar(CaveClimate.FogFar(_air.FogFar(LightingConfig.FogFarBlocks, reach), cave),
            _altitudeT, reach), SkyConfig.HellFogFarBlocks, _hellT);
        _dryFogNear = MathUtils.Lerp(LayerClimate.HazeFogNear(CaveClimate.FogNear(_air.FogNear(LightingConfig.FogNearBlocks), cave), _altitudeT),
            SkyConfig.HellFogNearBlocks, _hellT);
        _dryFogFar = DryFar(FarDistances.FogScale(GameSettings.FarDistance));
        _dryHazeFar = DryFar(1f);
        // The sea's fog reaches further than a pond's; an opaque fluid keeps the close one
        var sea = OpenWaterAmount;
        _fogNear = MathUtils.Lerp(_dryFogNear, WaterRenderConfig.UnderwaterFogNearBlocks, wet);
        _waterSight = camera is { GearWaterSight: true } && !_eyeInMurk;
        var wetFar = WaterGoggles.FogFar(MathUtils.Lerp(
            WaterRenderConfig.UnderwaterFogFarBlocks, WaterRenderConfig.OceanFogFarBlocks, sea), _waterSight);
        _fogFar = MathUtils.Lerp(_dryFogFar, wetFar, wet);
        _hazeFar = MathUtils.Lerp(_dryHazeFar, wetFar, wet);

        // Reset before the dry early-out, or a tint would stick after leaving water or lava
        _fogWet = wet;
        _skyTint = Vector3.Zero;
        _skyTintAmount = 0f;
        _skyWaterBelow = Vector4.Zero;
        // The mist over the dry air: the biome's ground mist and the weather's, gone under water, in hell and in a
        // cave biome's own fog
        var airShare = (1f - wet) * open * (1f - cave.Strength);
        _mist = _air.MistFor(_sky.Horizon, airShare);
        // The uniform veil: the inside of a drawn cloud plus the mist weather's
        _veil = CloudInterior.Veil(_inCloud, _sunSrgb, _cloudSunIntensity, _cloudAmbientSrgb)
            .Plus(_air.VeilFor(_sky.Horizon, airShare));

        if (wet <= 0f) return;

        // The dayness dims were tuned as display-space factors; raised to 1.6 (matched against the
        // old night shots) they dim the linear colors about as much on screen as they used to
        var waterDim = MathF.Pow(0.15f + 0.85f * dayness, 1.6f);
        var underwaterColor = _eyeInMurk
            ? ColorSpace.SrgbToLinear(_murkColor) * (_murkGlows ? MathF.Pow(0.6f + 0.4f * dayness, 1.6f) : waterDim)
            : Mix(UnderwaterFogColorLinear, OceanFogColorLinear, sea) * waterDim;
        _skyTint = underwaterColor;
        _skyTintAmount = murkWet;
        _fogColor = Mix(_fogColor, underwaterColor, wet);
        if (!_eyeInMurk && camera != null)
        {
            // What the world fragment fogs a level ray to (WetFogColor): the deep-water dim and the
            // open-water shade at the horizon
            var depth = camera.EyeWaterSurfaceY - camera.RenderEye.Y;
            _skyWaterBelow = new Vector4(_fogColor * (Vector3.One - DeepWaterDim(depth)) * OpenWater.FogShade(0f, sea), wet);
        }
        // _fogColor was copied from the dry _skyColor earlier, so this leaves the fog tint alone;
        // afterwards _skyColor only feeds the clear color, which the window shows from below.
        _skyColor = Mix(_skyColor, underwaterColor, murkWet);
        var ambientTint = !_eyeInMurk ? UnderwaterAmbientTintLinear
            : _murkGlows ? LavaAmbientTintLinear : MurkAmbientTintLinear;
        _ambient = Mix(_ambient, _ambient * ambientTint, wet);
        // 0.25 in linear light is the old display-space 0.5 raised to ~2.2 (SH-10): the sun is
        // what lights the sea floor, so a larger factor turned it warm and bright
        _sunIntensity = MathUtils.Lerp(_sunIntensity, _sunIntensity * 0.25f, wet);
    }

    /// <summary>
    /// Builds the light-space matrices for this frame: the near cascade's ortho box of half-extent
    /// <see cref="LightingConfig.ShadowRadiusBlocks"/> and the far cascade's of
    /// <see cref="LightingConfig.FarShadowRadiusBlocks"/>, each centered a little ahead of
    /// the camera and looking down the sun direction. <see cref="ShadowCascade.StepCenter"/> carries
    /// that center forward in whole shadow texels, or the sub-texel drift as the player walks
    /// makes every shadow edge crawl. Each cascade steps its own center on its own texel lattice.
    /// The near cascade follows the camera every frame. The far cascade is a cached map: its
    /// center and view-proj are held (<see cref="ShadowCascade.UpdateReused"/>) and it is
    /// re-rendered only on a <see cref="FarShadowReuse"/> cause (no map, the moonlight handover,
    /// a key-light turn, a re-center, eye depth along the light, age or a caster geometry change,
    /// <paramref name="moonLit"/> naming the handover), within the Shadow Quality's tolerance
    /// (<see cref="FarShadowReuse.Tolerance.Of"/>); at Low there is no far cascade at all. The
    /// decision is made here rather than in
    /// <see cref="ShadowPass"/> because <see cref="RenderManager.BeginFrame"/> uploads the far
    /// view-proj before the shadow pass runs. When the shadow pass will not run, the far map is
    /// invalidated so the next frame that does run re-renders it.
    /// </summary>
    private void UpdateShadowCamera(Camera? camera, bool moonLit)
    {
        var quality = GameSettings.ShadowQuality;
        FarCascadeOn = quality > ShadowQualities.Low;
        if (camera == null || _shadowStrengthDry <= 0f || !FarCascadeOn)
            _owner.FarShadow.Invalidate();
        if (camera == null || _shadowStrengthDry <= 0f)
            return;

        _owner.NearShadow.Update(camera.RenderEye, camera.ViewDirection, _sunDir);
        if (!FarCascadeOn)
            return;
        _owner.FarShadow.UpdateReused(camera.RenderEye, camera.ViewDirection, _sunDir, moonLit, _owner.FarCasterVersion,
            FarShadowReuse.Tolerance.Of(quality));
    }

    /// <summary>Whether the far shadow cascade is drawn and sampled this frame (Shadow Quality above Low), set by
    /// <see cref="SetLighting"/>.</summary>
    internal bool FarCascadeOn { get; private set; } = true;

    // The terrain height under the eye from its stored column (a client's streamed one too), the last one while the column
    // is not in yet; null when unknown
    private float? GroundUnderEye(Camera? camera)
    {
        var columns = _owner.LightSource?.ColumnSource;
        if (camera == null || columns == null) return _groundUnderEye = null;
        var x = (int)MathF.Floor(camera.Position.X);
        var z = (int)MathF.Floor(camera.Position.Z);
        if (!columns.TryPeek(x >> Chunk.SizeShift, z >> Chunk.SizeShift, out var column)) return _groundUnderEye;
        if (column.IsEmpty) return _groundUnderEye = null;
        return _groundUnderEye = column.Heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
    }

    private static float Smooth01(float t) => MathUtils.SmoothStep(t);

    private static Vector3 Mix(Vector3 a, Vector3 b, float t) => a.Lerp(b, t);

    /// <summary>Drops the eased eye state with the world it belongs to (RenderManager.ForgetWorld).</summary>
    internal void ForgetWorld()
    {
        // The eased eye state belongs to the world just released: without this, a quit from
        // underwater would wash the next world's first frames in the fading tint.
        _underwaterT = 0f;
        _openWater = 0f;
        _murkT = 0f;
        _eyeInMurk = false;
        _hellT = 0f;
        _altitudeT = 0f;
        _cave = CaveAtmosphere.None;
        _caveGlow = 0f;
        _underJungle = 0f;
        _air.Reset();
        _eyeSkyLight = 1f;
        _eyeDepth = 0f;
        _nightVision = 0f;
        _mist = MistParams.None;
        _inCloud = 0f;
        _veil = MistVeil.None;
        // The cached far map holds the released world's terrain.
        _owner.FarShadow.Invalidate();
    }
}
