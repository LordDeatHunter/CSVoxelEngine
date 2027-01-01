using VoxelEngine.Audio;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// What a right-click on a Lost Garden statue does: lays one of the held item into empty hands that are held out, takes it
/// back out of them, or, bare-handed, only touches the stone. Sealed hands neither take nor give, and tools and gear are
/// never given, since a statue holds one plain unit. Any other click passes through to what is in the player's hand. The
/// authoritative world decides; a connected client only claims the click, which its server replays. Owned by
/// <see cref="Interaction.RightClickAction"/>.
/// </summary>
internal sealed class StatueInteraction(World world, bool clientMode)
{
    /// <summary>Whether a click since this was last cleared was a statue's: the local player gets one a press.</summary>
    internal bool Claimed { get; set; }

    /// <summary>Runs the click of <paramref name="player"/>, and tells <see cref="GardenStatues.Used"/>. Returns whether it
    /// belonged to a statue.</summary>
    internal bool TryUse(PlayerContext player, float reach)
    {
        if (!player.Raycast(reach, world.GetChunkManager(), out var hit, out _)) return false;
        var (x, y, z) = hit.BlockCell();
        if (!world.Landmarks.Statues.TryGetAt(x, y, z, out var statue) || statue.CrumbleIn != null) return false;

        var takes = statue.HeldId != 0 && !statue.Sealed;
        var gives = statue is { Spot.Holds: true, HeldId: 0, Sealed: false } && IsGift(player.Inventory);
        if (!takes && !gives && player.Inventory.HeldItem != null) return false;
        Claimed = true;
        if (clientMode) return true;

        ushort given = 0;
        if (takes) Take(player, statue);
        else if (gives) given = Give(player, statue);
        world.Landmarks.Statues.NoteUsed(new StatueUse(statue, player, given));
        return true;
    }

    private static bool IsGift(Inventory inventory) =>
        inventory is { SelectedToolInstance: 0, SelectedCount: > 0 } && !Inventory.IsInstanceKind(inventory.SelectedBlockId);

    private ushort Give(PlayerContext player, GardenStatue statue)
    {
        var item = player.Inventory.SelectedBlockId;
        if (!player.IsCreative) player.Inventory.ConsumeSelected();
        world.Landmarks.Statues.SetHeld(statue, item);
        PlayStone(statue);
        return item;
    }

    private void Take(PlayerContext player, GardenStatue statue)
    {
        var item = statue.HeldId;
        world.Landmarks.Statues.SetHeld(statue, 0);
        if (!player.Inventory.AddToHand(item)) world.DropSpawner.SpawnAt(item, statue.Middle);
        PlayStone(statue);
    }

    // Nobody predicted it, so everybody near hears it from the server, the player included
    private void PlayStone(GardenStatue statue) =>
        world.Sounds.PlayAt(SfxLibrary.StoneGroup, statue.Middle, volume: GardenStatueConfig.GiftVolume);
}
