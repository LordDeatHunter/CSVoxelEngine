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
/// The rope and the block flags behind it: a body in a climbable block's strand hangs instead of falling, climbs on
/// Space and descends on crouch, and falls again once off it; a rope forgets the fall it caught; a rope hangs from a
/// solid block or from the rope above it, a rope held against a rope lengthens the chain at its lower end, and cutting
/// a cell drops everything below it; the flags are refused on blocks they cannot apply to.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RopeTests : IDisposable
{
    private const float Dt = 0.05f;
    private SupportTestWorld? _world;

    public RopeTests()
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

    private static ushort Rope => ContentRegistry.RequireBlock("rope").Id;

    // One chunk: a stone floor at y=0 and a rope hanging in the column (8, 8) from y=2 up to the given top
    private static ChunkManager RopeColumn(int top, out Camera camera, Vector3 eye)
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        for (var y = 2; y <= top; y++)
            chunk.SetBlockRaw(8, y, 8, Rope, 0);
        manager.Chunks[Vector3.Zero] = chunk;
        camera = new Camera(null, null);
        camera.TestTeleport(eye, yaw: 0f, pitch: 0f);
        return manager;
    }

    private static float Run(Camera camera, ChunkManager manager, int frames, params Key[] held)
    {
        var keys = new ScriptedKeyboard();
        keys.Press(held);
        for (var i = 0; i < frames; i++)
            camera.Update(Dt, keys, manager);
        return camera.Position.Y;
    }

    [Fact]
    public void ABodyOnARopeHangsClimbsAndDescends()
    {
        var start = new Vector3(8.5f, 10f + Camera.EyeHeight, 8.5f);
        var manager = RopeColumn(24, out var camera, start);

        Assert.Equal(start.Y, Run(camera, manager, 20), 3);
        var climbed = Run(camera, manager, 20, Key.Space);
        Assert.True(climbed > start.Y + 1f, $"Space should climb: {climbed}");
        Assert.True(Run(camera, manager, 20, Key.ControlLeft) < climbed - 1f, "crouch should descend");
    }

    // The height gained (or lost, negative) over a few frames on the rope with the given keys held and a given pool
    private static float RopeTravel(Key[] held, PlayerStamina? stamina, int frames = 5)
    {
        var start = new Vector3(8.5f, 8f + Camera.EyeHeight, 8.5f);
        var manager = RopeColumn(15, out var camera, start);
        camera.Stamina = stamina;
        return Run(camera, manager, frames, held) - start.Y;
    }

    [Fact]
    public void SprintingDownARopeSlidesFasterThanTheNormalDescent()
    {
        var walk = RopeTravel([Key.ControlLeft], new PlayerStamina());
        var slide = RopeTravel([Key.ControlLeft, Key.ShiftLeft], new PlayerStamina());
        Assert.True(slide < walk - 1f, $"slide {slide} vs descent {walk}");
        // Close to a free fall's speed but under what a long drop reaches
        Assert.True(-slide / (5 * Dt) < PlayerPhysics.Gravity * 2f);
    }

    [Fact]
    public void SprintingUpARopeClimbsFasterAndSpendsStamina()
    {
        var plainPool = new PlayerStamina();
        var sprintPool = new PlayerStamina();
        var plain = RopeTravel([Key.Space], plainPool);
        var sprint = RopeTravel([Key.Space, Key.ShiftLeft], sprintPool);
        Assert.True(sprint > plain + 0.1f, $"sprint {sprint} vs climb {plain}");
        Assert.True(sprintPool.Current < plainPool.Current);
    }

    [Fact]
    public void AnEmptyPoolClimbsAtTheNormalSpeedAndSprintingDownCostsNothing()
    {
        var empty = new PlayerStamina();
        empty.Drain(empty.Max);
        var plain = RopeTravel([Key.Space], new PlayerStamina());
        Assert.Equal(plain, RopeTravel([Key.Space, Key.ShiftLeft], empty), 3);

        var pool = new PlayerStamina();
        RopeTravel([Key.ControlLeft, Key.ShiftLeft], pool);
        Assert.True(pool.Current >= pool.Max - 1e-3f);
    }

    [Theory]
    [InlineData("cliff_vine")]
    [InlineData("jungle_vine")]
    [InlineData("sky_vine")]
    [InlineData("hell_vine")]
    [InlineData("hanging_moss")]
    public void ABodyOnAVineClimbsIt(string id)
    {
        var vine = ContentRegistry.RequireBlock(id).Id;
        Assert.True(BlockType.IsClimbable(vine));
        var start = new Vector3(8.5f, 10f + Camera.EyeHeight, 8.5f);
        var manager = RopeColumn(1, out var camera, start);
        var chunk = manager.Chunks[Vector3.Zero];
        for (var y = 2; y <= 24; y++)
            chunk.SetBlockRaw(8, y, 8, vine, 0);
        Assert.Equal(start.Y, Run(camera, manager, 20), 3);
        Assert.True(Run(camera, manager, 20, Key.Space) > start.Y + 1f);
    }

    [Fact]
    public void ABodyBesideTheStrandOrPastItsEndFalls()
    {
        // A cell away from the rope: nothing to grab
        var beside = new Vector3(6.5f, 10f + Camera.EyeHeight, 8.5f);
        var manager = RopeColumn(24, out var camera, beside);
        Assert.False(PlayerBodyProbe.OnClimbable(beside, manager));
        Assert.True(Run(camera, manager, 10) < beside.Y - 0.5f);

        // Climbing off the top of a short rope lets go
        var onRope = new Vector3(8.5f, 3f + Camera.EyeHeight, 8.5f);
        manager = RopeColumn(4, out camera, onRope);
        Assert.True(PlayerBodyProbe.OnClimbable(onRope, manager));
        Assert.False(PlayerBodyProbe.OnClimbable(onRope + Vector3.UnitY * 6f, manager));
    }

    [Fact]
    public void ARopeHoldsTheFallTheWayAWebDoes()
    {
        var onRope = new Vector3(8.5f, 10f + Camera.EyeHeight, 8.5f);
        var manager = RopeColumn(24, out _, onRope);
        Assert.True(PlayerBodyProbe.HoldsFall(onRope, manager));
        Assert.False(PlayerBodyProbe.HoldsFall(new Vector3(3.5f, onRope.Y, 8.5f), manager));
    }

    [Fact]
    public void ARopeChainsDownFromACeilingAndDropsBelowACut()
    {
        _world = new SupportTestWorld();
        var ceiling = _world.Top + 8;
        _world.Load(8, ceiling, 8);
        _world.Set(8, ceiling, 8, _world.Stone);
        var hit = new Vector3(8, ceiling, 8);

        // Nothing over the cell: refused. Under the ceiling: placed
        Assert.False(_world.Place(Rope, new Vector3(4, _world.Top, 4), Vector3.UnitY));
        Assert.True(_world.Place(Rope, hit, -Vector3.UnitY));
        // Each further rope is aimed at the first cell's side, and lands under the chain's lowest
        for (var i = 0; i < 3; i++)
            Assert.True(_world.Place(Rope, new Vector3(8, ceiling - 1, 8), Vector3.UnitX));
        for (var y = ceiling - 4; y < ceiling; y++)
            Assert.Equal(Rope, _world.IdAt(8, y, 8));
        Assert.Equal(BlockType.Air, _world.IdAt(9, ceiling - 1, 8));

        Assert.True(_world.Break(8, ceiling - 2, 8));
        Assert.Equal(Rope, _world.IdAt(8, ceiling - 1, 8));
        Assert.Equal(BlockType.Air, _world.IdAt(8, ceiling - 3, 8));
        Assert.Equal(BlockType.Air, _world.IdAt(8, ceiling - 4, 8));
    }

    [Fact]
    public void TheRopeFlagsAreRefusedWhereTheyCannotApply()
    {
        Assert.Throws<InvalidOperationException>(() =>
            BlockFieldRules.ParseClimbable(new BlockDefinition { Climbable = true }, solid: true, fluid: false, "test"));
        Assert.True(BlockFieldRules.ParseClimbable(new BlockDefinition { Climbable = true }, solid: false, fluid: false, "test"));
        Assert.Throws<InvalidOperationException>(() =>
            BlockFieldRules.ParseHangsFromItself(new BlockDefinition { HangsFromItself = true }, supportAbove: false, "test"));
        Assert.True(BlockFieldRules.ParseHangsFromItself(new BlockDefinition { HangsFromItself = true }, supportAbove: true, "test"));
    }
}
