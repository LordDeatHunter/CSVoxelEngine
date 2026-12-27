using System;
using System.Numerics;
using VoxelEngine.Entities.Goblins;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>A held left button belongs to what it met first: mining goes on whatever mob comes past the aim, and a press
/// that met a mob fights before it mines. A knife on a cheese wheel cuts once a press.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MiningHoldTests : IDisposable
{
    private const float Dt = 1f / 60f;

    private readonly World _world;
    private readonly Vector3 _eye = new(0.5f, 300.5f, 0.5f);

    public MiningHoldTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.Camera.TestTeleport(_eye, yaw: -90f, pitch: 0f);

        // Nothing generates up there, so the chunk holding the block two cells ahead is ours
        var cell = new Vector3(0f, 300f, -3f);
        var chunkPos = VoxelCoords.ChunkPosOf(cell);
        var chunk = new Chunk(null!, chunkPos, generateBlockData: false) { IsBlockDataReady = true };
        _world.GetChunkManager().Chunks[chunkPos] = chunk;
        chunk.SetBlockRaw(0, (int)cell.Y - (int)chunkPos.Y * Chunk.Size, (int)cell.Z - (int)chunkPos.Z * Chunk.Size,
            ContentRegistry.RequireBlock("stone").Id, 0);
        var pickaxe = ContentRegistry.RequireItem("copper_pickaxe");
        Assert.True(_world.Inventory.Add(pickaxe.Id));
        _world.Inventory.Select(0);
    }

    public void Dispose() => _world.SaveAndDispose();

    private void Hold(int frames, bool holding = true)
    {
        for (var i = 0; i < frames; i++)
        {
            _world.LeftClick.UpdateSelection();
            _world.LeftClick.UpdateBlockBreaking(Dt, holding);
        }
    }

    // Beside the block, inside the punch cone and in plain sight, but not under the crosshair
    private void MobComesIntoReach() =>
        Assert.True(_world.SpawnEntity("goblin", _eye + new Vector3(1f, -Goblin.Height * 0.5f, -2f)));

    [Fact]
    public void AMobPassingTheAimNeverStopsTheMining()
    {
        Hold(3);
        Assert.True(_world.LeftClick.IsBreaking);
        var before = _world.LeftClick.BreakProgress;

        MobComesIntoReach();
        for (var i = 0; i < 20; i++)
        {
            Hold(1);
            Assert.True(_world.LeftClick.IsBreaking, "the mob took the held button from the block");
        }
        Assert.True(_world.LeftClick.BreakProgress >= before);

        // Let go and pressed again, the button strikes the mob
        Hold(1, holding: false);
        Hold(1);
        Assert.False(_world.LeftClick.IsBreaking);
    }

    [Fact]
    public void AKnifeCutsOneWedgeOffACheeseAPressHoweverLongItIsHeld()
    {
        var wheel = ContentRegistry.RequireBlock("cheese_wheel");
        var chunks = _world.GetChunkManager();
        var chunk = chunks.ChunkAt(0, 300, -3)!;
        chunk.ClearBlockAt(new Vector3(0f, 300f, -3f));
        Assert.True(chunk.PlaceBlockAt(new Vector3(0f, 300f, -3f), wheel.Id, chunks));
        _world.Camera.TestTeleport(_eye with { X = 0.35f }, yaw: -90f, pitch: -6f);
        var knife = ContentRegistry.RequireItem("flint_knife");
        Assert.True(_world.Inventory.Add(knife.Id));
        Assert.True(_world.Inventory.PickBlock(knife.Id));

        for (var cut = 1; cut <= wheel.StageCount; cut++)
        {
            Hold(60);
            Assert.Equal(cut, _world.Inventory.CountFor(wheel.StageWork!.GivesId));
            Hold(1, holding: false);
        }
        Assert.Equal(0, chunks.GetBlockGlobal(0, 300, -3));
    }

    [Fact]
    public void APressThatMeetsAMobFightsItBeforeTheBlock()
    {
        MobComesIntoReach();
        Hold(20);
        Assert.False(_world.LeftClick.IsBreaking);
    }
}
