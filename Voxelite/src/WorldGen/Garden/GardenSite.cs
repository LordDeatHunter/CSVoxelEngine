using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// One Lost Garden (<see cref="GardenPlacement"/>): the landmass cell that holds it, its middle column, its ground row,
/// the way its mouth faces and the dungeon laid inside its hill (<see cref="Layout"/>). Coordinates inside are read in its
/// own frame (<see cref="ToLocal"/>): <c>u</c> runs in from the mouth, which opens on the hill's side at negative
/// <c>u</c>, <c>v</c> across it. Everything but the terrain round it follows from the constructor's few numbers, so a
/// client, which has no seed, rebuilds the same dungeon from them. Immutable.
/// </summary>
public sealed class GardenSite
{
    private readonly Lazy<GardenFurniture> _furniture;

    internal GardenSite(int cellX, int cellZ, int set, int centerX, int centerZ, int baseY, int facing, ulong hash)
    {
        CellX = cellX;
        CellZ = cellZ;
        Set = set;
        CenterX = centerX;
        CenterZ = centerZ;
        BaseY = baseY;
        Facing = facing & 3;
        Hash = hash;
        (InX, InZ) = Facing switch { 0 => (0, 1), 1 => (-1, 0), 2 => (0, -1), _ => (1, 0) };
        Layout = GardenLayoutBuilder.Build(hash, baseY);
        GardenFallsDeal.Deal(this);
        Outcrops = GardenShape.OutcropsOf(hash);
        Knolls = GardenShape.KnollsOf(hash);
        _furniture = new Lazy<GardenFurniture>(() => GardenFurnisher.Furnish(this));
    }

    /// <summary>The landmass cell and set (<see cref="Sky.SkyStoreys.FirstLandmasses"/> or
    /// <see cref="Sky.SkyStoreys.HighLandmasses"/>) of the garden's island: its key in saves and on the wire.</summary>
    public int CellX { get; }
    public int CellZ { get; }
    public int Set { get; }

    public (int CellX, int CellZ, int Set) Key => (CellX, CellZ, Set);

    /// <summary>The middle column of the hill.</summary>
    public int CenterX { get; }
    public int CenterZ { get; }

    /// <summary>The ground row: the grass round the hill and the ground floor's turf.</summary>
    public int BaseY { get; }

    /// <summary>The side the mouth opens to: 0 north (-z), 1 east (+x), 2 south (+z), 3 west (-x).</summary>
    public int Facing { get; }

    /// <summary>The site's hash, from which every later roll is drawn.</summary>
    public ulong Hash { get; }

    /// <summary>The world direction pointing in through the mouth (the local +u).</summary>
    public int InX { get; }
    public int InZ { get; }

    /// <summary>The dungeon inside.</summary>
    public GardenLayout Layout { get; }

    /// <summary>Every statue standing in it, the quiet rooms' and the puzzles', in the order they were stood: for its cells
    /// and for the world's <see cref="Simulation.Garden.GardenStatues"/> alike, so a client carves the same ones as its
    /// server.</summary>
    public IReadOnlyList<GardenStatueSpot> Statues => Furniture.Statues;

    /// <summary>The puzzles, hints and nooks' contents of the dungeon, laid out on first use from the layout and the hash
    /// alone, so a client's are its server's.</summary>
    public GardenFurniture Furniture => _furniture.Value;

    /// <summary>The rock outcrops on the hill, in its own frame.</summary>
    internal GardenOutcrop[] Outcrops { get; }

    /// <summary>The swells of the hill, in its own frame.</summary>
    internal GardenKnoll[] Knolls { get; }

    /// <summary>The lowest and highest rows the garden can fill, the plate's vines included.</summary>
    public int BottomY => BaseY - GardenShape.MaxDown;
    public int TopY => BaseY + GardenShape.MaxUp;

    public int MinX => CenterX - GardenShape.Reach;
    public int MaxX => CenterX + GardenShape.Reach;
    public int MinZ => CenterZ - GardenShape.Reach;
    public int MaxZ => CenterZ + GardenShape.Reach;

    /// <summary>The local frame's (u, v) of world column (<paramref name="x"/>, <paramref name="z"/>).</summary>
    public (int U, int V) ToLocal(int x, int z)
    {
        var dx = x - CenterX;
        var dz = z - CenterZ;
        return (dx * InX + dz * InZ, -dx * InZ + dz * InX);
    }

    /// <summary>The world column of the local (<paramref name="u"/>, <paramref name="v"/>).</summary>
    public (int X, int Z) ToWorld(int u, int v) => (CenterX + u * InX - v * InZ, CenterZ + u * InZ + v * InX);

    /// <summary>The world direction of a local direction (<paramref name="du"/>, <paramref name="dv"/>).</summary>
    public (int X, int Z) DirectionToWorld(int du, int dv) => (du * InX - dv * InZ, du * InZ + dv * InX);

    /// <summary>The world yaw (radians, 0 along -z) of a yaw in the garden's own frame, where 0 is along -v.</summary>
    public float YawToWorld(float yaw) => StatueBody.Wrap(yaw + MathF.Atan2(-InZ, InX));

    /// <summary>The column on the path just outside the mouth: where the map marks the garden.</summary>
    public (int X, int Z) Mouth => ToWorld(GardenMouth.FaceU - 2, 0);

    /// <summary>Whether a world cell lies in the garden's own volume, the one its lock covers: its hill and the ground
    /// under it down past the boss's floor.</summary>
    public bool Holds(int x, int y, int z)
    {
        if (y < BaseY - GardenConfig.BossFloorDrop - GardenConfig.ShellBlocks || y > BaseY + GardenConfig.HillMaxRows) return false;
        var dx = x - CenterX;
        var dz = z - CenterZ;
        return dx * dx + dz * dz <= GardenShape.VolumeRadius * GardenShape.VolumeRadius;
    }

    /// <summary>The space of the dungeon whose open inside holds the world cell, or null.</summary>
    public GardenSpace? SpaceAt(int x, int y, int z)
    {
        if (!Holds(x, y, z)) return null;
        var (u, v) = ToLocal(x, z);
        foreach (var space in Layout.SpaceArray)
            if (space.Holds(u, y, v)) return space;
        return null;
    }

    /// <summary>The index of the space whose open inside holds the world cell, or of the room whose nook does; null elsewhere.</summary>
    internal int? RoomAt(int x, int y, int z)
    {
        if (SpaceAt(x, y, z) is { } space) return space.Index;
        if (!Holds(x, y, z)) return null;
        var (u, v) = ToLocal(x, z);
        foreach (var nook in Layout.NookArray)
            if (nook.Holds(u, y, v)) return nook.Room;
        return null;
    }

    /// <summary>Whether the world cell is inside the dungeon: in one of its spaces or in the walls and doorways round
    /// them.</summary>
    public bool IsIndoors(int x, int y, int z)
    {
        if (!Holds(x, y, z)) return false;
        var (u, v) = ToLocal(x, z);
        foreach (var space in Layout.SpaceArray)
            if (space.ShellHolds(u, y, v)) return true;
        foreach (var pit in Furniture.PitArray)
            if (pit.ShellHolds(u, y, v)) return true;
        return false;
    }

    /// <summary>Whether the garden refuses building in the world cell until it is conquered: in a room, the boss hall, the
    /// treasury, a nook, the hole into one, a puzzle's pit and the floor over it, a gate's cells or a fight room's doorway,
    /// which its vines fill. The hubs, the halls, the stairs and the hill outside allow it.</summary>
    public bool RefusesBuilding(int x, int y, int z)
    {
        if (!Holds(x, y, z)) return false;
        var (u, v) = ToLocal(x, z);
        foreach (var link in Layout.LinkArray)
            if (link.IsGateCell(u, y, v) || IsFightDoorway(link, u, y, v)) return true;
        foreach (var space in Layout.SpaceArray)
            if (space.RefusesBuilding && space.Holds(u, y, v)) return true;
        foreach (var nook in Layout.NookArray)
            if (nook.Holds(u, y, v) || nook.IsPatch(u, y, v)) return true;
        foreach (var pit in Furniture.PitArray)
            if (pit.HoldsOrCovers(u, y, v)) return true;
        return false;
    }

    private bool IsFightDoorway(GardenLink link, int u, int y, int v) =>
        Layout.SpaceArray[link.B].Purpose == GardenRoomPurpose.Fight && y > link.FloorY
        && y <= link.FloorY + GardenConfig.GateRows && link.TryLocate(u, v, out _, out _);
}
