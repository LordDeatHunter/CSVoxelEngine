using System.Collections.Generic;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>A face of a chunk's cell that grew crystals, packed: the cell's <see cref="Chunk.Idx"/> and the face.</summary>
internal static class SpikeFace
{
    internal static uint Pack(int idx, int face) => (uint)idx | (uint)face << 16;

    internal static int IdxOf(uint packed) => (int)(packed & 0xFFFF);

    internal static int FaceOf(uint packed) => (int)(packed >> 16);

    /// <summary>At most <paramref name="cap"/> of the faces, spread evenly over the list, or null when it is empty.</summary>
    internal static uint[]? Sample(List<uint> faces, int cap)
    {
        if (faces.Count == 0) return null;
        var sample = new uint[int.Min(faces.Count, cap)];
        for (var i = 0; i < sample.Length; i++)
            sample[i] = faces[(int)((long)i * faces.Count / sample.Length)];
        return sample;
    }
}
