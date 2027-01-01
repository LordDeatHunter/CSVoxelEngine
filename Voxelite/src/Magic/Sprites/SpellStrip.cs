using System;

namespace VoxelEngine.Magic.Sprites;

/// <summary>
/// One effect strip of <c>assets/textures/arcana/fx</c> as its JSON describes it and as it sits in the sprite
/// renderer's texture array: equal square frames, <see cref="Frames"/> of them from layer <see cref="FirstLayer"/>.
/// </summary>
/// <param name="FirstLayer">The array layer of frame 0.</param>
/// <param name="Frames">How many frames it has.</param>
/// <param name="SecondsPerFrame">How long each frame shows.</param>
/// <param name="Loop">Whether it wraps (a flying body) or plays once (an impact).</param>
/// <param name="Additive">Whether it is light (drawn additively) or a solid thing (alpha).</param>
/// <param name="Glows">Whether a solid one lights the glow buffer too: a flame that keeps its colors against a bright sky.</param>
/// <param name="Blocks">How many blocks across one frame is at the art's density (32 texels a block).</param>
public readonly record struct SpellStrip(int FirstLayer, int Frames, float SecondsPerFrame, bool Loop, bool Additive,
    bool Glows, float Blocks)
{
    /// <summary>How long a one-shot strip plays; infinite for a loop.</summary>
    public float Seconds => Loop ? float.PositiveInfinity : Frames * SecondsPerFrame;

    /// <summary>The array layer to draw at <paramref name="age"/> seconds, or -1 once a one-shot strip is over.</summary>
    public int LayerAt(float age)
    {
        if (Frames <= 0 || SecondsPerFrame <= 0f) return -1;
        var frame = (int)MathF.Floor(MathF.Max(0f, age) / SecondsPerFrame);
        if (Loop) return FirstLayer + frame % Frames;
        return frame < Frames ? FirstLayer + frame : -1;
    }
}
