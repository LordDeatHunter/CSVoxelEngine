using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Simulation;
using VoxelEngine.Status;
using VoxelEngine.UI.Hud;
using Xunit;

namespace VoxelEngine.Tests.Entities.Taming;

/// <summary>
/// The pet mouse and what it stands for (<see cref="TameSpec.Companion"/>): nothing hurts a tamed one; it brings the drops
/// lying about to its owner whole and leaves them there, passing over what somebody left on purpose, what is in the owner's
/// own reach and what lies by another player; told to stay it lets go of what it carries; left behind it turns up again,
/// unless it was told to stay. A wild one bolts, comes for cheese and eats it off the ground.
/// </summary>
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
    private static ushort Cheese => ContentRegistry.ItemIds.Values.First(EntityRegistry.Require(Mouse).Tame!.Accepts);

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
    public void NothingHurtsATamedOne()
    {
        var pet = Pet(8f, 8f);
        pet.TakeDamage(1000);
        pet.Slay();
        StatusEffects.Apply(pet, StatusEffectRegistry.All.First(e => e.DamageShare > 0f).Name);
        Run([PlayerAt(9f, 8f)], 5f);

        Assert.False(pet.IsDead || pet.IsDying);
        Assert.Equal(pet.MaxHealth, pet.Health);
        Assert.Null(pet.AimPointFrom(pet.Position + Vector3.UnitX));

        // The same blow is the end of a wild one
        var wild = Wild(20f, 20f);
        wild.TakeDamage(1000);
        Assert.True(wild.IsDead);
    }

    [Fact]
    public void ItIsNamedUnderTheCrosshairWithoutAnyHealth()
    {
        var pet = Pet(8f, 8f);
        var eye = pet.Position + new Vector3(2f, 0f, 0f);
        Assert.Same(pet, EntityLookLabel.Pick(_manager.Mobs, eye, -Vector3.UnitX, 5f, _chunks));
        Assert.Null(EntityLookLabel.For(pet, _chunks).Bars);
        Assert.NotNull(EntityLookLabel.For(Wild(20f, 20f), _chunks).Bars);
    }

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
    public void ItPassesOverWhatIsNotItsToFetch()
    {
        var owner = PlayerAt(8f, 8f, "ana");
        var other = PlayerAt(8f, 22f, "bo");
        var lying = Lay(15f, 8f);
        var thrown = Lay(8f, 1f, laidDown: true);
        var others = Lay(8f, 20f);
        var near = Lay(9f, 8f);
        IMobTarget[] both = [owner, other];

        Assert.False(PetFetching.IsWanted(lying, owner, both), "a drop still falling is nobody's to fetch yet");
        Run([], CompanionConfig.FreshSeconds + 1f);

        Assert.True(PetFetching.IsWanted(lying, owner, both));
        Assert.False(PetFetching.IsWanted(thrown, owner, both));
        Assert.False(PetFetching.IsWanted(others, owner, both));
        Assert.True(PetFetching.IsWanted(others, owner, [owner]));
        Assert.False(PetFetching.IsWanted(near, owner, both));
    }

    [Fact]
    public void APileWithAnythingThrownAwayInItStaysThrownAway()
    {
        _drops.SpawnRestored(Plank, new Vector3(12f, 1.3f, 12f), Vector3.Zero, age: 5f);
        _drops.SpawnRestored(Plank, new Vector3(12.2f, 1.3f, 12f), Vector3.Zero, age: 5f, laidDown: true);
        _drops.MergeAndExpire(SimulationConfig.DropMergeIntervalSeconds * 2f);
        var pile = Assert.Single(_drops.Drops);
        Assert.True(pile.LaidDown);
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
    public void ItRoamsRoundItsOwnerAndKeepsUp()
    {
        var pet = Pet(9f, 8f);
        var owner = PlayerAt(8f, 8f);
        var furthest = 0f;
        for (var t = 0f; t < 30f; t += Dt)
        {
            Step([owner]);
            furthest = System.MathF.Max(furthest, Gap(pet.Position, owner));
        }
        Assert.InRange(furthest, TamingConfig.FollowStopBlocks, CompanionConfig.RoamBlocks + 2f);

        owner = PlayerAt(24f, 24f);
        Run([owner], 10f);
        Assert.True(Gap(pet.Position, owner) <= CompanionConfig.RoamBlocks + 1f, "it stayed behind");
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

    [Fact]
    public void AWildOneBoltsFromAnEmptyHand()
    {
        var mouse = Wild(8f, 8f);
        var player = PlayerAt(10f, 8f);
        Run([player], 2f);
        Assert.True(Gap(mouse.Position, player) > 4f);
    }

    [Fact]
    public void AWildOneComesForCheeseOnTheGroundAndEatsOneOfIt()
    {
        var mouse = Wild(8f, 8f);
        _drops.SpawnAt(Cheese, new Vector3(14f, 1.3f, 8f), Vector3.Zero, count: 3);
        // Somebody in play, too far off to frighten it
        var player = PlayerAt(26f, 8f);

        Assert.True(RunUntil(() => mouse.IsFedCalm, [player], 30f), "it never ate");
        Assert.Equal(2, _drops.Drops.CountOf(Cheese));
        Assert.False(mouse.IsTamed);

        // Calmed by it, it lets them walk up
        player = PlayerAt(mouse.Position.X + 2f, mouse.Position.Z);
        Run([player], 1.5f);
        Assert.True(Gap(mouse.Position, player) < 3f, "it bolted with its mouth full");
    }
}
