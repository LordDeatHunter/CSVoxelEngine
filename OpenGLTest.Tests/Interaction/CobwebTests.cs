using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The cobweb and the block flags behind it: a blade cuts a block with a <c>bladeFactor</c> faster than a hand (and no
/// faster through anything else), a body walks through a web slowly and falls through it no faster than its
/// <c>fallSpeed</c>, a web forgets the fall it caught, a scythe's reap clears webs, and a fall speed needs a
/// pass-through block.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CobwebTests : IDisposable
{
    private const float Dt = 0.05f;
    private SupportTestWorld? _world;

    public CobwebTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        _world?.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static BlockType Cobweb => ContentRegistry.RequireBlock("cobweb");

    [Fact]
    public void ABladeCutsAWebFasterThanAHandButNotStone()
    {
        var web = Cobweb;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var sword = ContentRegistry.RequireItem("iron_sword");
        var pickaxe = ContentRegistry.RequireItem("copper_pickaxe");
        Assert.True(Mining.IsBlade(sword));
        Assert.False(Mining.IsBlade(pickaxe));
        Assert.False(Mining.IsBlade(null));

        Assert.True(Mining.HitDamage(web.Id, sword) > Mining.HitDamage(web.Id, null));
        // No other tool is a web's right tool: a pickaxe cuts it like a hand, and a sword is no help on stone
        Assert.Equal(Mining.HitDamage(web.Id, null), Mining.HitDamage(web.Id, pickaxe), 4);
        Assert.Equal(Mining.BlockDamage(null, stone), Mining.BlockDamage(sword, stone), 4);
        // Not an instant break: even a blade needs more than one touch
        Assert.True(web.Hardness > 0f);
    }

    // One chunk: a stone floor at y=0 and a web field of the given height from x=4 on, the player at x=2.5 on the floor
    private static ChunkManager WebField(int top, out Camera camera, Vector3 eye)
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            chunk.SetBlockRaw(x, 0, z, stone, 0);
            if (x < 4) continue;
            for (var y = 1; y <= top; y++)
                chunk.SetBlockRaw(x, y, z, Cobweb.Id, 0);
        }
        manager.Chunks[Vector3.Zero] = chunk;
        camera = new Camera(null, null);
        camera.TestTeleport(eye, yaw: 0f, pitch: 0f);
        return manager;
    }

    [Fact]
    public void AWalkThroughWebsIsSlowerThanThroughAir()
    {
        var start = new Vector3(2.5f, 1f + Camera.EyeHeight, 8.5f);
        float Walked(int top)
        {
            var manager = WebField(top, out var camera, start);
            var keys = new ScriptedKeyboard();
            keys.Press([Key.W]);
            for (var i = 0; i < 40; i++)
                camera.Update(Dt, keys, manager);
            return camera.Position.X - start.X;
        }

        Assert.True(Walked(3) < Walked(0) * 0.6f, "a web field should hold the walk back");
    }

    [Fact]
    public void AFallThroughWebsDriftsNoFasterThanTheirFallSpeed()
    {
        var manager = WebField(12, out var camera, new Vector3(8.5f, 16f + Camera.EyeHeight, 8.5f));
        Assert.True(PlayerBodyProbe.FallCap(new Vector3(8.5f, 8f, 8.5f), manager) > 0f);
        Assert.Equal(0f, PlayerBodyProbe.FallCap(new Vector3(2.5f, 8f, 8.5f), manager));

        var idle = new ScriptedKeyboard();
        var inWebFrames = 0;
        for (var i = 0; i < 200 && !camera.IsGrounded; i++)
        {
            var before = camera.Position.Y;
            camera.Update(Dt, idle, manager);
            if (PlayerBodyProbe.FallCap(new Vector3(camera.Position.X, before, camera.Position.Z), manager) <= 0f) continue;
            inWebFrames++;
            Assert.True(before - camera.Position.Y <= Cobweb.FallSpeed * Dt + 1e-3f, $"fell {before - camera.Position.Y}");
        }
        Assert.True(inWebFrames > 10, "the body never drifted through the webs");
    }

    [Fact]
    public void AWebForgetsTheFallItCaught()
    {
        int Landing(bool caught)
        {
            var tracker = new FallTracker();
            tracker.Observe(40f, grounded: true, flying: false, inWater: false, creative: false, 100f);
            for (var feet = 39f; feet > 10f; feet -= 1f)
                tracker.Observe(feet, grounded: false, flying: false, inWater: false, creative: false, 100f,
                    caught: caught && feet < 12f);
            return tracker.Observe(10f, grounded: true, flying: false, inWater: false, creative: false, 100f);
        }

        Assert.True(Landing(caught: false) > 0);
        Assert.Equal(0, Landing(caught: true));
    }

    [Fact]
    public void AScythesReapClearsTheWebsAround()
    {
        _world = new SupportTestWorld();
        var y = _world.Top + 2;
        _world.Load(8, y, 8);
        for (var x = 6; x <= 10; x++)
        for (var z = 6; z <= 10; z++)
            _world.Set(x, y, z, Cobweb.Id);
        var scythe = ContentRegistry.RequireItem("copper_scythe").Id;
        Assert.True(_world.Player.Inventory.Add(scythe));
        for (var slot = 0; slot < VoxelEngine.UI.InventoryPanel.Inventory.SlotCount && _world.Player.Inventory.SelectedBlockId != scythe; slot++)
            _world.Player.Inventory.Select(slot);

        Assert.True(_world.World.ReapFor(_world.Player.Context, new Vector3(8, y, 8)) > 0);
        Assert.Equal(BlockType.Air, _world.IdAt(8, y, 8));
        Assert.Equal(BlockType.Air, _world.IdAt(9, y, 9));
        Assert.Equal(BlockType.Air, _world.IdAt(7, y, 8));
    }

    [Fact]
    public void AFallSpeedNeedsABlockTheBodyPassesThrough()
    {
        Assert.Throws<InvalidOperationException>(() =>
            BlockFieldRules.ParseGroundTraits(new BlockDefinition { FallSpeed = 2f }, fluid: false, "test"));
        Assert.Equal(2f, BlockFieldRules.ParseGroundTraits(
            new BlockDefinition { FallSpeed = 2f, MovementSpeed = 0.5f }, fluid: false, "test").FallSpeed);
    }
}
