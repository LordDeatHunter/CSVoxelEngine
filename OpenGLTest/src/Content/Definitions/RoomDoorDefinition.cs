namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of one door of a room template (<see cref="StructureDefinition.Doors"/>).</summary>
public sealed class RoomDoorDefinition
{
    /// <summary><c>north</c>, <c>south</c>, <c>west</c> or <c>east</c>: the wall it opens.</summary>
    public string? Side { get; set; }

    /// <summary>Cells along the wall from its west (north and south walls) or north (west and east walls) end; never 0 or
    /// the last cell, which are corners.</summary>
    public int Offset { get; set; }
}
