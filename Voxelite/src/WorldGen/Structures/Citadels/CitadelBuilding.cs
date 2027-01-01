using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Structures.Citadels;

/// <summary>One building of a sky citadel: its template stood unturned, centered on column (<see cref="X"/>, <see cref="Z"/>),
/// its layer 0 at world <see cref="OriginY"/> (its ground layer on the island's top).</summary>
public readonly record struct CitadelBuilding(StructureTemplate Template, int X, int OriginY, int Z)
{
    /// <summary>The world row a body walks at inside it: its ground layer.</summary>
    public int FloorY => OriginY + Template.GroundLayer;
}
