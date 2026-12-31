using System.Runtime.CompilerServices;
using VoxelEngine.Effects.Lighting;
using static VoxelEngine.Chunks.Chunk;
using static VoxelEngine.Chunks.Meshing.ChunkFaceTables;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The per-corner light queries the mesher samples from a build's light (<see cref="LightFlood"/>), which lies in the
/// layout of the padded block snapshot, so one index names a cell in both.
/// </summary>
internal static class ChunkLighting
{
    /// <summary>
    /// Minecraft-style smooth light of corner <paramref name="j"/> of face <paramref name="face"/>
    /// of the cell at padded index <paramref name="pIdx"/>: sun and lamp light each summed over four
    /// samples - the air cell in front of the face and the side1, side2 and corner cells the AO
    /// of that corner reads - returned as <c>sunSum | blockSum &lt;&lt; 6 | tint &lt;&lt; 12</c>
    /// (each sum 0..60, so a vertex takes <c>sum / 60</c>, which equals <c>level / 15</c> exactly
    /// under uniform light; <c>tint</c> is the 10-bit <see cref="LightTint"/> code of the same four
    /// (level, slot) samples, so the low 12 bits alone are the light). A side sample that does not pass light is replaced by the front cell's value: a
    /// blocked cell always stores 0, so counting it would darken the corner a second time on top
    /// of the AO that cell already casts. The corner sample likewise counts only if it passes
    /// light and at least one side is open, so light never leaks in through a sealed diagonal. A
    /// substituted sample counts with the front cell's color slot as well as its level.
    /// <paramref name="j"/> follows the <c>CubeFaces[face].face</c> corner order, the same
    /// assumption the per-corner AO makes of a quad's positions.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int SmoothCornerLight(int face, int j, byte[] sunLight, byte[] blockLight, int pIdx,
        ushort side1Id, ushort side2Id, ushort cornerId)
    {
        var front = pIdx + FaceNeighborDelta[face];
        var d = AODeltas[face];
        var passes = BlockType.PassesLightById;
        var open1 = passes[side1Id];
        var open2 = passes[side2Id];
        var openC = passes[cornerId] && (open1 || open2);
        var i1 = open1 ? pIdx + d[j * 3] : front;
        var i2 = open2 ? pIdx + d[j * 3 + 1] : front;
        var iC = openC ? pIdx + d[j * 3 + 2] : front;
        var sun = sunLight[front] + sunLight[i1] + sunLight[i2] + sunLight[iC];
        // blockLight holds level | slot << 4 (see LightFlood)
        int bF = blockLight[front], b1 = blockLight[i1], b2 = blockLight[i2], bC = blockLight[iC];
        int lF = bF & BlockLevelMask, l1 = b1 & BlockLevelMask, l2 = b2 & BlockLevelMask, lC = bC & BlockLevelMask;
        var tint = LightTint.FromSamples(lF, bF >> 4, l1, b1 >> 4, l2, b2 >> 4, lC, bC >> 4);
        return sun | (lF + l1 + l2 + lC) << 6 | tint << 12;
    }

    /// <summary>
    /// The four <see cref="SmoothCornerLight"/> codes of face <paramref name="face"/> of the cell
    /// at padded index <paramref name="pIdx"/>, for an emitter to interpolate over the geometry it
    /// draws inside the cell (<see cref="FaceLight"/>).
    /// </summary>
    internal static FaceLight SmoothFaceLight(int face, ushort[] padded, int pIdx, byte[] sunLight,
        byte[] blockLight) =>
        FaceLight.FromCorners(face,
            SmoothCornerCode(face, 0, padded, pIdx, sunLight, blockLight),
            SmoothCornerCode(face, 1, padded, pIdx, sunLight, blockLight),
            SmoothCornerCode(face, 2, padded, pIdx, sunLight, blockLight),
            SmoothCornerCode(face, 3, padded, pIdx, sunLight, blockLight));

    private static int SmoothCornerCode(int face, int j, ushort[] padded, int pIdx, byte[] sunLight,
        byte[] blockLight)
    {
        var d = AODeltas[face];
        return SmoothCornerLight(face, j, sunLight, blockLight, pIdx,
            padded[pIdx + d[j * 3]], padded[pIdx + d[j * 3 + 1]], padded[pIdx + d[j * 3 + 2]]);
    }

    /// <summary>
    /// An emitter's light for face <paramref name="face"/>: the cell face's smooth corner light
    /// when the neighbor in front of it is open, otherwise the flat light of
    /// the cell itself - a face backed against an occluder must not average the
    /// occluder's zero light, or it renders black.
    /// </summary>
    internal static FaceLight EmitterFaceLight(int face, ushort[] padded, int pIdx, byte[] sunLight,
        byte[] blockLight) =>
        BlockType.Occludes(padded[pIdx + FaceNeighborDelta[face]])
            ? FaceLight.Flat(sunLight[pIdx], (byte)(blockLight[pIdx] & BlockLevelMask),
                (byte)(blockLight[pIdx] >> 4))
            : SmoothFaceLight(face, padded, pIdx, sunLight, blockLight);

    /// <summary>
    /// The nine chunk columns' terrain around chunk (chunkX, chunkZ), written to
    /// columns[dx * 3 + dz] for chunk column (chunkX - 1 + dx, chunkZ - 1 + dz). Because
    /// LightBorder (15) is smaller than Size (16) the light volume never reaches past those nine,
    /// and neither does the padded snapshot's water-surface lookup or the +1 tint corners, so
    /// fetching them once replaces LightSize^2 cache probes (PERF_TODO C2) and serves every
    /// terrain read of the build. Returns false when <paramref name="source"/> lacks one (a
    /// streamed column that has not arrived): the build must then be abandoned, never fed a
    /// substitute, and the dirty gate in <see cref="ChunkManager"/> keeps such a build from being
    /// scheduled in the first place. The worldgen source always fills all nine.
    /// </summary>
    internal static bool FillColumns(IColumnSource source, int chunkX, int chunkZ, ColumnTerrain[] columns)
    {
        for (var dx = 0; dx < 3; dx++)
        for (var dz = 0; dz < 3; dz++)
            if (!source.TryGet(chunkX - 1 + dx, chunkZ - 1 + dz, out columns[dx * 3 + dz]))
                return false;
        return true;
    }

    /// <summary>Whether voxel light travels through a block: air, plus leaves, whose canopy
    /// stays lit through instead of casting solid shade, plus tree wood, which is mostly far
    /// thinner than a full cube and should dapple rather than block, plus the
    /// ankle-high pebbles, which are too small to shade. Everything else
    /// (rock, planks) still blocks. AO likewise ignores leaves and thin shapes
    /// (see <see cref="BlockType.OccludesAO"/>); geometry culling does not
    /// (see <see cref="BlockType.Occludes"/>). Which blocks pass is data now:
    /// <c>light.passes</c> in each block's JSON, defaulting to "not a full cube".</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool PassesLight(ushort blockId) => BlockType.PassesLightById[blockId];
}
