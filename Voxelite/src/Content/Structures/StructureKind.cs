namespace VoxelEngine.Content.Structures;

/// <summary>What a template stands for: which placement stamps it.</summary>
public enum StructureKind
{
    Surface,
    Underground,
    Hell,
    Sky,

    /// <summary>Dresses one floor room of a battle tower (BT-2); never a ruin.</summary>
    TowerFloor,

    /// <summary>Dresses a battle tower's roof around the altar cell (BT-2); never a ruin.</summary>
    TowerAltar,

    /// <summary>One room of a room set (<see cref="RoomSpec"/>), joined to others through its doors by a room layout; never
    /// a ruin.</summary>
    Room,

    /// <summary>A hut of an abandoned cave outpost, stood on its hall's floor (<c>OutpostSites</c>); never a ruin.</summary>
    Outpost,

    /// <summary>The surface building over a dungeon's shaft (<c>DungeonSpec.Entrance</c>), its rope hanging from the first
    /// solid cell over its center column; never a ruin.</summary>
    Entrance,

    /// <summary>A sky citadel's keep or tower (<c>SkyCitadels</c>), stood unturned on its island's top, a door in the middle of
    /// every wall for its bridges; never a ruin.</summary>
    Citadel,

    /// <summary>A building of the vanished sky people (<c>SkyHomes</c>), its way in on the south side; never a ruin.</summary>
    SkyHome,

    /// <summary>A paper wasp nest (<c>WaspNestPlacement</c>), hung by its top layer, its opening on the north side; never a
    /// ruin.</summary>
    Nest
}
