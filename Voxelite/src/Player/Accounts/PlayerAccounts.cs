using VoxelEngine.Quests;
using VoxelEngine.UI.InventoryPanel;


namespace VoxelEngine.Player.Accounts;

/// <summary>
/// Which player an inventory, a status pool or a context belongs to, for what the simulation owes them: quest credit, toasts
/// and a resent inventory snapshot. The local player in singleplayer, a connected one on a server. Owned by
/// <see cref="World"/>; main thread only.
/// </summary>
internal sealed class PlayerAccounts(World world, PlayerHealth health)
{
    /// <summary>The quest log a blow from <paramref name="striker"/> credits: the local player's in singleplayer,
    /// the connected player's whose pool it is on a server, none on a client (its mobs are mirrors).</summary>
    internal QuestLog? QuestsOf(PlayerHealth? striker)
    {
        if (striker == null || world.IsClientMode) return null;
        if (!world.IsServerMode) return striker == health ? world.LocalPlayer.Quests : null;
        foreach (var connected in world.ServerPlayers)
            if (connected.Status == striker) return connected.Quests;
        return null;
    }

    /// <summary>The quest log of the player who owns <paramref name="inventory"/>, null once they left.</summary>
    internal QuestLog? QuestsOf(Inventory inventory)
    {
        if (!world.IsServerMode) return ReferenceEquals(inventory, world.Inventory) ? world.LocalPlayer.Quests : null;
        foreach (var connected in world.ServerPlayers)
            if (ReferenceEquals(connected.Inventory, inventory)) return connected.Quests;
        return null;
    }

    /// <summary>A server resends <paramref name="player"/>'s inventory snapshot, whose discovered list changed.</summary>
    internal void FlagInventoryChanged(PlayerContext player)
    {
        if (!world.IsServerMode) return;
        foreach (var connected in world.ServerPlayers)
            if (connected.Context == player)
                connected.InventoryChanged = true;
    }

    /// <summary>Toasts <paramref name="text"/> to the player who owns <paramref name="inventory"/>: the local one, or a
    /// connected one through the toasts its server sends (<see cref="Networking.ServerSide.ServerPlayer.Toasts"/>).</summary>
    internal void ToastFor(Inventory inventory, string text)
    {
        foreach (var connected in world.ServerPlayers)
            if (ReferenceEquals(connected.Inventory, inventory))
            {
                connected.Toasts.Enqueue(text);
                return;
            }
        world.Hud.Toast.Show(text);
    }
}
