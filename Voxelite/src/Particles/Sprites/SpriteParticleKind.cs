using System.Numerics;

namespace VoxelEngine.Particles.Sprites;

/// <summary>
/// One kind of sprite particle as its JSON (<see cref="SpriteParticleDefinition"/>) and its strip describe it: equal
/// square frames at the world's texel size, so it is <see cref="Blocks"/> across. GL-free.
/// </summary>
public sealed record SpriteParticleKind
{
    /// <summary>Its place in the registry, in file-name order: the sprite byte its quads carry.</summary>
    public required byte Id { get; init; }

    /// <summary>The JSON file's name.</summary>
    public required string Name { get; init; }

    /// <summary>Its strip's path.</summary>
    public required string TexturePath { get; init; }

    /// <summary>The side of a frame in texels.</summary>
    public required int FrameTexels { get; init; }

    /// <summary>How many frames the strip holds.</summary>
    public required int Frames { get; init; }

    /// <summary>Whether it is light (added, glowing) rather than matter (alpha blended).</summary>
    public bool Additive { get; init; }

    /// <summary>Seconds a frame of a repeating strip shows; 0 for a strip that plays once over the particle's life.</summary>
    public float LoopSecondsPerFrame { get; init; }

    /// <summary>Least and most seconds it lives.</summary>
    public required Vector2 Life { get; init; }

    public float Speed { get; init; }
    public float Rise { get; init; }
    public float Gravity { get; init; }
    public float Drag { get; init; }
    public float Sway { get; init; }
    public float Wind { get; init; }
    public float Alpha { get; init; }
    public float FadeIn { get; init; }
    public float FadeOut { get; init; }
    public bool Along { get; init; }
    public bool Lit { get; init; }

    /// <summary>The share of the usual trail and burst a projectile sheds of it.</summary>
    public float Trail { get; init; } = 1f;

    /// <summary>The sRGB tints one of which each particle takes; never empty.</summary>
    public Vector3[] Tints { get; init; } = [Vector3.One];

    /// <summary>How many blocks across a frame is.</summary>
    public float Blocks => FrameTexels / ParticleConfig.SpriteTexelsPerBlock;

    /// <summary>Whether the strip repeats.</summary>
    public bool Loops => LoopSecondsPerFrame > 0f;

    /// <summary>Its opacity at <paramref name="progress"/> (the share of its life gone): in over <see cref="FadeIn"/>,
    /// out over <see cref="FadeOut"/>.</summary>
    public float AlphaAt(float progress)
    {
        var alpha = Alpha;
        if (FadeIn > 0f) alpha *= MathUtils.Clamp01(progress / FadeIn);
        if (FadeOut > 0f) alpha *= MathUtils.Clamp01((1f - progress) / FadeOut);
        return alpha;
    }
}
