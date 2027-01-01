using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction;

/// <summary>
/// The smeltery's clicks (the alloy furnace, its own vessel, <see cref="Content.Stations.KilnProfile.IsVessel"/>): an
/// empty hand (or a block in hand) on it claims the click for its metal list (<see cref="RightClickOutcome.MetalList"/>, where a pick says
/// which metal its faucets pour), and a right-click on a faucet set against it starts or stops pouring that metal into
/// the cast mold under the faucet (<see cref="CastingManager.TryStartFaucetPour"/>). Charging, fuel and lighting are
/// the kiln's own clicks (<see cref="BlockInteractions.TryKilnInteract"/>). Owned by <see cref="BlockInteractions"/>;
/// main thread only.
/// </summary>
internal sealed class SmelteryInteractions(World world, ChunkManager chunks, KilnManager kilns, CastingManager casting)
{
    /// <summary>Right-click with an empty hand or a block in hand on any cell of a smeltery: claims it for the metal list, its
    /// <paramref name="cell"/> the clicked cell (the list and the server's pick resolve the anchor from it).</summary>
    internal bool TryOpenMetalList(float maxDistance, PlayerContext player, out Vector3 cell)
    {
        cell = default;
        if (!HandOpensMetalList(player.Inventory) || !player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        cell = new Vector3((int)hit.X, (int)hit.Y, (int)hit.Z);
        return SmelteryAt(cell, out _);
    }

    /// <summary>Whether what <paramref name="inventory"/> holds works a smeltery's metal list: an empty hand or a block,
    /// which never places against the smeltery (<see cref="BlockActivation"/>). The list opens, stays open and takes a
    /// pick (a client's and the server's alike) only while this holds.</summary>
    internal static bool HandOpensMetalList(Inventory inventory) => inventory.HeldItem is null or BlockItem;

    /// <summary>Picks the metal the smeltery holding <paramref name="cell"/> pours (<see cref="KilnManager.Select"/>):
    /// the local list's pick, a client's prediction and a server's replay alike.</summary>
    internal bool Select(Vector3 cell, byte materialId) =>
        SmelteryAt(cell, out var anchor) && kilns.Select(anchor, materialId);

    /// <summary>Whether <paramref name="cell"/> is part of a smeltery; <paramref name="anchor"/> is its anchor, which is
    /// then tracked.</summary>
    internal bool SmelteryAt(Vector3 cell, out Vector3 anchor)
    {
        anchor = default;
        if (!Multiblock.TryResolveAnchor(chunks, (int)cell.X, (int)cell.Y, (int)cell.Z, out var resolved, out var facing,
                out var type) || type.Kiln is not { IsVessel: true })
            return false;
        kilns.Ensure(resolved, facing, type.Id);
        anchor = resolved;
        return true;
    }

    /// <summary>The smeltery a faucet at <paramref name="faucet"/> is set against: the first of its four side neighbors
    /// that is part of one.</summary>
    internal bool FurnaceOfFaucet(Vector3 faucet, out Vector3 anchor)
    {
        foreach (var (dx, dz) in Sides)
            if (SmelteryAt(faucet + new Vector3(dx, 0, dz), out anchor))
                return true;
        anchor = default;
        return false;
    }

    private static readonly (int Dx, int Dz)[] Sides = [(0, -1), (0, 1), (-1, 0), (1, 0)];

    /// <summary>
    /// Right-click on a faucet: when it is set against a smeltery and a cast mold stands under it, a faucet already
    /// pouring there stops, and otherwise it starts pouring the smeltery's metal (<see cref="KilnManager.PourMaterial"/>)
    /// into the mold. A vessel in hand that takes the metal is filled instead (<see cref="MetalLadle"/>); anything else in hand never matters (a crouched click with a block in hand places it before this is asked). A client claims
    /// the click and leaves the pour to its server.
    /// </summary>
    internal bool TryFaucet(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        var cell = new Vector3((int)hit.X, (int)hit.Y, (int)hit.Z);
        if (!chunks.TryGetCell((int)cell.X, (int)cell.Y, (int)cell.Z, out var id, out _) || BlockType.ById[id] is not { IsFaucet: true })
            return false;
        var fed = FurnaceOfFaucet(cell, out var anchor);
        if (fed && world.Interactions.Ladle.TryAtFaucet(anchor, player)) return true;
        if (world.IsClientMode) return true;

        var mold = cell - Vector3.UnitY;
        if (!fed
            || !chunks.TryGetCell((int)mold.X, (int)mold.Y, (int)mold.Z, out var moldId, out _)
            || !ContentRegistry.IsCastMold(moldId))
            return true;
        if (casting.StopFaucetPour(mold)) return true;
        if (kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z) is { } state)
            casting.TryStartFaucetPour(mold, moldId, anchor, KilnManager.PourMaterial(state));
        return true;
    }
}
