using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>
/// One jungle shrine, whole: the shrine on the surface, the way down and the shrine it leads out through below, as the
/// cells each chunk copies its part of, and the working parts the simulation runs. Immutable, a pure function of its
/// placement cell and the seed.
/// </summary>
public sealed class JungleShrineSite
{
    private readonly Dictionary<(int X, int Y, int Z), (ushort Index, int Cell)[]> _cells;
    private readonly ShrineBox[] _boxes;
    // The part that stands in the open air, with the ground eased round it
    private readonly ShrineBox _surface;

    internal JungleShrineSite(int cellX, int cellZ, ShrineTempleShape shape, in ShrineFrame temple, in ShrineFrame gate,
        IReadOnlyList<ShrinePiece> pieces, ShrineFeatures features, ShrineCanvas canvas)
    {
        Key = (cellX, cellZ);
        Shape = shape;
        Temple = temple;
        Gate = gate;
        Pieces = pieces;
        Features = features;
        _cells = canvas.Freeze();
        var body = ShrineTemple.Bounds(shape, temple);
        const int blend = JungleShrineConfig.GroundBlend + 2;
        _surface = new ShrineBox(body.MinX - blend, body.MinY, body.MinZ - blend, body.MaxX + blend, body.MaxY, body.MaxZ + blend);
        _boxes = new ShrineBox[pieces.Count + 2];
        _boxes[0] = body;
        _boxes[1] = ShrineGate.Bounds(gate);
        for (var i = 0; i < pieces.Count; i++) _boxes[i + 2] = pieces[i].Box;
        Bounds = _boxes[0];
        foreach (var box in _boxes) Bounds = Bounds.Union(box);
    }

    /// <summary>The placement cell, the shrine's key.</summary>
    public (int CellX, int CellZ) Key { get; }

    internal ShrineTempleShape Shape { get; }

    /// <summary>The surface shrine's frame (<see cref="ShrineTempleShape"/>).</summary>
    internal ShrineFrame Temple { get; }

    /// <summary>The lower shrine's frame (<see cref="ShrineGate"/>).</summary>
    internal ShrineFrame Gate { get; }

    /// <summary>The pieces of the way, the lowest first.</summary>
    internal IReadOnlyList<ShrinePiece> Pieces { get; }

    public ShrineFeatures Features { get; }

    /// <summary>The box round everything it builds.</summary>
    public ShrineBox Bounds { get; }

    /// <summary>The ground before the front stairs, where a visitor arrives.</summary>
    public (int X, int Y, int Z) Front => Temple.At(0, -Shape.Rise, Shape.StairFoot + 3);

    /// <summary>The first of the hall's own ground before the lower shrine's steps.</summary>
    public (int X, int Y, int Z) Exit => ShrineGate.Foot(Gate);

    /// <summary>Whether the cell lies in one of its parts, walls and all.</summary>
    public bool Holds(int x, int y, int z)
    {
        if (!Bounds.Holds(x, y, z)) return false;
        foreach (var box in _boxes)
            if (box.Holds(x, y, z)) return true;
        return false;
    }

    /// <summary>Whether anything of it, or the ground eased round the upper shrine, reaches into the columns at the
    /// surface.</summary>
    internal bool MeetsSurface(int minX, int minZ, int maxX, int maxZ) => _surface.MeetsColumns(minX, minZ, maxX, maxZ);

    /// <summary>Whether one of its parts meets the box.</summary>
    internal bool Meets(in ShrineBox box)
    {
        if (!Bounds.Meets(box)) return false;
        foreach (var part in _boxes)
            if (part.Meets(box)) return true;
        return false;
    }

    /// <summary>Whether the lower shrine and the ground before it reach into the columns.</summary>
    internal bool MeetsGate(int minX, int minZ, int maxX, int maxZ) => _boxes[1].MeetsColumns(minX, minZ, maxX, maxZ);

    /// <summary>The highest cell of the surface shrine.</summary>
    internal int TopY => _boxes[0].MaxY;

    /// <summary>Copies the part of it that lies in the chunk whose minimum corner is given.</summary>
    internal void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        if (!_cells.TryGetValue((worldX0 >> Chunk.SizeShift, worldY0 >> Chunk.SizeShift, worldZ0 >> Chunk.SizeShift), out var cells)) return;
        foreach (var (index, cell) in cells) StructureStamper.WriteCell(blocks, ref state, index, cell);
    }

    /// <summary>Every cell it writes (tests).</summary>
    internal IEnumerable<((int X, int Y, int Z) At, ushort Id, byte State)> Cells()
    {
        foreach (var (key, cells) in _cells)
        foreach (var (index, cell) in cells)
        {
            var local = Chunk.LocalOfIdx(index);
            yield return ((key.X * Chunk.Size + (int)local.X, key.Y * Chunk.Size + (int)local.Y, key.Z * Chunk.Size + (int)local.Z),
                StructureCell.BlockOf(cell), StructureCell.StateOf(cell));
        }
    }
}
