namespace VoxelEngine.Rendering;

/// <summary>
/// The draw order of an opaque terrain pass: what has faded in first, front to back so the depth test rejects the most,
/// then what is still fading in, which blends over it. GL-free.
/// </summary>
public static class FadeOrder
{
    public static int Compare(bool fadedInA, float distSqA, bool fadedInB, float distSqB) =>
        fadedInA != fadedInB ? (fadedInA ? -1 : 1) : distSqA.CompareTo(distSqB);
}
