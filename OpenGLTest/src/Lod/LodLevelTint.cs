using System;

namespace VoxelEngine.Lod;

/// <summary>
/// Colors every far-LOD level apart when <c>VOXEL_LOD_TINT=1</c> (2-block cells red, 4 yellow, 8 blue, a chunk a block
/// magenta; real chunks keep their own colors), to see where each band begins. Read once and baked into the vertices, so
/// a dev aid only: a server so started sends its clients tinted regions.
/// </summary>
internal static class LodLevelTint
{
    internal static readonly bool IsOn = Environment.GetEnvironmentVariable("VOXEL_LOD_TINT")?.Trim() is "1" or "true";

    private static readonly (int R, int G, int B)[] Colors = [(255, 70, 60), (255, 220, 40), (60, 120, 255), (255, 70, 230)];

    /// <summary>The vertex color of a face of <paramref name="level"/> with baked shade <paramref name="shade"/>.</summary>
    internal static (byte R, byte G, byte B) Of(int level, byte shade)
    {
        var (r, g, b) = Colors[level];
        return ((byte)(r * shade / 255), (byte)(g * shade / 255), (byte)(b * shade / 255));
    }
}
