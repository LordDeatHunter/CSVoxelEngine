using System;
using System.Numerics;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Entities.Milking;

namespace VoxelEngine.Content;

/// <summary>
/// Parses an entity file's <c>milk</c> block (<see cref="MilkSpec"/>), refusing the entity, by its path, over a liquid that
/// is no cold molten material (those load before entities), an amount or a time that is not above 0, or an udder that is
/// not three numbers.
/// </summary>
internal static class MilkParser
{
    /// <summary>The model units of one block, in which <c>udder</c> is authored.</summary>
    private const float ModelUnitsPerBlock = 16f;

    public static MilkSpec? Parse(EntityDefinition.MilkDefinition? milk, string path)
    {
        if (milk == null) return null;
        if (ContentRegistry.MoltenMaterialByName(milk.Liquid ?? "") is not { Hot: false } liquid)
            throw new InvalidOperationException($"Entity '{path}' has milk.liquid '{milk.Liquid}', which is no cold molten material.");
        var capacity = milk.CapacityMl ?? 0;
        var refill = milk.RefillSeconds ?? 0f;
        var flow = milk.FlowMlPerSecond ?? 0f;
        if (capacity <= 0 || !(refill > 0f) || !(flow > 0f))
            throw new InvalidOperationException(
                $"Entity '{path}' has a milk block without a capacityMl, a refillSeconds and a flowMlPerSecond above 0.");
        if (milk.Udder is not { Length: 3 } udder)
            throw new InvalidOperationException($"Entity '{path}' has a milk.udder that is not three numbers.");
        return new MilkSpec(liquid.Id, capacity, capacity / refill, flow,
            new Vector3(udder[0], udder[1], udder[2]) / ModelUnitsPerBlock);
    }
}
