using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Content.Dungeons;

/// <summary>
/// One compiled dungeon kind (<c>data/dungeons/&lt;name&gt;.json</c>): a room set laid out underground by
/// <c>RoomLayoutBuilder</c>, its <see cref="Heart"/> room first at the bottom floor's center, under <see cref="MinCover"/>
/// to <see cref="MaxCover"/> rows of ground, reached from the surface by its <see cref="Access"/> (a rope shaft or a
/// tunnel to a slope) into the entry room, the top floor's room farthest from the heart. <see cref="Index"/> is its place
/// in <see cref="DungeonRegistry.All"/> and <see cref="Salt"/> a stable hash of its name, so two kinds never roll the same
/// cells alike. A kind naming a <see cref="MapIcon"/> is marked on a player's map, labeled <see cref="MapLabel"/>, once they
/// come near one (<c>DungeonDiscovery</c>); one with a <see cref="Banner"/> has a strip on the HUD of the players in it.
/// Immutable.
/// </summary>
public sealed record DungeonSpec(
    string Name,
    int Index,
    string Set,
    StructureTemplate? Heart,
    int CellShift,
    float Chance,
    int Salt,
    Biome[]? Biomes,
    int MinFloors,
    int MaxFloors,
    int[] MaxRooms,
    int MaxExtent,
    int MinCover,
    int MaxCover,
    DungeonAccess Access,
    string? MapIcon = null,
    string? MapLabel = null,
    DungeonBanner? Banner = null)
{
    /// <summary>The farthest any of its cells lies from the cell-hashed center column, with a column of slack: the layout's
    /// extent plus what its access reaches past it (the entrance's half, or the tunnel).</summary>
    public int Reach => MaxExtent + Access.Reach + 1;

    /// <summary>Whether it may lie under <paramref name="biome"/>.</summary>
    public bool Allows(Biome biome) => Biomes == null || System.Array.IndexOf(Biomes, biome) >= 0;
}
