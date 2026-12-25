using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Player.Scenes;
using VoxelEngine.Simulation.Scenes;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Scenes;

/// <summary>Whoever is taken to a scene is given back exactly once, whatever happens to them, and its clock runs on for the
/// one who started it even when nobody watches any more.</summary>
public sealed class SceneStageTests
{
    private const float Step = 0.05f;
    private static readonly SceneShot Shot = new(Vector3.Zero, Vector3.One, Vector3.UnitX, 60f, 2f);

    private readonly SceneStage _stage = new();
    private readonly List<IMobTarget> _players = [new StubTarget(Vector3.Zero), new StubTarget(Vector3.One)];
    private readonly List<(IMobTarget Player, int Shots)> _told = [];

    public SceneStageTests() => _stage.Watching += (player, shots) => _told.Add((player, shots.Count));

    private void Run(float seconds)
    {
        for (var t = 0f; t < seconds; t += Step) _stage.Update(Step, _players);
    }

    [Fact]
    public void It_plays_every_shot_and_gives_everyone_back_at_the_end()
    {
        var scene = _stage.Play([Shot, Shot], _players, _ => true)!;
        Run(2f * Shot.Seconds - Step);
        Assert.False(scene.IsOver);
        Assert.All(_players, player => Assert.True(player.InScene));
        Run(1f);
        Assert.True(scene.IsOver);
        Assert.All(_players, player => Assert.False(player.InScene));
        foreach (var player in _players) Assert.Equal([(player, 2), (player, 0)], _told.FindAll(t => t.Player == player));
    }

    [Fact]
    public void One_who_leaves_the_world_is_let_go_and_the_clock_runs_on_without_viewers()
    {
        var gone = _players[1];
        var scene = _stage.Play([Shot], _players, _ => true)!;
        _players.Remove(gone);
        Run(Step);
        Assert.False(gone.InScene);
        _stage.Skip(_players[0]);
        Assert.Empty(scene.Viewers);
        Assert.False(scene.IsOver);
        Run(Shot.Seconds + 1f);
        Assert.True(scene.IsOver);
        Assert.Equal(4, _told.Count);
    }

    [Fact]
    public void Nobody_watches_two_scenes_and_one_for_nobody_never_begins()
    {
        Assert.Null(_stage.Play([Shot], _players, _ => false));
        var first = _stage.Play([Shot], _players, player => player == _players[0])!;
        var second = _stage.Play([Shot], _players, _ => true)!;
        Assert.Equal([_players[0]], first.Viewers);
        Assert.Equal([_players[1]], second.Viewers);
        Assert.Null(_stage.Play([Shot], _players, _ => true));
    }
}
