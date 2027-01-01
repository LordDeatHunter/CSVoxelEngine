namespace VoxelEngine.Content.Definitions;

/// <summary>
/// The <c>mire</c> object of a block file: the block is ground that swallows what stands on it (quicksand, deep mud), see
/// <see cref="VoxelEngine.Mires.MireProfile"/>. Only on a plain solid full cube with a <c>movementSpeed</c> above 0. Every
/// field but <see cref="Sfx"/> and <see cref="Bubble"/> is required.
/// </summary>
public sealed class MireDefinition
{
    /// <summary>How deep it drags a body that does not struggle, in blocks.</summary>
    public float? Depth { get; set; }

    /// <summary>Sink speeds in blocks a second: standing still or crouching, walking, and struggling, each above the one
    /// before.</summary>
    public float? Rest { get; set; }
    public float? Walk { get; set; }
    public float? Struggle { get; set; }

    /// <summary>Share of a jump's speed left near the surface, 0..1.</summary>
    public float? Jump { get; set; }

    /// <summary>The fog of an eye under it, <c>[r, g, b]</c> in 0..255.</summary>
    public float[]? EyeFog { get; set; }

    /// <summary>Sound group of a body going in or working through it. Omitted: the block's own <c>stepSfx</c>.</summary>
    public string? Sfx { get; set; }

    /// <summary>The sprite particle (<c>data/particles</c>) that now and then swells and pops on its open surface.</summary>
    public string? Bubble { get; set; }
}
