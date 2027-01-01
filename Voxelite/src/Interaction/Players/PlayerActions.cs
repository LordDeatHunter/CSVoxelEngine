using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Player;
using VoxelEngine.Player.Swimming;

namespace VoxelEngine.Interaction.Players;

/// <summary>
/// The block actions of any player, the local one or one whose intent a server replays: aim, break, reap, place and swim through
/// lily pads, each with the discovery and quest credit it earns. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class PlayerActions(World world, ChunkManager chunks)
{
    private readonly List<(int X, int Y, int Z)> _padCells = [];

    /// <summary>
    /// The cell <paramref name="player"/> aims at within <see cref="World.InteractionReach"/> and the face
    /// the aim entered it through: what a server checks a client's claimed target against, so an
    /// intent can only touch a cell the player's own eye reaches and sees.
    /// </summary>
    public bool RaycastFor(PlayerContext player, bool includeFluids, out Vector3 hit, out Vector3 normal) =>
        player.Raycast(World.InteractionReach, chunks, out hit, out normal, includeFluids);

    /// <summary>Breaks the block in <paramref name="cell"/> for <paramref name="player"/> with every
    /// consequence a local break has (see <see cref="BlockEditor.BreakBlockFor"/>); the
    /// dedicated server's entry point. A finished mine also discovers the block for the player (<see cref="UI.InventoryPanel.Inventory.MarkKnown"/>),
    /// and a server resends the snapshot that carries it. <paramref name="predicted"/> is false for a break the
    /// player's own client did not show (a blade swing's cut), whose sound is then sent to them as well.</summary>
    public bool BreakBlockFor(PlayerContext player, Vector3 cell, bool predicted = true)
    {
        var id = world.Edits.BlockIdAt(cell);
        if (!world.Edits.BreakBlockFor(player, cell, predicted)) return false;
        if (player.Inventory.MarkKnown(id)) world.Accounts.FlagInventoryChanged(player);
        player.Quests?.OnBroke(id);
        return true;
    }

    /// <summary>
    /// The harvest of <paramref name="player"/>'s finished scythe swing round <paramref name="center"/>
    /// (<see cref="ScytheSweep"/>): every block of the held item's sweep tag within its radius breaks through the full
    /// break path and counts for the player's quests, the chunks they stood in meshed once for the lot. Nothing on a
    /// client (the server reaps and sends the cells) or without a sweeping item in hand. Returns how many it cut. The
    /// dedicated server's entry point too.
    /// </summary>
    public int ReapFor(PlayerContext player, Vector3 center)
    {
        if (world.IsClientMode || player.Inventory.HeldItem is not { Sweep: { } sweep }) return 0;
        var reaped = 0;
        using (chunks.BatchRemesh())
        {
            foreach (var cell in ScytheSweep.Cells(center, sweep.Radius))
            {
                // A ripe crop or cotton plant is picked, not cut: it stays standing, back at its reset stage
                if (world.Interactions.Harvest.TryHarvestCell(cell))
                {
                    reaped++;
                    continue;
                }
                var id = world.Edits.BlockIdAt(cell);
                if (!ContentRegistry.IsInTag(sweep.Tag, id) || !world.Edits.BreakBlockFor(player, cell, predicted: false)) continue;
                player.Quests?.OnBroke(id);
                reaped++;
            }
        }
        return reaped;
    }

    /// <summary>Places <paramref name="player"/>'s selected block against a face it can see (see
    /// <see cref="BlockPlacer.TryPlaceSelectedBlockAt"/>).</summary>
    public bool TryPlaceSelectedBlockAt(PlayerContext player, Vector3 hitCell, Vector3 hitNormal) =>
        TryPlaceSelectedBlockAt(player, hitCell, hitNormal, out _);

    /// <summary>
    /// <see cref="TryPlaceSelectedBlockAt(PlayerContext, Vector3, Vector3)"/> with the right-click's hand order: the main
    /// hand's block, else the offhand's, the one a client's own click placed with.
    /// <paramref name="offhand"/> says which hand placed.
    /// </summary>
    public bool TryPlaceSelectedBlockAt(PlayerContext player, Vector3 hitCell, Vector3 hitNormal, out bool offhand)
    {
        offhand = false;
        if (world.Placer.TryPlaceSelectedBlockAt(player, hitCell, hitNormal)) return true;
        if (player.Inventory.Offhand.IsEmpty || !player.Inventory.OffhandUsable) return false;
        offhand = true;
        using (player.Inventory.UseHand(offhand: true))
            return world.Placer.TryPlaceSelectedBlockAt(player, hitCell, hitNormal);
    }

    /// <summary>A body of <paramref name="player"/> moved from <paramref name="previousEye"/> to <paramref name="eye"/>:
    /// a swimmer breaks the lily pads it swims through (<see cref="LilyPads.CellsToBreak"/>), each through the usual break
    /// path. Only where the world is authoritative (singleplayer, the server); a client sees the cell edits.</summary>
    internal void BreakSwumPads(PlayerContext player, Vector3 previousEye, Vector3 eye, bool swimming, bool sprinting)
    {
        _padCells.Clear();
        LilyPads.CellsToBreak(chunks, previousEye, eye, swimming, sprinting, _padCells);
        foreach (var (x, y, z) in _padCells)
            world.Edits.RemoveBlock(new Vector3(x, y, z), player, predicted: false);
    }
}
