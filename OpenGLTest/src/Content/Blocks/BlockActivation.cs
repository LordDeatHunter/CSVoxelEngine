using VoxelEngine.Content.Stations;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// Whether a block does something of its own on a right-click, read from what its definition declares (a chest, a
/// waystone, a spell table, a door or trapdoor, a work station, a tanning vat, a drying rack, a kiln, bloomery or machine structure, a
/// crank, clutch or machine, a crucible stand, a faucet, a quern, a spinning wheel, a loom, an ingot pile, a cast mold, a lantern, a bell, a workbench, a
/// building site). The
/// right-click chain (<see cref="Interaction.RightClickAction"/>) never places a held block against such a block: its
/// own interaction takes the click (or spends it when it refuses), and only a crouched click places against it. A dynamo has nothing
/// to click, so a wire connector goes straight onto it.
/// </summary>
public static class BlockActivation
{
    /// <summary>Whether block <paramref name="id"/> has a right-click activation (see the class summary).</summary>
    public static bool HasRightClickActivation(ushort id)
    {
        if (BlockType.ById[id] is not { } type) return false;
        return type.Chest != null || type.Waystone || type.SpellBuilder || type.Openable
               || type.WorkStation != null || type.Tanning != null || type.Drying != null || type.Kiln != null || type.Bloomery != null
               || type.HandStation != null
               || type.Renderer is BlockRenderer.Multiblock or BlockRenderer.MultiblockPart or BlockRenderer.IngotPile or BlockRenderer.BuildingSite
               || type.Power is { Kind: PowerKind.Crank or PowerKind.Clutch } or { Machine: not (MachineKind.None or MachineKind.Dynamo) }
               || type.CrucibleStand || type.IsFaucet || type.Lantern || type.IsBell || ArcanaWorkProfile.Of(id) != null
               || ContentRegistry.IsCastMold(id) || ContentRegistry.IsCraftingStation(id);
    }
}
