using System;
using VoxelEngine.Particles;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Effects.Sky;

/// <summary>
/// How the surface biome at the eye colors the sky and the fog and lays its mist, GL-free: each <see cref="Biome"/>
/// names a target <see cref="SurfaceAtmosphere"/> (<see cref="Target"/>, the numbers in
/// <see cref="AtmosphereConfig"/>), which <c>FrameLighting</c> eases toward (<see cref="Ease"/>) so a border crossing
/// drifts rather than snaps, and applies once a frame to the sRGB palette before it is decoded (<see cref="Apply"/>),
/// beside the realm layers and the cave biome atmosphere (<see cref="CaveClimate"/>) that win over it underground.
/// </summary>
public static class SurfaceClimate
{
    private static readonly SurfaceAtmosphere[] Targets = BuildTargets();

    private static SurfaceAtmosphere[] BuildTargets()
    {
        var targets = new SurfaceAtmosphere[Enum.GetValues<Biome>().Length];
        Array.Fill(targets, SurfaceAtmosphere.Neutral);
        targets[(int)Biome.Forest] = AtmosphereConfig.Forest;
        targets[(int)Biome.Desert] = AtmosphereConfig.Desert;
        targets[(int)Biome.Ocean] = AtmosphereConfig.Ocean;
        targets[(int)Biome.Taiga] = AtmosphereConfig.Taiga;
        targets[(int)Biome.Frozen] = AtmosphereConfig.Frozen;
        targets[(int)Biome.Steppe] = AtmosphereConfig.Steppe;
        targets[(int)Biome.Savanna] = AtmosphereConfig.Savanna;
        targets[(int)Biome.Jungle] = AtmosphereConfig.Jungle;
        targets[(int)Biome.Charred] = AtmosphereConfig.Charred;
        targets[(int)Biome.Swamp] = AtmosphereConfig.Swamp;
        targets[(int)Biome.Mangrove] = AtmosphereConfig.Mangrove;
        targets[(int)Biome.Beach] = AtmosphereConfig.Beach;
        return targets;
    }

    /// <summary>The atmosphere an eye over <paramref name="biome"/> should see; neutral for an unknown one.</summary>
    public static SurfaceAtmosphere Target(Biome biome)
    {
        var i = (int)biome;
        return (uint)i < (uint)Targets.Length ? Targets[i] : SurfaceAtmosphere.Neutral;
    }

    /// <summary>The atmosphere the eye heads for: its biome's at full <paramref name="share"/> (how much of the open
    /// surface air the eye is in, 0 deep in a cave or above the cloud slab), neutral at none.</summary>
    public static SurfaceAtmosphere Target(Biome biome, float share) =>
        SurfaceAtmosphere.Lerp(SurfaceAtmosphere.Neutral, Target(biome), MathUtils.Clamp01(share));

    /// <summary>Eases every field of <paramref name="current"/> toward <paramref name="target"/> over
    /// <paramref name="dt"/> seconds at <see cref="AtmosphereConfig.EaseRate"/>, never past it.</summary>
    public static SurfaceAtmosphere Ease(in SurfaceAtmosphere current, in SurfaceAtmosphere target, float dt) =>
        SurfaceAtmosphere.Lerp(current, target, MathUtils.Damp(0f, 1f, AtmosphereConfig.EaseRate, dt));

    /// <summary>The sRGB <paramref name="palette"/> with its zenith and horizon moved toward the atmosphere's sky hue
    /// at their own brightness (<see cref="SurfaceAtmosphere.TowardHue"/>, so night stays dark); the glow is left
    /// alone.</summary>
    public static SkyPalette Apply(SkyPalette palette, in SurfaceAtmosphere a) => palette with
    {
        Zenith = SurfaceAtmosphere.TowardHue(palette.Zenith, a.SkyHue, a.ZenithMix),
        Horizon = SurfaceAtmosphere.TowardHue(palette.Horizon, a.SkyHue, a.HorizonMix),
    };

    /// <summary>Which mote drifts around an eye over <paramref name="biome"/> and how many a second, by day
    /// (<paramref name="day"/>) or not: pollen over the meadows and woods and dust over the dry lands by day, ash over
    /// the Charred province at any hour; none elsewhere.</summary>
    public static (FireParticleKind? Kind, float PerSecond) Motes(Biome biome, bool day) => biome switch
    {
        Biome.Forest or Biome.Steppe or Biome.Jungle when day => (FireParticleKind.Pollen, ParticleConfig.PollenPerSecond),
        Biome.Desert or Biome.Savanna when day => (FireParticleKind.Dust, ParticleConfig.DustPerSecond),
        Biome.Charred => (FireParticleKind.Ash, ParticleConfig.AshPerSecond),
        _ => (null, 0f),
    };

    /// <summary>The mist density at the eye: the atmosphere's, thickened by its twilight boost as the sun crosses the
    /// horizon (<paramref name="twilight"/> 0..1, the palette's dusk amount).</summary>
    public static float MistDensity(in SurfaceAtmosphere a, float twilight) =>
        a.MistDensity * MathUtils.Lerp(1f, a.TwilightMistBoost, MathUtils.Clamp01(twilight));
}
