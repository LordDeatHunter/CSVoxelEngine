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
        scene.Play(Shot);
        float held = 0f, time = 0f;
        var viewing = scene.IsViewing;
        while (scene.IsActive && time < 60f)
        {
            Assert.True(!scene.IsViewing || scene.HoldsPlayer, "the player plays on while the screen shows the scene");
            if (scene.HoldsPlayer) held += Step;
            if (time >= stopAt) scene.Stop();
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
}
