using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities.Taming;

/// <summary>The pet mouse and what it stands for (<see cref="TameSpec.Companion"/>).</summary>
public sealed class CompanionTests
{
    private const float Dt = 1f / 60f;
    private const string Mouse = "mouse";

    private readonly ChunkManager _chunks;
    private readonly WildlifeManager _manager;
    private readonly DropManager _drops = new();

    public CompanionTests()
    {
        TestContent.EnsureLoaded();
        _chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        _manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);
    }

    private static ushort Plank => ContentRegistry.RequireItem("plank").Id;

    private Animal Wild(float x, float z) => Assert.IsAssignableFrom<Animal>(_manager.Spawn(Mouse,
        new Vector3(x, 1f + WildlifeSpecies.HeightOf(Mouse) * 0.5f, z), spawnIn: false));

    private Animal Pet(float x, float z, string owner = "", bool staying = false)
    {
        var pet = Wild(x, z);
        pet.Tame(owner);
        pet.Bond!.Staying = staying;
        return pet;
    }

    private static StubTarget PlayerAt(float x, float z, string name = "") =>
        new(StubTarget.EyeAt(new Vector3(x, 1f, z))) { Name = name };

    private ItemDrop Lay(float x, float z, int count = 1, bool laidDown = false)
    {
        _drops.SpawnAt(Plank, new Vector3(x, 1.3f, z), Vector3.Zero, count: count, laidDown: laidDown);
        return _drops.Drops[^1];
    }

    // Nobody collects: the drops only lie there
    private void Run(IReadOnlyList<IMobTarget> targets, float seconds)
    {
        for (var t = 0f; t < seconds; t += Dt) Step(targets);
    }

    private void Step(IReadOnlyList<IMobTarget> targets)
    {
        _manager.Update(Dt, _chunks, _drops, targets);
        _drops.ReleaseOrphans(_manager.Mobs);
        _drops.Update(Dt, [], _chunks);
    }

    private bool RunUntil(System.Func<bool> done, IReadOnlyList<IMobTarget> targets, float seconds)
    {
        for (var t = 0f; t < seconds && !done(); t += Dt) Step(targets);
        return done();
    }

    private static float Gap(Vector3 a, StubTarget b) => new Vector2(a.X - b.Eye.X, a.Z - b.Eye.Z).Length();

    [Fact]
    public void ItBringsADropToItsOwnerWholeAndNeverFetchesItAgain()
    {
        var pet = Pet(9f, 8f);
        var owner = PlayerAt(8f, 8f);
        var drop = Lay(17f, 8f, count: 7);

        Assert.True(RunUntil(() => drop.IsCarried, [owner], 25f), "it never took the drop up");
        Assert.False(drop.IsTakeable);
        Assert.True(RunUntil(() => !drop.IsCarried, [owner], 25f), "it never laid the drop down");
        Run([owner], 1f);

        Assert.Contains(drop, _drops.Drops);
        Assert.Equal(7, _drops.Drops.CountOf(Plank));
        Assert.True(Gap(drop.Position, owner) < CompanionConfig.OwnerReachBlocks, "it was not laid at the owner's feet");
        Assert.True(drop.IsTakeable);

        // A pack too full to take it makes no loop, not even after the owner walked off
        var further = PlayerAt(2f, 8f);
        Assert.False(RunUntil(() => drop.IsCarried, [further], 20f), "it fetched what it had laid down");
        Assert.NotNull(pet.Bond);
    }

    [Fact]
    public void ToldToStayOrGoneItLetsGoOfWhatItCarries()
    {
        var pet = Pet(9f, 8f);
        var owner = PlayerAt(8f, 8f);
        var drop = Lay(18f, 8f);
        Assert.True(RunUntil(() => drop.IsCarried, [owner], 25f));

        pet.Bond!.Staying = true;
        Step([owner]);
        Assert.False(drop.IsCarried);
        Assert.Contains(drop, _drops.Drops);

        pet.Bond.Staying = false;
        Assert.True(RunUntil(() => drop.IsCarried, [owner], 25f), "it went on without the drop");
        // Out of the world altogether, the drop stays in it
        _drops.ReleaseOrphans([]);
        Assert.False(drop.IsCarried);
        Run([], 1f);
        Assert.True(drop.IsGrounded);
        Assert.Contains(drop, _drops.Drops);
    }

    [Fact]
    public void LeftFarBehindItTurnsUpByItsOwnerUnlessItWasToldToStay()
    {
        var following = Pet(-12f, -12f);
        var staying = Pet(-12f, -8f, staying: true);
        var left = staying.Position;
        var owner = PlayerAt(28f, 28f);

        Run([owner], CompanionConfig.CatchUpRetrySeconds + 0.5f);

        Assert.True(Gap(following.Position, owner) < CompanionConfig.RoamBlocks, "it was left behind");
        Assert.True(Vector3.Distance(left, staying.Position) < 2f, "one told to stay came anyway");
    }
}
