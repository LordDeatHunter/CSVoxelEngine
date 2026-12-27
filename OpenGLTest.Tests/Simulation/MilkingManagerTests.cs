using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Milking;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>Milking (<see cref="MilkingManager"/>), headless.</summary>
public sealed class MilkingManagerTests
{
    private const float Dt = 0.05f;

    private readonly ChunkManager _chunks;
    private readonly WildlifeManager _manager;
    private readonly MilkingManager _milkings = new();

    public MilkingManagerTests()
    {
        TestContent.EnsureLoaded();
        _chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        _manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);
    }

    private Animal Tamed(string name)
    {
        var animal = Assert.IsAssignableFrom<Animal>(_manager.Spawn(name,
            new Vector3(8f, 1f + WildlifeSpecies.HeightOf(name) * 0.5f, 8f), spawnIn: false));
        animal.Tame("");
        return animal;
    }

    // Beside the animal, aiming at the middle of it, an empty bucket in hand and the button down
    private static (PlayerContext Player, ItemStack Bucket) Milker(Animal animal, string vessel = "iron_bucket")
    {
        var inventory = Inventory.Empty();
        var id = ContentRegistry.RequireItem(vessel).Id;
        Assert.True(inventory.Add(id));
        Assert.True(inventory.PickBlock(id));
        var eye = animal.Position + new Vector3(animal.BodyHalfWidth + 1.2f, 0.5f, 0f);
        return (new PlayerContext(inventory)
            { Eye = eye, ViewDirection = Vector3.Normalize(animal.Position - eye), UseHeld = true },
            inventory.GetToolStack(inventory.SelectedToolInstance)!);
    }

    private void Start(PlayerContext player, Animal animal) =>
        _milkings.Start(player, animal, player.Inventory.SelectedToolInstance, offhand: false, null);

    private void Run(PlayerContext player, float seconds)
    {
        for (var t = 0f; t < seconds; t += Dt) _milkings.Update(Dt, _manager.Mobs, _chunks, player);
    }

    private static int Held(PlayerContext player, ItemStack bucket, Animal animal)
    {
        var stack = player.Inventory.GetToolStack(bucket.InstanceId)!;
        return stack.Item.CrucibleCapacityMl > 0 ? stack.Get<CrucibleComponent>().MoltenOf(animal.Milk!.Spec.MaterialId) : 0;
    }

    [Theory]
    [InlineData(Deer.CowName)]
    [InlineData(Deer.GoatName)]
    [InlineData(Boar.BuffaloName)]
    public void WhatRunsIntoTheBucketIsWhatTheAnimalLoses(string name)
    {
        var animal = Tamed(name);
        var (player, bucket) = Milker(animal);
        Start(player, animal);

        Run(player, 1f);
        var early = Held(player, bucket, animal);
        Assert.True(early > 0, "no milk ran");
        Assert.Same(animal, _milkings.FlowingAnimalOf(null));
        Assert.True(animal.IsBeingMilked);

        // Held on, it runs until the bucket is full or the animal empty, and not a drop is made or lost
        Run(player, 60f);
        var held = Held(player, bucket, animal);
        Assert.True(held > early);
        Assert.Equal(animal.Milk!.Spec.CapacityMl, held + animal.Milk.LeftMl, 0.01f);
        var stack = player.Inventory.GetToolStack(bucket.InstanceId)!;
        Assert.True(animal.Milk.IsDry || held == stack.Item.CrucibleCapacityMl);
        Assert.Null(_milkings.FlowingAnimalOf(null));
        Assert.False(animal.IsBeingMilked);
    }

    [Fact]
    public void ASaveKeepsTheMilkThatIsLeft()
    {
        var cow = Tamed(Deer.CowName);
        Assert.Null(MobSaveCodec.Capture(cow, null).Milk);
        cow.Milk!.Take(cow.Milk.Spec.CapacityMl * 0.6f);
        var json = JsonSerializer.Serialize(MobSaveCodec.Capture(cow, null));
        Assert.Equal(cow.Milk.LeftMl, JsonSerializer.Deserialize<EntitySaveData.MobData>(json)!.Milk!.Value, 0.5f);
    }
}
