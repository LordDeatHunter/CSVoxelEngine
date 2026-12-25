using System;
using System.Numerics;
using VoxelEngine.Player.Scenes;
using Xunit;

namespace VoxelEngine.Tests.Player.Scenes;

/// <summary>A scene's camera runs by its own clock: it takes the player before the view changes, gives them back only once
/// the view is theirs again, never shows the change itself, and ends whether or not anybody stops it.</summary>
public sealed class SceneCameraTests
{
    private const float Step = 0.01f;
    private static readonly SceneShot Shot = new(new Vector3(0f, 2f, 8f), new Vector3(0f, 2f, 6f), new Vector3(0f, 2f, 0f), 60f, 3f);

    // Runs the scene to its end, checking every frame, and returns how long it held the player
    private static float Run(SceneCamera scene, float stopAt)
    {
        scene.Show([Shot]);
        float held = 0f, time = 0f;
        var viewing = scene.IsViewing;
        while (scene.IsActive && time < 60f)
        {
            Assert.True(!scene.IsViewing || scene.HoldsPlayer, "the player plays on while the screen shows the scene");
            if (scene.HoldsPlayer) held += Step;
            if (time >= stopAt) scene.Show([]);
            var before = scene.Black;
            scene.Update(Step);
            time += Step;
            if (scene.IsViewing != viewing)
                Assert.True(MathF.Max(before, scene.Black) > 0.9f, "the view changed in sight");
            viewing = scene.IsViewing;
        }
        Assert.False(scene.IsActive);
        Assert.False(scene.HoldsPlayer);
        return held;
    }

    [Fact]
    public void It_ends_by_itself_and_a_stop_only_ends_it_sooner()
    {
        var whole = Run(new SceneCamera(), float.PositiveInfinity);
        var stopped = Run(new SceneCamera(), 1f);
        var stoppedAtOnce = Run(new SceneCamera(), 0f);
        Assert.InRange(whole, Shot.Seconds, Shot.Seconds + 1f);
        Assert.True(stoppedAtOnce <= stopped && stopped < whole, $"{stoppedAtOnce}, {stopped}, {whole}");
    }

    [Fact]
    public void Its_shots_follow_each_other_in_sight_and_a_look_that_moves_ends_on_its_goal()
    {
        var scene = new SceneCamera();
        var second = new SceneShot(new Vector3(40f, 9f, 0f), new Vector3(40f, 9f, 0f), new Vector3(0f, 9f, 0f), 40f, 2f, new Vector3(40f, 9f, 50f));
        scene.Show([Shot, second]);
        var sawFirst = false;
        for (var t = 0f; t < Shot.Seconds + second.Seconds - 2f * Step; t += Step)
        {
            if (scene.IsViewing && scene.Fov == Shot.Fov) sawFirst = true;
            if (scene.Fov == second.Fov) Assert.True(scene.IsViewing && scene.Black < 1f && Vector3.Distance(scene.Eye, second.From) < 0.01f);
            scene.Update(Step);
        }
        Assert.True(sawFirst);
        Assert.Equal(second.Fov, scene.Fov);
        Assert.True(Vector3.Dot(scene.Direction, Vector3.UnitZ) > 0.99f, $"it looks along {scene.Direction}");
    }
}
