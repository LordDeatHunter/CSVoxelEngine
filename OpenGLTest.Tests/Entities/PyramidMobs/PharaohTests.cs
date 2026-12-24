using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using Xunit;

namespace VoxelEngine.Tests.Entities.PyramidMobs;

/// <summary>The pharaoh's fight rules, run headless through the cave manager the way the world ticks it.</summary>
public sealed class PharaohTests
{
    private const float Step = 0.05f;
    private static readonly Vector3 Throne = new(8.5f, 1f, 8.5f);

    private readonly ChunkManager _chunks;
    private readonly DropManager _drops = new();
    private readonly CaveMobManager _mobs;
    private readonly Pharaoh _pharaoh;

    public PharaohTests()
    {
        TestContent.EnsureLoaded();
        _chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        _mobs = new CaveMobManager(null, null, null, mummyType: EntityRegistry.Require(Mummy.EntityName),
            pharaohType: EntityRegistry.Require(Pharaoh.EntityName));
        _pharaoh = _mobs.SpawnPharaoh(Throne + new Vector3(0f, PyramidMobConfig.PharaohHeight * 0.5f, 0f), 0f)!;
    }

    private void Run(float seconds, List<IMobTarget> targets)
    {
        for (var t = 0f; t < seconds; t += Step) _mobs.Update(Step, _chunks, _drops, targets);
    }

    [Fact]
    public void A_seated_pharaoh_ignores_a_player_until_woken_then_comes_for_them()
    {
        var player = new StubTarget(StubTarget.EyeAt(Throne + new Vector3(9f, 0f, 0f)));
        var targets = new List<IMobTarget> { player };
        Run(3f, targets);
        Assert.True(_pharaoh.IsSeated);
        Assert.Equal(Throne.X, _pharaoh.Position.X, 2);

        _pharaoh.Wake(1);
        Run(6f, targets);
        Assert.False(_pharaoh.IsSeated);
        Assert.True(_pharaoh.Position.X > Throne.X + 1f, $"the pharaoh stayed at {_pharaoh.Position}");
    }

    [Fact]
    public void Its_boss_bar_shows_only_once_it_rises()
    {
        var near = Throne + new Vector3(4f, 0f, 0f);
        Assert.Null(BossSelection.Nearest([_pharaoh], near));
        _pharaoh.Wake(1);
        Assert.NotNull(BossSelection.Nearest([_pharaoh], near));
    }

    [Fact]
    public void Its_pool_grows_with_the_players_it_wakes_for_and_keeps_what_it_lost_seated()
    {
        var alone = _mobs.SpawnPharaoh(Throne + new Vector3(-12f, PyramidMobConfig.PharaohHeight * 0.5f, 0f), 0f)!;
        alone.Wake(1);
        _pharaoh.TakeDamage(50);
        var lost = _pharaoh.MaxHealth - _pharaoh.Health;
        _pharaoh.Wake(3);
        Assert.True(_pharaoh.MaxHealth > alone.MaxHealth);
        Assert.Equal(lost, _pharaoh.MaxHealth - _pharaoh.Health);
    }
}
