namespace VoxelEngine.Particles;

/// <summary>
/// The look and motion of one family of <see cref="BubbleParticle"/>: the bubble a swimmer
/// exhales, the bubble of a sea-floor vent, and the mote of marine snow drifting in open water.
/// </summary>
/// <param name="Size">Billboard edge in blocks, before the per-particle spread.</param>
/// <param name="Lifetime">Seconds it lives, before the per-particle spread.</param>
/// <param name="Rise">Vertical speed it settles to, blocks per second; negative sinks.</param>
/// <param name="Grow">Blocks its edge gains per second.</param>
/// <param name="Wobble">Scale of its sideways wobble.</param>
/// <param name="Opacity">Its alpha at full fade, 0..1.</param>
public readonly record struct BubbleProfile(float Size, float Lifetime, float Rise, float Grow, float Wobble, float Opacity)
{
    /// <summary>A bubble off the swimmer's mouth.</summary>
    public static readonly BubbleProfile Exhale = new(ParticleConfig.BubbleSize, ParticleConfig.BubbleLifetime,
        ParticleConfig.BubbleRise, ParticleConfig.BubbleGrow, 1f, 1f);

    /// <summary>A bubble of a sea-floor vent: faster, longer lived, so a stream stands tall.</summary>
    public static readonly BubbleProfile Vent = new(ParticleConfig.VentBubbleSize, ParticleConfig.VentBubbleLifetime,
        ParticleConfig.VentBubbleRise, ParticleConfig.BubbleGrow, 1f, ParticleConfig.VentBubbleOpacity);

    /// <summary>A mote of marine snow: a faint speck that drifts and slowly sinks.</summary>
    public static readonly BubbleProfile Mote = new(ParticleConfig.MoteSize, ParticleConfig.MoteLifetime,
        -ParticleConfig.MoteSink, 0f, ParticleConfig.MoteWobble, ParticleConfig.MoteOpacity);
}
