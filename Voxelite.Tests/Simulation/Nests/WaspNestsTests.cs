using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Nests;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Nests;

/// <summary>A paper nest and its wasps (<see cref="WaspNests"/>): they come for whoever hurt it, and no save, blow or
/// break ever makes more of them than live in it.</summary>
public sealed class WaspNestsTests
{
    private static readonly Vector3 Cell = new(8, 6, 8);

    private readonly ChunkManager _chunks;
    private readonly ushort _mouth;
    private readonly int _living;
    private readonly StubTarget _player = new(StubTarget.EyeAt(new Vector3(8.5f, 1f, 2.5f)));
    private WildlifeManager _wildlife = null!;
    private WaspNests _nests = null!;
    private bool _smoke;

    public WaspNestsTests()
    {
        TestContent.EnsureLoaded();
        _chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        _mouth = ContentRegistry.RequireBlock("wasp_nest_mouth").Id;
        _living = BlockType.ById[_mouth]!.WaspNest!.Value;
        _chunks.Chunks[Vector3.Zero].SetBlockRaw((int)Cell.X, (int)Cell.Y, (int)Cell.Z, _mouth, 0);
        Load();
    }

    // A freshly loaded world: no animals, and nests that remember nothing yet
    private void Load()
    {
        _wildlife = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require));
        _nests = new WaspNests(_wildlife.LetOutWasp, () => _wildlife.Mobs, (_, y, _) => _smoke && y == 1);
    }

    private IEnumerable<GiantWasp> Wasps => _wildlife.Mobs.OfType<GiantWasp>().Where(w => !w.IsDead && !w.IsDying);

    private void Look(double now = 0) => _nests.Update(WaspConfig.NestCheckSeconds, _chunks, [_player], now);

    private void Hit(double now = 0)
    {
        _nests.Hit(Cell, _mouth, _player.Eye);
        Look(now);
    }

    [Fact]
    public void AHurtNestSendsEveryWaspAfterWhoeverDidItUnlessSmokeKeepsThemCalm()
    {
        _smoke = true;
        Hit();
        Assert.DoesNotContain(Wasps, w => w.IsAngry);

        _smoke = false;
        Hit();
        Hit();
        Assert.Equal(_living, Wasps.Count());
        Assert.All(Wasps, w => Assert.Same(_player, w.Quarry));
    }

    [Fact]
    public void ASaveNeitherBringsDeadWaspsBackNorDoublesTheLivingOnes()
    {
        Hit();
        Wasps.First().TakeDamage(100000);
        var saved = _nests.Capture(now: 0);

        Load();
        _nests.Restore(saved);
        Hit();
        Hit();
        Assert.Equal(_living - 1, Wasps.Count());

        // The dead one is replaced in time
        Hit(WaspConfig.NestRefillSeconds + 1);
        Assert.Equal(_living, Wasps.Count());
    }

    [Fact]
    public void ABrokenNestsWaspsLoseTheirHomeAtOnceAndNoMoreComeOut()
    {
        Hit();
        _chunks.Chunks[Vector3.Zero].SetBlockRaw((int)Cell.X, (int)Cell.Y, (int)Cell.Z, 0, 0);
        _nests.Hit(Cell, _mouth, _player.Eye);
        _nests.Update(0.01f, _chunks, [_player], 0);
        // Homeless ones are saved like any animal, a nest's own never
        Assert.All(Wasps, w => Assert.Null(w.Home));

        Look();
        Assert.Equal(_living, Wasps.Count());
    }
}
