using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation;

namespace VoxelEngine.Interaction.Upgrades;

/// <summary>
/// Building a structure from its source blocks and fitting the found parts the furnaces need
/// (<see cref="StationFitting"/>). A right-click on a hand-built cube of a structure's source block presses it into that
/// structure, opening toward the player: a bare hand for one that needs no part (2x2x2 mud bricks into a mud brick
/// kiln), and the part itself for one that does (3x3x3 alloy bricks and an alloy crucible into an alloy furnace,
/// bloomery bricks and a master's tuyere into a bloomery), which is spent into it and comes back when the structure is
/// broken. A bare hand on a finished shell that still lacks its part shows the part's hint instead. A smeltery's
/// carburizer takes its own part the same way (the sealed retort, a right-click with it on the furnace) and asks for it
/// when an iron bloom is offered without it. Owned by <see cref="BlockInteractions"/>; singleplayer, a client's
/// prediction and the server's replay run it alike, and only the clicker's own screen shows a hint.
/// </summary>
internal sealed class StationFittingInteraction(World world, ChunkManager chunks, KilnManager kilns,
    Func<BlockEditor> edits)
{
    /// <summary>
    /// A right-click that builds a structure: every multiblock anchor is tried in id order with its own source block and
    /// size, and the first whose volume the aimed cell belongs to and whose part (or none, for a bare hand) is in hand is
    /// converted, the part spent (creative spends nothing). A bare hand on a finished shell whose structure needs a part
    /// claims the click and shows that part's hint. False otherwise.
    /// </summary>
    internal bool TryBuild(float maxDistance, PlayerContext player)
    {
        var held = player.Inventory.HeldItem;
        if (!player.Raycast(maxDistance, chunks, out var hit, out var normal)) return false;
        var cell = new Vector3((int)hit.X, (int)hit.Y, (int)hit.Z);
        StationFitting? missing = null;
        foreach (var type in BlockType.ById)
        {
            if (type is not { Renderer: BlockRenderer.Multiblock }) continue;
            var fitting = type.MultiblockFitting;
            if (held?.Id != fitting?.ItemId)
            {
                // The shell stands but its part is not in the hand: an empty hand is told where to find it
                if (held == null && fitting != null && missing == null && IsShell(type, cell, normal, player))
                    missing = fitting;
                continue;
            }
            if (!edits().TryConvertMultiblock(cell, normal, type.MultiblockSourceId, type.Id, player.ViewDirection)) continue;
            if (held != null)
            {
                SoundInsert(held, cell, player);
                if (!player.IsCreative)
                    BlockInteractions.SpendStationInput(player.Inventory);
            }
            // The bricks lock into one structure: heard by everyone near, the builder's own client having played it
            world.Sounds.PlayAt(SfxLibrary.MultiblockFormGroup, cell + new Vector3(0.5f), player.PlayerId);
            player.Quests?.OnBuilt(type.Id);
            return true;
        }
        if (missing == null) return false;
        Hint(player, missing.Hint);
        return true;
    }

    /// <summary>
    /// A right-click on the smeltery at <paramref name="anchor"/> with <paramref name="held"/> that concerns its
    /// carburizer's part: the part fits it (spent; one already fitted is refused and said so), and an input the
    /// carburizer takes while the part is missing is refused with its hint. False for anything else, so the kiln's own
    /// handling goes on (coke still feeds the hearth without a retort).
    /// </summary>
    internal bool TryFitCarburizer(Vector3 anchor, Item held, PlayerContext player)
    {
        var at = ((int)anchor.X, (int)anchor.Y, (int)anchor.Z);
        if (kilns.StateAt(at.Item1, at.Item2, at.Item3) is not { Profile.Carburize: { Fitting: { } fitting } profile } state)
            return false;
        if (held.Id == fitting.ItemId)
        {
            if (!kilns.TryFitCarburizer(anchor, held.Id))
            {
                Hint(player, $"This {BlockType.ById[state.AnchorId]?.DisplayName} already has {held.Name}");
                return true;
            }
            SoundInsert(held, anchor, player);
            if (!player.IsCreative)
                BlockInteractions.SpendStationInput(player.Inventory);
            return true;
        }
        if (state.Carburizer.Fitted || held.Id != profile.InputId) return false;
        Hint(player, fitting.Hint);
        return true;
    }

    // Whether the aimed cell belongs to a finished shell of the structure's source block
    private bool IsShell(BlockType type, Vector3 cell, Vector3 normal, PlayerContext player) =>
        MultiblockPlacement.TryFindVolume(chunks.GetBlockGlobal, type.MultiblockSourceId, type.MultiblockSize, cell,
            normal, player.ViewDirection, out _, out _);

    // Only the player's own screen hears of it: a server replaying the click has no one to tell
    private void Hint(PlayerContext player, string text)
    {
        if (player.Camera != null)
            world.Toast.Show(text);
    }

    // The part sounds going in like an item put into a station, for everyone near but the player whose own client
    // already played it
    private void SoundInsert(Item item, Vector3 cell, PlayerContext player) =>
        world.Sounds.PlayAt(item.InsertSfx, cell + new Vector3(0.5f), player.PlayerId);
}
