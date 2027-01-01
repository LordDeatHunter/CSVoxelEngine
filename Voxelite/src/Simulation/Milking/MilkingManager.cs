using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Milking;

/// <summary>
/// The milkings under way: a held right-click with a container on a tamed animal (<see cref="MilkInteraction"/>). While its
/// player keeps the button down, the same container in the same hand and the aim on that animal, its milk runs into the
/// container (<see cref="LiquidVessels.Fill"/>) at its kind's rate, and the animal stands still. Looking away holds it;
/// letting go, a full container or an empty animal ends it, and what has flowed stays in the container. Authoritative in
/// singleplayer and on the server; the animals carry their own milk (<see cref="Animal.Milk"/>). Main thread only.
/// </summary>
public sealed class MilkingManager
{
    private sealed class Milking
    {
        public required PlayerContext? Source;
        public required Animal Animal;
        public required int Vessel;
        public required bool Offhand;
        public float Carry;
        public bool Flowing;
    }

    private readonly List<Milking> _milkings = [];

    /// <summary>
    /// Binds a milking of <paramref name="animal"/> into the container instance <paramref name="vessel"/> that
    /// <paramref name="player"/> holds in its offhand or main hand (the caller has judged both). One a player: a new one
    /// replaces the old. <paramref name="source"/> names a player other than the one <see cref="Update"/> is handed
    /// (a server's connected player), null for that local one.
    /// </summary>
    internal void Start(PlayerContext player, Animal animal, int vessel, bool offhand, PlayerContext? source)
    {
        for (var i = _milkings.Count - 1; i >= 0; i--)
            if (_milkings[i].Source == source)
                End(i);
        _milkings.Add(new Milking { Source = source, Animal = animal, Vessel = vessel, Offhand = offhand });
    }

    /// <summary>The animal whose milk runs for <paramref name="source"/> right now, or null: what everybody is shown. Null
    /// names the local player of a singleplayer world.</summary>
    public Animal? FlowingAnimalOf(PlayerContext? source)
    {
        foreach (var milking in _milkings)
            if (milking.Flowing && milking.Source == source)
                return milking.Animal;
        return null;
    }

    /// <summary>One frame: runs every milking against its player (<paramref name="local"/> for one with no other source).
    /// <paramref name="mobs"/> are the living ones: an animal gone from them ends its milking.</summary>
    internal void Update(float deltaTime, IReadOnlyList<Mob> mobs, ChunkManager chunks, PlayerContext local)
    {
        if (deltaTime <= 0f) return;
        for (var i = _milkings.Count - 1; i >= 0; i--)
            if (!Run(_milkings[i], deltaTime, mobs, chunks, _milkings[i].Source ?? local))
                End(i);
        // After the ends, so an animal two players milk stands still until the last of them lets go
        foreach (var milking in _milkings)
            milking.Animal.Milk!.IsDrawn = true;
    }

    private void End(int index)
    {
        _milkings[index].Animal.Milk!.IsDrawn = false;
        _milkings.RemoveAt(index);
    }

    // Runs one milking for a frame; false once it ended
    private static bool Run(Milking milking, float deltaTime, IReadOnlyList<Mob> mobs, ChunkManager chunks, PlayerContext player)
    {
        milking.Flowing = false;
        var animal = milking.Animal;
        if (!player.Present || !player.UseHeld || animal.IsDying || !animal.IsTamed || !Contains(mobs, animal)
            || !Holds(player, milking)
            || Vector3.Distance(player.Eye, animal.Position)
            > MilkingConfig.ReachBlocks + MilkingConfig.ReachSlackBlocks + animal.BodyHalfWidth)
            return false;

        var milk = animal.Milk!;
        var stack = player.Inventory.GetToolStack(milking.Vessel);
        if (milk.LeftMl < 1f || stack == null
            || LiquidVessels.Judge(stack.Item, stack, milk.Spec.MaterialId, out var room, out _) != VesselVerdict.Takes)
            return false;
        // Looking away holds the milking where it is: it runs again as soon as the aim is back on the animal
        if (MilkingRules.AimedAnimal(mobs, player, chunks, MilkingConfig.ReachBlocks + MilkingConfig.ReachSlackBlocks) != animal)
            return true;

        milking.Flowing = true;
        milking.Carry += milk.Spec.FlowMlPerSecond * deltaTime;
        var want = Math.Min((int)milking.Carry, Math.Min((int)milk.LeftMl, room));
        if (want <= 0) return true;
        var taken = LiquidVessels.Fill(player.Inventory, milking.Vessel, milk.Spec.MaterialId, want);
        milking.Carry -= taken;
        milk.Take(taken);
        return taken > 0;
    }

    private static bool Holds(PlayerContext player, Milking milking) => milking.Offhand
        ? player.Inventory.OffhandUsable && player.Inventory.OffhandToolInstance == milking.Vessel
        : player.Inventory.SelectedToolInstance == milking.Vessel;

    private static bool Contains(IReadOnlyList<Mob> mobs, Animal animal)
    {
        for (var i = 0; i < mobs.Count; i++)
            if (ReferenceEquals(mobs[i], animal))
                return true;
        return false;
    }
}
