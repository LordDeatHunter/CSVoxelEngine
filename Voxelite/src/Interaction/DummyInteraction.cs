using System;
using VoxelEngine.Content;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Interaction;

/// <summary>
/// A sneaking right-click on a training dummy takes it down and gives it back as an item (dropped at its foot when the
/// pack is full; in creative it just goes). Anybody may. Singleplayer and the server do it; a client only claims the
/// click, and the server's replay of the <see cref="Networking.NetIntentKind.Use"/> it raises decides. Main thread.
/// </summary>
internal sealed class DummyInteraction(World world, bool clientMode)
{
    /// <summary>Whether the newest <see cref="TryTake"/> claimed its click: the hold then does nothing more, so it never
    /// goes on to whatever stood behind the dummy.</summary>
    internal bool Taken { get; private set; }

    /// <summary>Runs the click of <paramref name="player"/>; true when it was a sneaking one on a dummy.</summary>
    internal bool TryTake(PlayerContext player, float maxDistance)
    {
        Taken = false;
        if (!player.IsSneaking || world.Dummies.All.Count == 0) return false;
        var range = MathF.Min(maxDistance, DummyConfig.TakeReachBlocks);
        if (EntityLookLabel.Pick(world.Mobs, player.Eye, player.ViewDirection, range, world.GetChunkManager()) is not TrainingDummy dummy)
            return false;
        Taken = true;
        if (clientMode) return true;

        world.Dummies.Remove(dummy);
        world.Director.RefreshMobs();
        world.Sounds.PlayAt("break_wood", dummy.Position);
        if (player.IsCreative) return true;
        var item = ContentRegistry.RequireItem(TrainingDummy.EntityName).Id;
        if (!player.Inventory.Add(item)) world.DropSpawner.SpawnAt(item, dummy.Position);
        return true;
    }
}
