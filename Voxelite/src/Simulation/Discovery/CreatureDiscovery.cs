using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Discovery;

/// <summary>
/// A creature enters a player's Field Guide the first time that player hits it, by hand, by a spell or by something they
/// threw or shot, whether or not the blow hurt it (<see cref="PlayerHealth.Struck"/>), or studies its kind with the Codex
/// Arcana (<see cref="ScanDiscovery"/>). The authoritative side notes it in the player's own
/// <see cref="Inventory.Creatures"/>, and a server resends the snapshot that carries it.
/// </summary>
internal static class CreatureDiscovery
{
    /// <summary>Whether a kind is a creature the guide lists: neither ambience nobody can hit nor a thing set up by a player.</summary>
    internal static bool Counts(EntityType type) => !type.Ambient && !type.Fixture;

    /// <summary>Notes a mob its owner hit; whether that kind is new to them.</summary>
    internal static bool Note(Inventory inventory, Mob mob) => Note(inventory, mob.Type);

    /// <summary>Notes a kind its owner met; whether it is new to them.</summary>
    internal static bool Note(Inventory inventory, EntityType type) => Counts(type) && inventory.Creatures.Add(type.Name);

    /// <summary>Notes a hit by something a player threw or shot, for whoever threw it; nothing on a client, whose throws
    /// are copies.</summary>
    internal static void NoteThrow(World world, ThrownProjectile projectile, Mob mob)
    {
        if (world.IsClientMode) return;
        if (!world.IsServerMode)
        {
            world.LocalPlayer.NoteStruck(mob);
            return;
        }
        foreach (var connected in world.ServerPlayers)
            if (connected.Id == projectile.ThrowerId) connected.Status.NoteStruck(mob);
    }
}
