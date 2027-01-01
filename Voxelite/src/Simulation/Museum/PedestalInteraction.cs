using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Fossils;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Museum;

/// <summary>
/// What a right-click on a museum pedestal, or into the space over it, does: a fossil part in hand goes in its place, and a
/// crouched click takes every bone out. Any other click passes through to what is in the player's hand. The authoritative
/// world decides, so a part set by two players at once goes in once and the other keeps theirs; a connected client only
/// claims the click, which its server replays. Owned by <see cref="Interaction.RightClickAction"/>.
/// </summary>
internal sealed class PedestalInteraction(World world, bool clientMode)
{
    /// <summary>Runs the click of <paramref name="player"/>. Returns whether it was a pedestal's.</summary>
    internal bool TryUse(PlayerContext player, float reach)
    {
        var held = player.Inventory.HeldItem?.Id ?? 0;
        var skeleton = FossilRegistry.OfPart(held);
        if (skeleton == null && !player.IsSneaking) return false;
        if (!TryAim(player, reach, out var pedestal)) return false;
        if (player.IsSneaking)
        {
            // Never sets one, so a second click on the pedestal just emptied does not put the part in hand back
            if (!clientMode && pedestal.Skeleton != null) TakeOut(player, pedestal);
            return pedestal.Skeleton != null || skeleton != null;
        }
        if (skeleton == null) return false;

        if (pedestal.RefusalOf(held) is { } refusal)
        {
            // Only the player's own screen hears of it: a server replaying the click has no one to tell
            if (player.Camera != null) world.Hud.Toast.Show(refusal);
            return true;
        }
        if (clientMode || !world.Stations.Pedestals.TrySet(pedestal, held)) return true;
        if (!player.IsCreative) player.Inventory.ConsumeSelected();
        PlayAt(pedestal, BlockSounds.InsertWoodGroup, MuseumConfig.KnockVolume);
        // The last part: nothing but this click completes one, so loading or emptying a pedestal plays nothing
        if ((pedestal.Bones | skeleton.BitOf(held)) == skeleton.Whole)
            PlayAt(pedestal, SfxLibrary.MuseumCompleteGroup, MuseumConfig.CompleteVolume);
        return true;
    }

    /// <summary>The fossil part a click would set, from the main hand or else <paramref name="offhand"/>, or 0 for none.</summary>
    internal static ushort PartInHand(ushort held, ushort offhand) =>
        FossilRegistry.OfPart(held) != null ? held : FossilRegistry.OfPart(offhand) != null ? offhand : (ushort)0;

    /// <summary>Whether <paramref name="player"/> aims at a pedestal that would refuse the part in their hand.</summary>
    internal bool RefusesAim(PlayerContext player, float reach)
    {
        var part = PartInHand(player.Inventory.HeldItem?.Id ?? 0, player.Inventory.OffhandId);
        // A crouched click takes the bones off, which nothing refuses
        return part != 0 && !player.IsSneaking && TryAim(player, reach, out var pedestal) && pedestal.RefusalOf(part) != null;
    }

    private void TakeOut(PlayerContext player, Pedestal pedestal)
    {
        foreach (var part in world.Stations.Pedestals.TakeAll(pedestal))
            if (player.Inventory.AddUpTo(part, 1) == 0)
                world.DropSpawner.SpawnAt(part, player.Eye - Vector3.UnitY);
        PlayAt(pedestal, SfxLibrary.WoodGroup, MuseumConfig.TakeOutVolume);
    }

    // Nobody predicted it, so everybody near hears it from the server, the player included
    private void PlayAt(Pedestal pedestal, string group, float volume)
    {
        var (min, max) = pedestal.Bounds;
        world.Sounds.PlayAt(group, new Vector3((min.X + max.X) * 0.5f, min.Y + 0.5f, (min.Z + max.Z) * 0.5f), volume: volume);
    }

    // The pedestal whose plinth the player aims at, or whose space the aim enters before it meets a block
    private bool TryAim(PlayerContext player, float reach, out Pedestal pedestal)
    {
        var chunks = world.GetChunkManager();
        var meets = player.Raycast(reach, chunks, out var hit, out _);
        var eye = player.Camera?.AimEye ?? player.Eye;
        var along = player.Camera?.LastAimDirection ?? player.Forward;
        var last = new Vector3(float.NaN);
        for (var t = 0f; t <= reach; t += MuseumConfig.AimStep)
        {
            var cell = (eye + along * t).Floor();
            if (meets && cell == hit) break;
            if (cell == last) continue;
            last = cell;
            if (world.Stations.Pedestals.TryAt(cell, out pedestal)) return true;
        }
        pedestal = default;
        return meets && world.Stations.Pedestals.TryAt(hit, out pedestal);
    }
}
