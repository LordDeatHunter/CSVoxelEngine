using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Sky.Homes;

/// <summary>
/// One site of the sky people, finished: its buildings, its paths, and the land under them, so any cell of it is answered
/// from the site alone (<see cref="CellAt"/>). A building's own cells come first, then the stone foot under it, then the
/// paths. Immutable.
/// </summary>
public sealed class SkyHomeSite
{
    private const int None = int.MinValue;

    private readonly int _width;
    private readonly byte[] _part;
    private readonly int[] _ground;
    private readonly SkyHomePath?[] _paths;

    internal SkyHomeSite(SkyHomeSiteKind kind, int x, int y, int z, IReadOnlyList<PlacedStructure> buildings,
        IReadOnlyDictionary<(int X, int Z), SkyHomePath> paths, SkyHomeLand land)
    {
        Kind = kind;
        (X, Y, Z) = (x, y, z);
        Buildings = buildings;
        (MinX, MinY, MinZ, MaxX, MaxY, MaxZ) = (int.MaxValue, int.MaxValue, int.MaxValue, int.MinValue, int.MinValue, int.MinValue);
        foreach (var b in buildings)
        {
            Widen(b.MinX, b.OriginY, b.MinZ);
            Widen(b.MaxX, b.OriginY + b.Template.Height - 1, b.MaxZ);
        }
        foreach (var ((px, pz), path) in paths) Widen(px, path.Y, pz);

        _width = MaxX - MinX + 1;
        var columns = _width * (MaxZ - MinZ + 1);
        _part = new byte[columns];
        _ground = new int[columns];
        _paths = new SkyHomePath?[columns];
        for (var i = 0; i < buildings.Count; i++)
        for (var bx = buildings[i].MinX; bx <= buildings[i].MaxX; bx++)
        for (var bz = buildings[i].MinZ; bz <= buildings[i].MaxZ; bz++)
            _part[IndexOf(bx, bz)] = (byte)(i + 1);
        foreach (var ((px, pz), path) in paths) _paths[IndexOf(px, pz)] = path;

        for (var gx = MinX; gx <= MaxX; gx++)
        for (var gz = MinZ; gz <= MaxZ; gz++)
        {
            var i = IndexOf(gx, gz);
            _ground[i] = None;
            if (_part[i] == 0 && _paths[i] == null) continue;
            if (!land.TryTop(gx, gz, out var top)) continue;
            _ground[i] = top;
            MinY = Math.Min(MinY, top);
            MaxY = Math.Max(MaxY, top + SkyHomeConfig.PathHeadroom);
        }
    }

    /// <summary>What the site is.</summary>
    public SkyHomeSiteKind Kind { get; }

    /// <summary>Where a visitor arrives: the block walked on in front of the home's door, the shrine's gate or in the
    /// hamlet's yard.</summary>
    public int X { get; }
    public int Y { get; }
    public int Z { get; }

    /// <summary>The buildings, gates, garden beds and lantern posts, each on the height of its own land.</summary>
    public IReadOnlyList<PlacedStructure> Buildings { get; }

    /// <summary>The box round every cell the site writes, inclusive.</summary>
    public int MinX { get; private set; }
    public int MinY { get; private set; }
    public int MinZ { get; private set; }
    public int MaxX { get; private set; }
    public int MaxY { get; private set; }
    public int MaxZ { get; private set; }

    /// <summary>The cell the site writes at world (x, y, z): <see cref="StructureCell.None"/> where it leaves the world alone,
    /// else a packed <see cref="StructureCell"/>.</summary>
    public int CellAt(int x, int y, int z)
    {
        if (x < MinX || x > MaxX || z < MinZ || z > MaxZ) return StructureCell.None;
        // Never out of the sky's band, so the stamp's gate holds
        if (y < WorldGenerationConfig.SkyIslandBottomY || y > WorldGenerationConfig.SkyIslandTopY) return StructureCell.None;
        var i = IndexOf(x, z);
        if (_part[i] != 0)
        {
            var cell = BuildingCell(Buildings[_part[i] - 1], x, y, z, _ground[i]);
            if (cell != StructureCell.None) return cell;
        }

        return _paths[i] is { } path ? PathCell(path, y, _ground[i]) : StructureCell.None;
    }

    /// <summary>Whether the cell is the site's to keep free of trees, plants and vines: a building's whole box from the land
    /// up, and the head room over a path.</summary>
    internal bool Covers(int x, int y, int z)
    {
        if (x < MinX || x > MaxX || z < MinZ || z > MaxZ || y < MinY || y > MaxY + 1) return false;
        var i = IndexOf(x, z);
        if (_part[i] != 0)
        {
            var b = Buildings[_part[i] - 1];
            if (y >= Math.Min(b.OriginY, _ground[i] == None ? b.OriginY : _ground[i]) && y <= b.OriginY + b.Template.Height) return true;
        }

        return _paths[i] is { } path && y <= Math.Max(path.Y, _ground[i]) + SkyHomeConfig.PathHeadroom && y >= Math.Min(path.Y, _ground[i]);
    }

    /// <summary>The path or yard column at (x, z), or null.</summary>
    internal SkyHomePath? PathAt(int x, int z) => x < MinX || x > MaxX || z < MinZ || z > MaxZ ? null : _paths[IndexOf(x, z)];

    /// <summary>Whether the site's box comes into the inclusive world box.</summary>
    internal bool Meets(int minX, int minY, int minZ, int maxX, int maxY, int maxZ) =>
        MinX <= maxX && MaxX >= minX && MinZ <= maxZ && MaxZ >= minZ && MinY <= maxY && MaxY >= minY;

    private static int BuildingCell(in PlacedStructure b, int x, int y, int z, int ground)
    {
        var template = b.Template;
        int lx = x - b.MinX, ly = y - b.OriginY, lz = z - b.MinZ;
        if ((uint)ly < template.Height && template.CellAt(b.Turns, lx, ly, lz) is var cell && cell != StructureCell.None) return cell;
        // The foot: down from its layer to the land, never from a beam or a floor over open sky
        var home = template.Home!;
        if (ground == None || ly >= home.FootLayer || y <= ground) return StructureCell.None;
        return IsFooted(template, b.Turns, lx, lz) ? StructureCell.Pack(home.Foot, 0) : StructureCell.None;
    }

    /// <summary>Whether the template's column (lx, lz) stands on a foot: its foot layer holds a block there.</summary>
    internal static bool IsFooted(StructureTemplate template, int turns, int lx, int lz)
    {
        var cell = template.CellAt(turns, lx, template.Home!.FootLayer, lz);
        return cell != StructureCell.None && StructureCell.BlockOf(cell) != BlockType.Air;
    }

    private static int PathCell(in SkyHomePath path, int y, int ground)
    {
        if (y == path.Y) return path.Paving;
        if (y < path.Y) return y > ground ? StructureCell.Pack(SkyHomePaving.Foot, 0) : StructureCell.None;
        if (y == path.Y + 1 && path.Step != StructureCell.None) return path.Step;
        return y <= Math.Max(path.Y, ground) + SkyHomeConfig.PathHeadroom ? StructureCell.Pack(BlockType.Air, 0) : StructureCell.None;
    }

    private int IndexOf(int x, int z) => (z - MinZ) * _width + x - MinX;

    private void Widen(int x, int y, int z)
    {
        (MinX, MinY, MinZ) = (Math.Min(MinX, x), Math.Min(MinY, y), Math.Min(MinZ, z));
        (MaxX, MaxY, MaxZ) = (Math.Max(MaxX, x), Math.Max(MaxY, y), Math.Max(MaxZ, z));
    }
}
