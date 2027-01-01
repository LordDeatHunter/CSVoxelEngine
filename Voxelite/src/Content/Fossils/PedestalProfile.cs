using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Content.Fossils;

/// <summary>
/// What makes a multiblock a museum pedestal (<c>pedestal</c>): the space over and around its plinth that nothing may be
/// built in, filled with an unseen block, and its brass plate. The space's own first cells hold what stands on the
/// pedestal (<see cref="Simulation.Museum.MuseumPedestals"/>). Cells and points are authored like the model, the front on north.
/// </summary>
/// <param name="SaveId">What a save calls it, 1..<see cref="LastSaveId"/>.</param>
/// <param name="Min">The first cell of the space from the volume's low corner.</param>
/// <param name="Size">How many cells of space there are along each axis.</param>
/// <param name="Plate">The middle of the plate's face.</param>
/// <param name="PlateSize">How wide and high the plate is.</param>
public sealed record PedestalProfile(byte SaveId, Vector3 Min, VolumeSize Size, Vector3 Plate, Vector2 PlateSize)
{
    /// <summary>The highest <see cref="SaveId"/> its cell has room for.</summary>
    public const int LastSaveId = 31;

    /// <summary>How many of the space's first cells, along the front, hold what stands on it.</summary>
    public const int DataCells = 4;

    /// <summary>The block that fills the space.</summary>
    public ushort SpaceId { get; internal set; }

    /// <summary>The world cell of the space's cell <paramref name="index"/>, X fastest, then Y, then Z, for the pedestal
    /// <paramref name="type"/> whose anchor stands at <paramref name="anchor"/>.</summary>
    internal Vector3 CellAt(BlockType type, Vector3 anchor, int facing, int index)
    {
        var x = index % Size.X;
        var y = index / Size.X % Size.Y;
        var z = index / (Size.X * Size.Y);
        return type.Multiblock!.ToWorld(anchor, facing, Min + new Vector3(x + 0.5f, y + 0.5f, z + 0.5f)).Floor();
    }

    /// <summary>Every world cell of the space.</summary>
    internal IEnumerable<Vector3> CellsAt(BlockType type, Vector3 anchor, int facing)
    {
        for (var i = 0; i < Size.Count; i++) yield return CellAt(type, anchor, facing, i);
    }

    /// <summary>The space's two far corners in the world.</summary>
    internal (Vector3 Min, Vector3 Max) BoundsAt(BlockType type, Vector3 anchor, int facing)
    {
        var a = type.Multiblock!.ToWorld(anchor, facing, Min);
        var b = type.Multiblock.ToWorld(anchor, facing, Min + Size.Extent);
        return (Vector3.Min(a, b), Vector3.Max(a, b));
    }
}
