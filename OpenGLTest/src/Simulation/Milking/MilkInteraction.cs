using System;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Tapping;

namespace VoxelEngine.Simulation.Milking;

/// <summary>
/// A right-click with a container that takes milk (<see cref="LiquidVessels.Judge"/>: an empty or part-full bucket) on an
/// animal that gives some (<see cref="Animal.Milk"/>). On a tamed one of the player's own it starts a milking
/// (<see cref="MilkingManager"/>); on a wild one it gives nothing and the animal resents it at once
/// (<see cref="Animal.Resent"/>: a cow bolts, a buffalo charges); a dry animal, a full container or somebody else's animal
/// is refused with one warning. Singleplayer, a client's prediction and the server's replay run the same judgment; only
/// the authoritative world acts on it, and only the player at the screen sees the warning. Owned by
/// <see cref="Interaction.RightClickAction"/>.
/// </summary>
internal sealed class MilkInteraction(World world, bool clientMode)
{
    /// <summary>The animal the newest started milking is of, for the local player's held click and pose.</summary>
    internal Animal? LastAnimal { get; private set; }

    /// <summary>Runs the click for <paramref name="player"/>; <see cref="MilkClick.None"/> leaves it to the rest of the
    /// chain (a crouched click always, which sets the bucket down).</summary>
    internal MilkClick TryUse(PlayerContext player, float reach)
    {
        LastAnimal = null;
        var inventory = player.Inventory;
        var vessel = inventory.SelectedToolInstance;
        if (player.IsSneaking || vessel <= 0 || inventory.GetToolStack(vessel) is not { } stack) return MilkClick.None;
        if (MilkingRules.AimedAnimal(world.Mobs, player, world.GetChunkManager(), MathF.Min(reach, MilkingConfig.ReachBlocks))
            is not { Milk: { } milk } animal) return MilkClick.None;
        var verdict = LiquidVessels.Judge(stack.Item, stack, milk.Spec.MaterialId, out _, out var held);
        if (!animal.IsTamed)
        {
            // Only hands that could milk it wrong it: a full bucket is just a bucket
            if (verdict != VesselVerdict.Takes) return MilkClick.None;
            if (!clientMode)
            {
                animal.Resent(player.Eye);
                if (animal.Type.HitSfx is { } cry) world.Sounds.PlayAt(cry, animal.Position);
            }
            return Refuse(player, MilkText.Wild);
        }

        switch (verdict)
        {
            case VesselVerdict.Takes:
                break;
            case VesselVerdict.Full:
                return Refuse(player, TapText.Full(stack.Item.Name));
            case VesselVerdict.HoldsOther:
                return Refuse(player, TapText.HoldsOther(stack.Item.Name, held));
            default:
                return MilkClick.None;
        }
        if (!world.RightClick.Taming.MayHandle(animal.Bond!, player)) return Refuse(player, MilkText.NotYours);
        if (milk.IsDry) return Refuse(player, MilkText.Dry(animal.LabelName));
        LastAnimal = animal;
        if (!clientMode)
            world.Stations.Milkings.Start(player, animal, vessel, inventory.OffhandActive, player.Camera == null ? player : null);
        return MilkClick.Started;
    }

    private MilkClick Refuse(PlayerContext player, string warning)
    {
        if (player.Camera != null) world.Hud.Toast.Show(warning);
        return MilkClick.Refused;
    }
}
