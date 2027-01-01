using System;
using System.Numerics;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Content.Fossils;

/// <summary>Reads a multiblock anchor's <c>pedestal</c> object into its <see cref="PedestalProfile"/>. The block of its space
/// is linked once every block is loaded.</summary>
internal static class PedestalParser
{
    /// <summary>Null for a block that is no pedestal. Throws naming the file for a pedestal that is no multiblock or whose
    /// space cannot hold what is written into it.</summary>
    internal static PedestalProfile? Parse(BlockDefinition.PedestalDefinition? definition, MultiblockPlan? plan, string path)
    {
        if (definition == null) return null;
        if (plan == null)
            throw new InvalidOperationException($"Block '{path}' declares a pedestal without renderer \"multiblock\".");
        if (definition.SaveId is 0 or > PedestalProfile.LastSaveId)
            throw new InvalidOperationException($"Block '{path}' has pedestal.saveId {definition.SaveId}; it must be 1..{PedestalProfile.LastSaveId}.");
        if (definition is not { From: { Length: 3 } from, To: { Length: 3 } to, Plate: { Length: 3 } plate, PlateSize: { Length: 2 } plateSize })
            throw new InvalidOperationException($"Block '{path}' needs pedestal.from, to and plate of three numbers and plateSize of two.");
        var size = new VolumeSize(to[0] - from[0], to[1] - from[1], to[2] - from[2]);
        if (size.X < PedestalProfile.DataCells || size.Y < 1 || size.Z < 1 || from[1] < plan.Size.Y)
            throw new InvalidOperationException(
                $"Block '{path}' has a pedestal space of {size} cells from height {from[1]}; it starts over the plinth and is at least {PedestalProfile.DataCells} cells long.");
        return new PedestalProfile(definition.SaveId, new Vector3(from[0], from[1], from[2]), size,
            new Vector3(plate[0], plate[1], plate[2]), new Vector2(plateSize[0], plateSize[1]));
    }
}
