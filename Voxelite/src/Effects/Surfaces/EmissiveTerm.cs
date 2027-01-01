using System.Numerics;

namespace VoxelEngine.Effects.Surfaces;

/// <summary>
/// The C# twin of test-fragment.glsl's emissive term: a glowing texel adds its own color times its mask
/// times the strength, whatever light falls on it, and that same amount is the fragment's glow (the
/// glow buffer the bloom blurs), less the share the fog took.
/// </summary>
public static class EmissiveTerm
{
    /// <summary>What a texel of linear color <paramref name="texel"/> emits through a mask value of
    /// <paramref name="mask"/> (0..1) at <paramref name="strength"/>; added to the lit color.</summary>
    public static Vector3 Emit(Vector3 texel, float mask, float strength) => texel * (mask * strength);

    /// <summary>The glow buffer's share of <paramref name="emitted"/> once the fog has taken
    /// <paramref name="fogged"/> (0..1, the fragment's <c>f * f</c>) of the fragment.</summary>
    public static Vector3 Glow(Vector3 emitted, float fogged) => emitted * (1f - fogged);
}
