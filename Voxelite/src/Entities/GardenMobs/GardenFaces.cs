using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>The geometry of the <see cref="GardenFace"/>s: which way a body on one grows, how a model standing on y = 0 is
/// turned to it, and which face of a cell has a block to root in. GL-free.</summary>
public static class GardenFaces
{
    // The order a bloom with no face named looks for one in: the floor, then overhead, then the walls
    private static readonly GardenFace[] All = Enum.GetValues<GardenFace>();

    /// <summary>The unit direction a body rooted on <paramref name="face"/> grows in.</summary>
    public static Vector3 Normal(GardenFace face) => face switch
    {
        GardenFace.Ceiling => -Vector3.UnitY,
        GardenFace.WallEast => Vector3.UnitX,
        GardenFace.WallWest => -Vector3.UnitX,
        GardenFace.WallSouth => Vector3.UnitZ,
        GardenFace.WallNorth => -Vector3.UnitZ,
        _ => Vector3.UnitY,
    };

    /// <summary>The rotation that turns a model's up (+Y) to <paramref name="face"/>'s <see cref="Normal"/>.</summary>
    public static Matrix4x4 Turn(GardenFace face) => face switch
    {
        GardenFace.Floor => Matrix4x4.Identity,
        GardenFace.Ceiling => Matrix4x4.CreateRotationX(MathF.PI),
        _ => Matrix4x4.CreateFromAxisAngle(Vector3.Cross(Vector3.UnitY, Normal(face)), MathF.PI * 0.5f),
    };

    /// <summary>The face <paramref name="value"/> names, the floor for one no face has (a save or a packet of another
    /// version).</summary>
    public static GardenFace FromNumber(int value) =>
        value >= 0 && value < All.Length ? (GardenFace)value : GardenFace.Floor;

    /// <summary>The middle of <paramref name="face"/> in the cell holding <paramref name="point"/>: where a body rooted there
    /// begins.</summary>
    public static Vector3 AnchorIn(Vector3 point, GardenFace face)
    {
        var (x, y, z) = point.BlockCell();
        return new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) - Normal(face) * 0.5f;
    }

    /// <summary>Whether the block behind <paramref name="anchor"/> on <paramref name="face"/> still holds a root: solid, or
    /// in a chunk that is not loaded.</summary>
    public static bool Holds(ChunkManager chunks, Vector3 anchor, GardenFace face)
    {
        var (x, y, z) = (anchor - Normal(face) * 0.1f).BlockCell();
        return !chunks.TryGetCell(x, y, z, out var id, out var state) || BlockType.IsSolidCell(id, state);
    }

    /// <summary>The first face of the cell holding <paramref name="point"/> with a loaded solid block behind it: the floor,
    /// the ceiling, then the walls. Null in open air.</summary>
    public static GardenFace? FindIn(ChunkManager chunks, Vector3 point)
    {
        foreach (var face in All)
        {
            var (x, y, z) = (AnchorIn(point, face) - Normal(face) * 0.1f).BlockCell();
            if (chunks.TryGetCell(x, y, z, out var id, out var state) && BlockType.IsSolidCell(id, state)) return face;
        }
        return null;
    }
}
