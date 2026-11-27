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
    Outpost
}
