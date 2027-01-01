using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

public sealed class CreativeModeTests
{
    public CreativeModeTests() => TestContent.EnsureLoaded();

    private static (Camera Camera, ScriptedKeyboard Keys, ChunkManager Manager) Setup()
    {
        var manager = new ChunkManager(null!);
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(0.5f, 5.5f, 0.5f), yaw: 0f, pitch: 0f);
        return (camera, new ScriptedKeyboard(), manager);
    }

    private static void Update(Camera camera, ScriptedKeyboard keys, ChunkManager manager, float dt = 0.05f)
        => camera.Update(dt, keys, manager);

    private static void Tap(Camera camera, ScriptedKeyboard keys, ChunkManager manager, Key key)
    {
        keys.Press([key]);
        Update(camera, keys, manager);
        keys.ReleaseAll();
        Update(camera, keys, manager);
    }

    private static void DoubleTapSpace(Camera camera, ScriptedKeyboard keys, ChunkManager manager)
    {
        keys.Press([Key.Space]);
        Update(camera, keys, manager);
        keys.ReleaseAll();
        Update(camera, keys, manager);
        keys.Press([Key.Space]);
        Update(camera, keys, manager);
        keys.ReleaseAll();
        Update(camera, keys, manager);
    }

    [Fact]
    public void CreativeEnablesFlightAndLeavingCreativeGroundsThePlayer()
    {
        var (camera, keys, manager) = Setup();

        Tap(camera, keys, manager, Key.C);
        Assert.True(camera.IsCreative);
        Assert.False(camera.IsFlying);

        DoubleTapSpace(camera, keys, manager);
        Assert.True(camera.IsFlying);

        Tap(camera, keys, manager, Key.C);
        Assert.False(camera.IsCreative);
        Assert.False(camera.IsFlying);
    }

    [Fact]
    public void CreativeTreeFellDropsNothingButSurvivalDrops()
    {
        var tree = new TopplingTree(
            [new TopplingTree.FellBlock(new Vector3(0, 1, 0), ContentRegistry.RequireBlock("stone").Id, 0)],
            new Vector3(0.5f, 1f, 0.5f), Vector3.UnitX, drops: false);
        Assert.Empty(tree.TakeDrops());
        tree.Dispose();

        var normal = new TopplingTree(
            [new TopplingTree.FellBlock(new Vector3(0, 1, 0), ContentRegistry.RequireBlock("stone").Id, 0)],
            new Vector3(0.5f, 1f, 0.5f), Vector3.UnitX);
        Assert.NotEmpty(normal.TakeDrops());
        normal.Dispose();
    }
}
