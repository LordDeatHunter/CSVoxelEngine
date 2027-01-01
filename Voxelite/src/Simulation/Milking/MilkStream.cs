using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Items;

namespace VoxelEngine.Simulation.Milking;

/// <summary>
/// The milk running from an animal, as every screen shows it: a thin jet (<see cref="Jets"/>, drawn by
/// <c>MilkJetPass</c>) from one side of the udder and then the other every <see cref="MilkingConfig.SquirtSeconds"/>, each
/// with its hiss into the pail, for the local player's milking and
/// every other player's the server lists. Cosmetic only, so a client makes its own from what it mirrors and a server makes
/// none. Main thread only.
/// </summary>
internal sealed class MilkStream
{
    private readonly Dictionary<Animal, (float Left, int Side)> _clocks = new();
    private readonly List<Animal> _running = [];
    private readonly List<Animal> _ended = [];
    private readonly List<MilkJet> _jets = [];

    /// <summary>The jets in the air this frame.</summary>
    internal IReadOnlyList<MilkJet> Jets => _jets;

    /// <summary>
    /// The animal whose milk runs for the local player right now: in singleplayer the one the world runs, on a connected
    /// client the one its held click started on while the aim is on it, it has milk and the container has room (the server
    /// runs the real one). Null when there is none.
    /// </summary>
    internal static Animal? LocalAnimal(World world)
    {
        if (!world.IsClientMode) return world.Stations.Milkings.FlowingAnimalOf(null);
        if (world.RightClick.MilkedAnimal is not { Milk: { LeftMl: >= 1f } milk, IsTamed: true } animal) return null;
        var player = world.LocalPlayer.LocalContext();
        var inventory = player.Inventory;
        var vessel = world.RightClick.MilkedIntoOffhand ? inventory.OffhandToolInstance : inventory.SelectedToolInstance;
        if (inventory.GetToolStack(vessel) is not { } stack
            || LiquidVessels.Judge(stack.Item, stack, milk.Spec.MaterialId, out _, out _) != VesselVerdict.Takes) return null;
        var reach = MilkingConfig.ReachBlocks + MilkingConfig.ReachSlackBlocks;
        return MilkingRules.AimedAnimal(world.Mobs, player, world.GetChunkManager(), reach) == animal ? animal : null;
    }

    /// <summary>Runs the jets of every milking this screen knows of.</summary>
    internal void Update(float deltaTime, World world)
    {
        _running.Clear();
        if (LocalAnimal(world) is { } local) _running.Add(local);
        foreach (var remote in world.Others.Players)
            if (remote.MilkedAnimal is { } animal && !_running.Contains(animal))
                _running.Add(animal);

        _ended.Clear();
        foreach (var animal in _clocks.Keys)
            if (!_running.Contains(animal))
                _ended.Add(animal);
        foreach (var animal in _ended)
            _clocks.Remove(animal);
        _jets.Clear();
        foreach (var animal in _running)
            Squirt(animal, deltaTime, world.Sounds);
    }

    private void Squirt(Animal animal, float deltaTime, WorldSounds sounds)
    {
        if (animal.Milk is not { } milk) return;
        var (left, side) = _clocks.GetValueOrDefault(animal, (0f, 1));
        left -= deltaTime;
        if (left <= 0f)
        {
            sounds.PlayAt(SfxLibrary.MilkSquirtGroup, animal.UdderPoint());
            left += MilkingConfig.SquirtSeconds;
            side = -side;
        }
        _clocks[animal] = (left, side);

        var teat = animal.UdderPoint(side * MilkingConfig.SquirtSpread);
        _jets.Add(MilkJet.At(1f - left / MilkingConfig.SquirtSeconds, teat,
            teat with { Y = animal.Position.Y - animal.BodyHalfHeight }, milk.Spec.MaterialId));
    }
}
