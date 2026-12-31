using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Tapping;

/// <summary>
/// A right-click with a sap extractor in the main hand (<see cref="ItemUseAction.TapSap"/>): judges the aimed cell
/// (<see cref="TapHoles.Classify"/>), the hole's latex (<see cref="TapManager"/>) and the container in the offhand
/// (<see cref="LiquidVessels.Judge"/>), and either starts a tap or refuses with one warning, in the style of the mount
/// refusal. Singleplayer, a client's prediction and the server's replay run the same judgment; only the authoritative
/// world starts the tap, and only the player at the screen sees the warning. Owned by
/// <see cref="Interaction.RightClickAction"/>.
/// </summary>
internal sealed class TapInteraction(World world, bool clientMode)
{
    /// <summary>The hole the newest started tap aims at, for the local player's held click and pose.</summary>
    internal (int X, int Y, int Z, int Face)? LastHole { get; private set; }

    /// <summary>Runs the click for <paramref name="player"/>; <see cref="TapClick.None"/> leaves it to the rest of the
    /// chain.</summary>
    internal TapClick TryUse(PlayerContext player, float reach)
    {
        LastHole = null;
        var inventory = player.Inventory;
        if (inventory.OffhandActive || inventory.MainHandItem?.UseAction != ItemUseAction.TapSap) return TapClick.None;
        var chunks = world.GetChunkManager();
        if (!player.Raycast(reach, chunks, out var hit, out var normal)) return TapClick.None;
        var (x, y, z) = hit.BlockCell();
        var face = TapHoles.FaceOfNormal(normal);
        var refusal = Judge(player, x, y, z, face);
        if (refusal != null)
        {
            if (player.Camera != null) world.Hud.Toast.Show(refusal);
            return TapClick.Refused;
        }

        LastHole = (x, y, z, face);
        if (!clientMode) world.Stations.Taps.Start(player, (x, y, z), face, player.Camera == null ? player : null);
        world.Sounds.PlayAt(Audio.SfxLibrary.PlopGroup, TapHoles.HolePoint(x, y, z, face,
            chunks.GetStateGlobal(x, y, z)), player.PlayerId);
        return TapClick.Started;
    }

    /// <summary>The warning a tap of face <paramref name="face"/> of the cell at (x, y, z) by <paramref name="player"/>
    /// gets, or null when it may start.</summary>
    internal string? Judge(PlayerContext player, int x, int y, int z, int face)
    {
        var chunks = world.GetChunkManager();
        switch (TapHoles.Classify(chunks, x, y, z, face))
        {
            case TapSpot.TooYoung:
                return TapText.TooYoung;
            case TapSpot.NotAHole:
                return TapText.NotAHole;
        }

        var hole = BlockType.ById[chunks.GetBlockGlobal(x, y, z)]!.TapHole!;
        if (world.Stations.Taps.IsDry(x, y, z, hole)) return TapText.Dry;
        var inventory = player.Inventory;
        var container = inventory.OffhandUsable ? inventory.OffhandItem : null;
        var stack = container != null && inventory.OffhandToolInstance > 0
            ? inventory.GetToolStack(inventory.OffhandToolInstance)
            : null;
        // A container holds its liquid on its own instance; a pooled stack of anything is no container
        if (stack == null) container = null;
        return LiquidVessels.Judge(container, stack, hole.MaterialId, out _, out var held) switch
        {
            VesselVerdict.Takes => null,
            VesselVerdict.HoldsOther => TapText.HoldsOther(container!.Name, held),
            VesselVerdict.Full => TapText.Full(container!.Name),
            _ => TapText.NoContainer,
        };
    }
}
