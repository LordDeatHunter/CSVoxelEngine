using System;
using System.Numerics;

namespace VoxelEngine.Effects.Sky;

/// <summary>
/// One frame's uniform mist: the same <see cref="Density"/> per block everywhere around the eye, with no ground or
/// height to it, colored <see cref="Color"/> (linear) and never taking more than <see cref="MaxAmount"/> of a pixel.
/// It is the second layer of the mist pass (<see cref="Mist.VeilAmount"/>, <c>mist-fragment.glsl</c>), laid over the
/// height mist (<see cref="MistParams"/>). The inside of a cloud feeds it (<c>CloudInterior.Veil</c>); any other
/// source of an all-round fog adds its own with <see cref="Plus"/>. A density of 0 is no veil.
/// </summary>
public readonly record struct MistVeil(float Density, Vector3 Color, float MaxAmount)
{
    /// <summary>No veil.</summary>
    public static readonly MistVeil None = new(0f, Vector3.Zero, 0f);

    /// <summary>Whether the frame has any veil worth drawing.</summary>
    public bool Visible => Density > 1e-6f && MaxAmount > 1e-4f;

    /// <summary>
    /// Two veils as one: their densities add, the color is each one's weighted by the density it brings, and the cap
    /// is the higher of the two, so a source with nothing to add leaves the other exactly as it was.
    /// </summary>
    public MistVeil Plus(in MistVeil other)
    {
        if (!other.Visible) return this;
        if (!Visible) return other;
        var density = Density + other.Density;
        return new MistVeil(density, (Color * Density + other.Color * other.Density) / density,
            MathF.Max(MaxAmount, other.MaxAmount));
    }
}
