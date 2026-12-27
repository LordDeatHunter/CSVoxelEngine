using System;
using VoxelEngine.Content;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.Player;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Interaction;

/// <summary>
/// A right-click with a knife in hand on a woolly <see cref="CloudSheep"/> shears it: the wool falls beside it and
/// the fleece grows back. Any knife or dagger will do (the <see cref="KnifeTag"/> tag, the tool of
/// the fleshing beam); a bare sheep leaves the click to whatever else would take it. Singleplayer and the server do it; a
/// client only claims the click, and the server's replay of the <see cref="Networking.NetIntentKind.Use"/> it raises
/// decides. Main thread.
/// </summary>
internal sealed class ShearInteraction(World world, bool clientMode)
{
    /// <summary>The tag of the items that shear.</summary>
    public const string KnifeTag = "knife";

    /// <summary>Whether the newest <see cref="TryShear"/> claimed its click: the hold then does nothing more.</summary>
    internal bool Claimed { get; private set; }

    /// <summary>Runs the click of <paramref name="player"/>; true when it was one with a knife on a woolly sheep.</summary>
    internal bool TryShear(PlayerContext player, float maxDistance)
    {
        Claimed = false;
        if (player.Inventory.HeldItem is not { } knife || !ContentRegistry.IsInTag(KnifeTag, knife.Id)) return false;
        var range = MathF.Min(maxDistance, CloudSheepConfig.ShearReachBlocks);
        if (EntityLookLabel.Pick(world.Mobs, player.Eye, player.ViewDirection, range, world.GetChunkManager())
            is not CloudSheep { IsWoolly: true } sheep) return false;
        Claimed = true;
        if (clientMode) return true;

        if (!sheep.TryShear()) return true;
        var wool = Random.Shared.Next(CloudSheepConfig.WoolMin, CloudSheepConfig.WoolMax + 1);
        world.DropSpawner.SpawnAt(ContentRegistry.RequireItem(CloudSheep.WoolItem).Id, sheep.Position, count: wool);
        world.Sounds.PlayAt("equip", sheep.Position);
        return true;
    }
}
