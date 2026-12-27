namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// The one gate that keeps another land form, a landmark or a lake off the hashed mountains: the rare
/// <see cref="WildMassifs"/> and the common <see cref="CraggyRanges"/>. Both answer from verdicts that never read a height
/// with their own term in it, so a height term's or a lake's verdict may ask.
/// </summary>
internal static class RangeSites
{
    /// <summary>Whether a wild massif or a craggy range stands within <paramref name="distance"/> of (x, z).</summary>
    internal static bool IsNear(float x, float z, float distance) =>
        WildMassifs.IsNear(x, z, distance) || CraggyRanges.IsNear(x, z, distance);
}
