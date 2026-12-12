using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Player;
using VoxelEngine.Player.Swimming;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

public sealed class SwimStrokeTests
{
    public SwimStrokeTests() => TestContent.EnsureLoaded();

    private const float Dt = 0.02f;

    // A deep pool: stone floor at y = 0 and still water from y = 1 up to y = 12 over the whole chunk. The eye starts
    // well under (a swimmer, not a floater).
    private static ChunkManager Pool(out Camera camera, float pitch = 0f)
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunk.IsBlockDataReady = true;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var water = ContentRegistry.RequireBlock("water").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            chunk.SetBlockRaw(x, 0, z, stone, 0);
            for (var y = 1; y <= 12 && y < Chunk.Size; y++)
                chunk.SetBlockRaw(x, y, z, water, 0);
        }
        manager.Chunks[Vector3.Zero] = chunk;

        camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(3.5f, 8f, 8.5f), yaw: 0f, pitch: pitch);
        return manager;
    }

    // Horizontal speed over one frame.
    private static float Step(Camera camera, ChunkManager manager, ScriptedKeyboard keys)
    {
        var before = camera.Position;
        camera.Update(Dt, keys, manager);
        var after = camera.Position;
        return new Vector2(after.X - before.X, after.Z - before.Z).Length() / Dt;
    }

    private static List<float> Run(Camera camera, ChunkManager manager, ScriptedKeyboard keys, float seconds)
    {
        var speeds = new List<float>();
        for (var i = 0; i < (int)(seconds / Dt); i++)
            speeds.Add(Step(camera, manager, keys));
        return speeds;
    }

    [Fact]
    public void WithoutSprintTheSwimmerPaddlesSlowlyAndNeverStops()
    {
        var manager = Pool(out var camera);
        var keys = new ScriptedKeyboard();
        keys.Press([Key.W]);
        var speeds = Run(camera, manager, keys, 3f);

        Assert.True(camera.IsInWater);
        Assert.Equal(0, camera.SwimBoostCount);
        // The arms still stroke while it paddles
        Assert.True(camera.SwimStrokeCount > 1);
        // Every frame after the first few moves it on, and it settles at a steady pace
        Assert.All(speeds.GetRange(10, speeds.Count - 10), s => Assert.True(s > 0.5f, $"stuck at {s}"));
        Assert.InRange(speeds[^1], speeds[^2] - 0.01f, speeds[^2] + 0.01f);
    }

    [Fact]
    public void ASprintStrokeBoostsPastThePaddleAndItsMomentumGlidesOffWithoutVanishing()
    {
        var paddle = Pool(out var paddler);
        var paddleKeys = new ScriptedKeyboard();
        paddleKeys.Press([Key.W]);
        var paddleTop = Run(paddler, paddle, paddleKeys, 3f)[^1];

        var manager = Pool(out var camera);
        var keys = new ScriptedKeyboard();
        keys.Press([Key.W, Key.ShiftLeft]);
        var speeds = Run(camera, manager, keys, SwimConfig.StrokeSeconds * 0.9f);

        Assert.Equal(1, camera.SwimBoostCount);
        Assert.True(speeds[0] > paddleTop * 2f, $"boost {speeds[0]} vs paddle {paddleTop}");
        for (var i = 1; i < speeds.Count; i++)
        {
            Assert.True(speeds[i] <= speeds[i - 1] + 0.01f, $"speed rose at frame {i}");
            // One tick of water drag only takes a little off: the glide is smooth, not a reset
            Assert.True(speeds[i] > speeds[i - 1] * 0.9f, $"momentum dropped too fast at frame {i}");
        }
        // It glides back toward the paddle, never below it
        Assert.True(speeds[^1] < speeds[0] * 0.7f);
        Assert.True(speeds[^1] > paddleTop * 0.95f);
    }

    [Fact]
    public void MomentumCarriesIntoTheNextBoost()
    {
        var manager = Pool(out var camera);
        var keys = new ScriptedKeyboard();
        keys.Press([Key.W, Key.ShiftLeft]);
        var first = Step(camera, manager, keys);
        var frames = (int)MathF.Ceiling(SwimConfig.StrokeSeconds / Dt);
        var speeds = Run(camera, manager, keys, frames * Dt + Dt);

        Assert.Equal(2, camera.SwimBoostCount);
        Assert.True(speeds[^1] > first, "the second boost started over instead of adding to the glide");
    }

    [Fact]
    public void EachBoostSpendsStaminaAndAShortPoolOnlyPaddles()
    {
        var manager = Pool(out var camera);
        camera.Stamina = new PlayerStamina();
        var keys = new ScriptedKeyboard();
        keys.Press([Key.W, Key.ShiftLeft]);
        var before = camera.Stamina.Current;
        Step(camera, manager, keys);
        Assert.Equal(1, camera.SwimBoostCount);
        Assert.True(camera.Stamina.Current < before);

        // Boosting refills nothing in between: the pool only ever falls while sprint is held
        var low = camera.Stamina.Current;
        Run(camera, manager, keys, 0.8f);
        Assert.True(camera.Stamina.Current <= low);

        var short1 = Pool(out var tired);
        tired.Stamina = new PlayerStamina();
        Assert.True(tired.Stamina.TrySpend(tired.Stamina.Max - CombatConfig.SwimBoostCost * 0.5f, free: false));
        var tiredKeys = new ScriptedKeyboard();
        tiredKeys.Press([Key.W, Key.ShiftLeft]);
        var left = tired.Stamina.Current;
        var speed = Step(tired, short1, tiredKeys);
        Assert.Equal(0, tired.SwimBoostCount);
        Assert.Equal(1, tired.SwimStrokeCount);
        Assert.Equal(left, tired.Stamina.Current);
        Assert.True(speed < SwimConfig.PaddleSpeed);
    }

    [Fact]
    public void LookingStraightDownUnderwaterSwimsStraightDown()
    {
        var manager = Pool(out var camera, pitch: -89f);
        var keys = new ScriptedKeyboard();
        keys.Press([Key.W]);
        var start = camera.Position;
        Run(camera, manager, keys, 1.5f);
        var moved = camera.Position - start;

        Assert.True(moved.Y < -1f, $"sank only {moved.Y}");
        Assert.True(new Vector2(moved.X, moved.Z).Length() < MathF.Abs(moved.Y) * 0.1f);

        // Looking level the same paddle never takes it down
        var level = Pool(out var ahead);
        var aheadStart = ahead.Position;
        Run(ahead, level, keys, 1.5f);
        Assert.True(ahead.Position.Y > aheadStart.Y - 0.05f);
    }

    [Fact]
    public void TheHeadingFollowsTheLookUnderwaterAndStaysLevelAtTheSurface()
    {
        var down = Vector3Utils.FromYawPitch(0f, -60f);
        var right = Vector3.UnitZ;

        var under = SwimStroke.Heading(down, right, eyeUnder: true, forward: true, back: false, left: false,
            strafeRight: false, up: false, down: false);
        Assert.True(Vector3.Dot(under, down) > 0.99f);

        // A strafe is level whatever the look
        var strafe = SwimStroke.Heading(down, right, eyeUnder: true, forward: false, back: false, left: false,
            strafeRight: true, up: false, down: false);
        Assert.Equal(0f, strafe.Y, 3);

        // At the surface a glance down still swims level; only a steep look dives
        var glance = SwimStroke.Heading(Vector3Utils.FromYawPitch(0f, -15f), right, eyeUnder: false, forward: true,
            back: false, left: false, strafeRight: false, up: false, down: false);
        Assert.Equal(0f, glance.Y, 3);
        var dive = SwimStroke.Heading(down, right, eyeUnder: false, forward: true, back: false, left: false,
            strafeRight: false, up: false, down: false);
        Assert.True(dive.Y < 0f);

        Assert.Equal(Vector3.Zero, SwimStroke.Heading(down, right, true, false, false, false, false, false, false));
    }

    [Fact]
    public void NoInputMeansNoStroke()
    {
        var manager = Pool(out var camera);
        var keys = new ScriptedKeyboard();
        Run(camera, manager, keys, 2f);

        Assert.Equal(0, camera.SwimStrokeCount);
    }

    [Fact]
    public void SpaceSwimsUpwardAndCtrlSwimsDown()
    {
        var manager = Pool(out var up);
        var keys = new ScriptedKeyboard();
        keys.Press([Key.Space]);
        var startY = up.Position.Y;
        Run(up, manager, keys, 0.4f);
        Assert.True(up.Position.Y > startY + 0.3f);

        var manager2 = Pool(out var down);
        var keys2 = new ScriptedKeyboard();
        keys2.Press([Key.ControlLeft]);
        var startDown = down.Position.Y;
        Run(down, manager2, keys2, 0.8f);
        Assert.True(down.Position.Y < startDown - 0.3f);
    }
}
