using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Blocks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// Where a tapped wood's holes sit (<see cref="TapHoleProfile"/>, the rubber tree's): a pure function of the cell and
/// its wood state, so worldgen, growth, saves, the mesher, the server and every client agree without storing a thing.
/// A hole is on a natural trunk cell (its parent straight below, never the root, a shell, a full cube or placed wood) at
/// least <see cref="TapHoleProfile.MinThickness"/> thick, on a share of them picked by a position hash, on one of the
/// four sides picked by the same hash, and never on a side a branch leaves from. A trunk thickening past the threshold
/// gains its holes as it grows; nothing ever removes one but the wood itself. GL-free.
/// </summary>
public static class TapHoles
{
    // Salts the position hash apart from every other per-cell roll
    private const int Salt = 0x7A9;

    /// <summary>Parent direction of a cell whose parent lies straight below it (<see cref="Chunk.CubeFaces"/> order).</summary>
    private const int ParentBelow = 5;

    /// <summary>Whether <paramref name="state"/> is a natural, thin trunk cell grown straight up from the one below.</summary>
    public static bool IsTrunk(byte state) =>
        WoodState.Parent(state) == ParentBelow && !WoodState.IsShell(state) && !WoodState.IsFullCube(state);

    /// <summary>
    /// The side (0..3, <see cref="Chunk.CubeFaces"/> order) carrying the hole of the world cell at (x, y, z) holding
    /// <paramref name="id"/> in <paramref name="state"/>, or -1 when it carries none, reading the neighbor on that side
    /// out of a mesh snapshot (<paramref name="padded"/> ids and <paramref name="paddedState"/> at padded index
    /// <paramref name="pIdx"/>), allocation-free: a branch leaving on that side keeps the hole off it.
    /// </summary>
    internal static int FaceInSnapshot(ushort id, byte state, int x, int y, int z, ushort[] padded, byte[] paddedState,
        int pIdx)
    {
        if (!Candidate(id, state, x, y, z, out var face)) return -1;
        var nb = pIdx + ChunkFaceTables.FaceNeighborDelta[face];
        return TreeWoodShape.Connects(id, state, padded[nb], paddedState[nb], face) ? -1 : face;
    }

    /// <summary>The hole's side of a world cell (as <see cref="FaceInSnapshot"/>), reading it and its neighbor out of
    /// <paramref name="chunks"/>; -1 for an unloaded cell or a cell with no hole.</summary>
    public static int FaceAt(ChunkManager chunks, int x, int y, int z)
    {
        if (!chunks.TryGetCell(x, y, z, out var id, out var state)) return -1;
        if (!Candidate(id, state, x, y, z, out var face)) return -1;
        var n = Chunk.CubeFaces[face].normal;
        if (!chunks.TryGetCell(x + (int)n.X, y, z + (int)n.Z, out var sideId, out var sideState)) return -1;
        return TreeWoodShape.Connects(id, state, sideId, sideState, face) ? -1 : face;
    }

    /// <summary>
    /// What a tap aimed at face <paramref name="face"/> of the cell at (x, y, z) finds: the hole, a trunk too young for
    /// holes, or nothing to tap.
    /// </summary>
    public static TapSpot Classify(ChunkManager chunks, int x, int y, int z, int face)
    {
        if (!chunks.TryGetCell(x, y, z, out var id, out var state) || BlockType.ById[id]?.TapHole is not { } hole)
            return TapSpot.NotAHole;
        if (IsTrunk(state) && WoodState.Thickness(state) < hole.MinThickness) return TapSpot.TooYoung;
        return face >= 0 && FaceAt(chunks, x, y, z) == face ? TapSpot.Hole : TapSpot.NotAHole;
    }

    /// <summary>The side (0..3) a horizontal face <paramref name="normal"/> points out of, or -1 for the top, the bottom
    /// or no face.</summary>
    public static int FaceOfNormal(Vector3 normal)
    {
        for (var face = 0; face < 4; face++)
            if (Vector3.Dot(Chunk.CubeFaces[face].normal, normal) > 0.5f)
                return face;
        return -1;
    }

    /// <summary>The middle of the hole on side <paramref name="face"/> of the cell at (x, y, z) whose wood is in
    /// <paramref name="state"/>: on the trunk's real surface, whatever its thickness.</summary>
    public static Vector3 HolePoint(int x, int y, int z, int face, byte state)
    {
        var normal = Chunk.CubeFaces[Math.Clamp(face, 0, 3)].normal;
        var half = TreeWoodShape.HalfWidth(WoodState.Thickness(state));
        return new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) + normal * half;
    }

    // The hash's pick for a mature trunk cell: whether it carries a hole and on which side, before the branch check
    private static bool Candidate(ushort id, byte state, int x, int y, int z, out int face)
    {
        face = -1;
        if (id == 0 || BlockType.ById[id]?.TapHole is not { } hole) return false;
        if (!IsTrunk(state) || WoodState.Thickness(state) < hole.MinThickness) return false;
        var hash = SplitMix64.Hash(x, z, y ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= hole.Chance) return false;
        face = (int)(SplitMix64.Unit(hash, 1) * 4f) & 3;
        return true;
    }
}
