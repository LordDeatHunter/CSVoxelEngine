using System;
using System.Numerics;
using VoxelEngine.Particles;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.Effects.Sky;

/// <summary>
/// How the cave biome at the eye colors the fog, the sky palette and the ambient light, GL-free
/// (CB-3). Each <see cref="CaveBiome"/> names a target <see cref="CaveAtmosphere"/>
/// (<see cref="Target"/>; plain caves have none), which <c>FrameLighting</c> eases toward
/// (<see cref="Ease"/>) beside the realm layer amounts of <see cref="LayerClimate"/> and applies once a
/// frame to the sRGB palette before it is decoded (<see cref="Apply"/>), so no shader changes: the dry
/// world fog reads the palette through every <c>SkySample</c> copy. It also pulls the fog in
/// (<see cref="FogNear"/>, <see cref="FogFar"/>), tints the ambient (<see cref="AmbientFactor"/>) and
/// names the drifting motes (<see cref="Motes"/>).
/// </summary>
public static class CaveClimate
{
    // At or below this strength the hue is taken outright, so a fade-in from neutral never drifts
    // through the hue of a biome left long ago
    private const float SnapStrength = 1e-3f;

    private static readonly CaveAtmosphere[] Targets = BuildTargets();

    private static CaveAtmosphere[] BuildTargets()
    {
        var targets = new CaveAtmosphere[Enum.GetValues<CaveBiome>().Length];
        targets[(int)CaveBiome.Plain] = CaveAtmosphere.None;
        targets[(int)CaveBiome.FrozenEcho] = Full(SkyConfig.CaveFogStrength, SkyConfig.CaveFogFrozenEcho, SkyConfig.CaveAmbientFrozenEcho);
        targets[(int)CaveBiome.DesertEcho] = Full(SkyConfig.CaveFogStrength, SkyConfig.CaveFogDesertEcho, SkyConfig.CaveAmbientDesertEcho);
        targets[(int)CaveBiome.Crystal] = Full(SkyConfig.CaveFogStrength, SkyConfig.CaveFogCrystal, SkyConfig.CaveAmbientCrystal);
        targets[(int)CaveBiome.Fungal] = Full(SkyConfig.CaveFogStrength, SkyConfig.CaveFogFungal, SkyConfig.CaveAmbientFungal);
        targets[(int)CaveBiome.MagmaDeep] =
            Full(SkyConfig.CaveFogStrengthMagmaDeep, SkyConfig.CaveFogMagmaDeep, SkyConfig.CaveAmbientMagmaDeep);
        targets[(int)CaveBiome.JungleEcho] = Full(SkyConfig.CaveFogStrength, SkyConfig.CaveFogJungleEcho, SkyConfig.CaveAmbientJungleEcho);
        targets[(int)CaveBiome.UnderJungle] = new CaveAtmosphere(SkyConfig.CaveFogStrengthUnderJungle, SkyConfig.CaveFogUnderJungle,
            SkyConfig.CaveFogUnderJungleNearBlocks, SkyConfig.CaveFogUnderJungleFarBlocks, SkyConfig.CaveAmbientUnderJungle);
        return targets;
    }

    // Decoded once to linear light
    private static readonly Vector3 GlowLinear = ColorSpace.SrgbToLinear(SkyConfig.UnderJungleGlowColor);

    /// <summary>The linear light every fragment receives while the eye stands in the underground jungle's haze, for an
    /// <paramref name="amount"/> (0..1) of it (<c>UnderJungleLand.EyeGlow</c>): so its far shapes read without a light
    /// source, as hell's do (<see cref="LayerClimate.HellGlow"/>).</summary>
    public static Vector3 Glow(float amount) => GlowLinear * MathUtils.Clamp01(amount);

    private static readonly Vector3 WaterGlowLinear = ColorSpace.SrgbToLinear(SkyConfig.UnderJungleWaterGlowColor);

    private static readonly Vector4 FoliageLinear = BuildFoliage();

    // The hue at a luminance of the brightness share, so a green keeps that much of its own
    private static Vector4 BuildFoliage()
    {
        var hue = ColorSpace.SrgbToLinear(SkyConfig.UnderJungleFoliageColor);
        var luminance = Vector3.Dot(hue, new Vector3(0.2126f, 0.7152f, 0.0722f));
        return new Vector4(hue * (SkyConfig.UnderJungleFoliageBrightness / luminance), SkyConfig.UnderJungleFoliageShare);
    }

    /// <summary>The linear light the underground jungle's water gives off (<c>uCaveWaterGlow</c>) for an eye
    /// <paramref name="amount"/> (0..1) of the way into it.</summary>
    public static Vector3 WaterGlow(float amount) => WaterGlowLinear * MathUtils.Clamp01(amount);

    /// <summary>What the underground jungle turns its greens to (<c>uCaveFoliage</c>: a linear color for a
    /// luminance of 1, and the share they take of it) for an eye <paramref name="amount"/> (0..1) of the way into it.</summary>
    public static Vector4 Foliage(float amount) => FoliageLinear with { W = FoliageLinear.W * MathUtils.Clamp01(amount) };

    private static CaveAtmosphere Full(float strength, Vector3 fog, Vector3 ambient) =>
        new(strength, fog, SkyConfig.CaveFogNearBlocks, SkyConfig.CaveFogFarBlocks, ambient);

    /// <summary>The atmosphere an eye in <paramref name="biome"/> should see; <see cref="CaveAtmosphere.None"/>
    /// for a plain cave (and so for the surface, the echo cover, hell and the sky, all plain).</summary>
    public static CaveAtmosphere Target(CaveBiome biome)
    {
        var i = (int)biome;
        return (uint)i < (uint)Targets.Length ? Targets[i] : CaveAtmosphere.None;
    }

    /// <summary>
    /// Eases <paramref name="current"/> toward <paramref name="target"/>'s atmosphere over
    /// <paramref name="dt"/> seconds at <see cref="SkyConfig.CaveFogEaseRate"/>, never past it. Fading out
    /// toward a plain cave keeps the current hue and only lowers the strength; fading in from (almost)
    /// nothing takes the target's full values outright; otherwise every full value eases toward the
    /// target's at the same rate as the strength.
    /// </summary>
    public static CaveAtmosphere Ease(CaveAtmosphere current, CaveBiome target, float dt)
    {
        var t = Target(target);
        var strength = MathUtils.Damp(current.Strength, t.Strength, SkyConfig.CaveFogEaseRate, dt);
        if (t.Strength <= 0f) return current with { Strength = strength };
        if (current.Strength <= SnapStrength) return t with { Strength = strength };

        // The fraction of the way one Damp step covers, shared by every full value
        var k = MathUtils.Damp(0f, 1f, SkyConfig.CaveFogEaseRate, dt);
        return new CaveAtmosphere(
            strength,
            Vector3.Lerp(current.FogColorSrgb, t.FogColorSrgb, k),
            MathUtils.Lerp(current.FogNearBlocks, t.FogNearBlocks, k),
            MathUtils.Lerp(current.FogFarBlocks, t.FogFarBlocks, k),
            Vector3.Lerp(current.AmbientTint, t.AmbientTint, k));
    }

    /// <summary>The sRGB <paramref name="palette"/> with zenith and horizon pulled toward the cave's fog
    /// color and the sunset glow faded out, both by the strength; strength 0 returns it unchanged.</summary>
    public static SkyPalette Apply(SkyPalette palette, in CaveAtmosphere a)
    {
        var s = MathUtils.Clamp01(a.Strength);
        if (s <= 0f) return palette;
        return new SkyPalette(
            Vector3.Lerp(palette.Zenith, a.FogColorSrgb, s),
            Vector3.Lerp(palette.Horizon, a.FogColorSrgb, s),
            palette.Glow * (1f - s))
        {
            Deep = palette.Deep with { W = palette.Deep.W * (1f - s) },
        };
    }

    /// <summary>The fog's near distance: <paramref name="dryNear"/> moved toward the cave's by the strength.</summary>
    public static float FogNear(float dryNear, in CaveAtmosphere a)
    {
        var s = MathUtils.Clamp01(a.Strength);
        return s <= 0f ? dryNear : MathUtils.Lerp(dryNear, a.FogNearBlocks, s);
    }

    /// <summary>The fog's far distance: <paramref name="dryFar"/> moved toward the cave's by the strength.</summary>
    public static float FogFar(float dryFar, in CaveAtmosphere a)
    {
        var s = MathUtils.Clamp01(a.Strength);
        return s <= 0f ? dryFar : MathUtils.Lerp(dryFar, a.FogFarBlocks, s);
    }

    /// <summary>The per-channel factor the ambient light is multiplied by: one, moved toward the cave's
    /// tint by the strength.</summary>
    public static Vector3 AmbientFactor(in CaveAtmosphere a)
    {
        var s = MathUtils.Clamp01(a.Strength);
        return s <= 0f ? Vector3.One : Vector3.Lerp(Vector3.One, a.AmbientTint, s);
    }

    /// <summary>Which particle drifts around an eye in <paramref name="biome"/> and how many a second;
    /// none in a plain cave.</summary>
    public static (ParticleLook? Kind, float PerSecond) Motes(CaveBiome biome) => biome switch
    {
        CaveBiome.FrozenEcho => (FireParticleKind.Steam, ParticleConfig.CaveMoteFrozenEchoPerSecond),
        CaveBiome.DesertEcho => (FireParticleKind.Smoke, ParticleConfig.CaveMoteDesertEchoPerSecond),
        CaveBiome.Crystal => (ParticleLook.OfSprite("crystal_mote"), ParticleConfig.CaveMoteCrystalPerSecond),
        CaveBiome.Fungal => (ParticleLook.OfSprite("fungal_spore"), ParticleConfig.CaveMoteFungalPerSecond),
        CaveBiome.MagmaDeep => (FireParticleKind.Ember, ParticleConfig.CaveMoteMagmaDeepPerSecond),
        CaveBiome.UnderJungle => (ParticleLook.OfSprite("fungal_spore"), ParticleConfig.CaveMoteUnderJunglePerSecond),
        CaveBiome.JungleEcho => (FireParticleKind.Steam, ParticleConfig.CaveMoteJungleEchoPerSecond),
        _ => (null, 0f),
    };
}
