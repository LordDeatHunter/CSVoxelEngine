namespace VoxelEngine.Particles.Sprites;

/// <summary>JSON shape of a sprite particle kind (<c>data/particles/&lt;name&gt;.json</c>), read by
/// <see cref="SpriteParticleRegistry"/>; its frames are the image of the same name in <c>textures/particles/</c>.</summary>
public sealed class SpriteParticleDefinition
{
    /// <summary><c>solid</c> (alpha blended, unlit unless <see cref="Lit"/>) or <c>additive</c> (light, which glows). Required.</summary>
    public string? Blend { get; set; }

    /// <summary>Seconds a particle lives, [least, most]. Required.</summary>
    public float[]? Life { get; set; }

    /// <summary>Whether the strip repeats at <see cref="SecondsPerFrame"/> instead of playing once over the life.</summary>
    public bool Loop { get; set; }

    /// <summary>Seconds each frame of a looping strip shows; only for one that loops.</summary>
    public float? SecondsPerFrame { get; set; }

    /// <summary>Random speed in any direction a puff starts with, in blocks per second.</summary>
    public float Speed { get; set; }

    /// <summary>Steady upward speed in blocks per second (negative sinks).</summary>
    public float Rise { get; set; }

    /// <summary>Downward acceleration in blocks per second squared.</summary>
    public float Gravity { get; set; }

    /// <summary>How fast its own velocity dies off, per second.</summary>
    public float Drag { get; set; }

    /// <summary>Sideways swaying speed in blocks per second.</summary>
    public float Sway { get; set; }

    /// <summary>The share of the wind it rides.</summary>
    public float Wind { get; set; }

    /// <summary>Its opacity in mid life, above 0 up to 1.</summary>
    public float Alpha { get; set; } = 1f;

    /// <summary>The share of its life it fades in over.</summary>
    public float FadeIn { get; set; }

    /// <summary>The share of its life it fades out over.</summary>
    public float FadeOut { get; set; }

    /// <summary>Whether the frame's top points where it flies, instead of the quad facing the camera upright.</summary>
    public bool Along { get; set; }

    /// <summary>Whether the light where it appears dims it (matter, not light).</summary>
    public bool Lit { get; set; }

    /// <summary>The share of the usual trail and burst a projectile sheds of it (<see cref="ProjectileTrails"/>), above 0 up
    /// to 1: a big, slow one would hide what the projectile is shot at.</summary>
    public float Trail { get; set; } = 1f;

    /// <summary>Colors (<c>#RRGGBB</c>) its texels are multiplied by, one picked per particle; as drawn when absent.</summary>
    public string[]? Tints { get; set; }
}
