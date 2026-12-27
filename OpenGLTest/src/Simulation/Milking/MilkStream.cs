using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Items;
using VoxelEngine.Particles;

namespace VoxelEngine.Simulation.Milking;

/// <summary>
/// The milk running from an animal, as every screen shows it: a thin jet from one side of the udder and then the other
/// every <see cref="MilkingConfig.SquirtSeconds"/>, each with its hiss into the pail, for the local player's milking and
/// every other player's the server lists. Cosmetic only, so a client makes its own from what it mirrors and a server makes
/// none. Main thread only.
/// </summary>
internal sealed class MilkStream
{
    private readonly Dictionary<Animal, (float Left, int Side)> _clocks = new();
    private readonly List<Animal> _running = [];
    private readonly List<Animal> _ended = [];

    /// <summary>
    /// The animal whose milk runs for the local player right now: in singleplayer the one the world runs, on a connected
    /// client the one its held click started on while the aim is on it, it has milk and the container has room (the server
    /// runs the real one). Null when there is none.
    /// </summary>
    internal static Animal? LocalAnimal(World world)
    {
        if (!world.IsClientMode) return world.Milkings.FlowingAnimalOf(null);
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
        foreach (var remote in world.RemotePlayers)
            if (remote.MilkedAnimal is { } animal && !_running.Contains(animal))
                _running.Add(animal);

        _ended.Clear();
        foreach (var animal in _clocks.Keys)
            if (!_running.Contains(animal))
                _ended.Add(animal);
        foreach (var animal in _ended)
            _clocks.Remove(animal);
        foreach (var animal in _running)
            Squirt(animal, deltaTime, world.GetDebrisSystem(), world.Sounds);
    }

    private void Squirt(Animal animal, float deltaTime, BlockDebrisSystem debris, WorldSounds sounds)
    {
        if (animal.Milk is not { } milk || ContentRegistry.MoltenMaterialById(milk.Spec.MaterialId) is not { } liquid) return;
        var (left, side) = _clocks.GetValueOrDefault(animal, (0f, 1));
        left -= deltaTime;
        if (left <= 0f)
        {
            var color = new Vector3(liquid.Color.R, liquid.Color.G, liquid.Color.B) / 255f * 0.92f;
            var across = Vector3.UnitX * (side * MilkingConfig.SquirtSpread);
            debris.Gore(animal.UdderPoint + across, -Vector3.UnitY, color, MilkingConfig.SquirtDrops, MilkingConfig.SquirtSpeed,
                MilkingConfig.SquirtDropSize);
            sounds.PlayAt(SfxLibrary.MilkSquirtGroup, animal.UdderPoint);
            left += MilkingConfig.SquirtSeconds;
            side = -side;
        }
        _clocks[animal] = (left, side);
    }
}
