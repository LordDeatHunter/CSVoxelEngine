using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using Xunit;
using TamingRules = VoxelEngine.Entities.Taming.Taming;

namespace VoxelEngine.Tests.Entities.Taming;

/// <summary>
/// Taming, headless: only an animal's own food tames it and a tamed one is fed only when hurt; a saddle goes only on a
/// tamed mount of the player's and a rider only on a saddled one; a dragonfly shown raw meat hovers and does not bite
/// until it is hurt, and a tamed one never bites anyone; a tamed animal is set aside whole (never faded) when it leaves
/// play, stays out of the natural caps, and its bond survives a save.
/// </summary>
public sealed class TamingTests
{
    private const float Dt = 1f / 60f;

    public TamingTests() => TestContent.EnsureLoaded();

    private static ushort Item(string name) => ContentRegistry.RequireItem(name).Id;

    private static WildlifeManager NewManager(MobCaps? caps = null) =>
        new(WildlifeSpecies.Names.Select(EntityRegistry.Require), caps);

    private static Animal Standing(WildlifeManager manager, string name, float x = 8f, float z = 8f) =>
        Assert.IsAssignableFrom<Animal>(manager.Spawn(name,
            new Vector3(x, 1f + WildlifeSpecies.HeightOf(name) * 0.5f, z), spawnIn: false));

    private static StubTarget PlayerAt(float x, float z) => new(StubTarget.EyeAt(new Vector3(x, 1f, z)));

    private static void Run(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float seconds)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
            manager.Update(Dt, chunks, drops, targets);
    }

    // The food each tameable kind takes and one it does not, read from its own tame spec
    private static (ushort Food, ushort Other) FoodsOf(Animal animal)
    {
        var spec = animal.Type.Tame!;
        var all = ContentRegistry.ItemIds.Values.ToList();
        return (all.First(spec.Accepts), all.First(id => !spec.Accepts(id) && id != Item(MountItems.SaddleItem)));
    }

    [Theory]
    [InlineData(Deer.CamelName)]
    [InlineData(Dragonfly.EntityName)]
    [InlineData(Deer.CowName)]
    [InlineData(Deer.GoatName)]
    [InlineData(Boar.BuffaloName)]
    public void OnlyItsOwnFoodTamesAnAnimal(string name)
    {
        var animal = Standing(NewManager(), name);
        var (food, other) = FoodsOf(animal);

        Assert.Equal(MobUseKind.None, TamingRules.Decide(animal, other, false, false, ""));
        Assert.Equal(MobUseKind.Feed, TamingRules.Decide(animal, food, false, false, ""));

        // A roll above the chance only feeds it; one under it tames it to the feeder
        Assert.Equal(FeedResult.Fed, TamingRules.Feed(animal, 1f, "ana"));
        Assert.False(animal.IsTamed);
        Assert.True(animal.IsFedCalm);
        Assert.Equal(FeedResult.Tamed, TamingRules.Feed(animal, 0f, "ana"));
        Assert.True(animal.IsTamed);
        Assert.True(animal.Bond!.IsOwnedBy("ana"));
        Assert.False(animal.Bond.IsOwnedBy("bo"));

        // Tamed and whole, its food is no use to it; hurt, it mends on it
        Assert.Equal(MobUseKind.None, TamingRules.Decide(animal, food, false, false, "ana"));
        animal.TakeDamage(3);
        Assert.Equal(MobUseKind.Feed, TamingRules.Decide(animal, food, false, false, "ana"));
        var hurt = animal.Health;
        Assert.Equal(FeedResult.Mended, TamingRules.Feed(animal, 0f, "ana"));
        Assert.True(animal.Health > hurt);
    }

    [Fact]
    public void ADragonflyTakesEveryRawMeatButNoFish()
    {
        var spec = EntityRegistry.Require(Dragonfly.EntityName).Tame!;
        var meats = ContentRegistry.ItemIds.Values.Where(id => ContentRegistry.IsInTag("raw_meat", id)).ToList();
        Assert.NotEmpty(meats);
        Assert.All(meats, id => Assert.True(spec.Accepts(id)));
        Assert.All(new[] { "raw_cod", "raw_trout", "raw_catfish" }.Where(ContentRegistry.ItemIds.ContainsKey),
            fish => Assert.False(spec.Accepts(Item(fish))));
    }

    [Fact]
    public void AWildMountRefusesTheSaddleAndNoOneRidesWithoutOne()
    {
        var camel = Standing(NewManager(), Deer.CamelName);
        var saddle = Item(MountItems.SaddleItem);

        Assert.Equal(MobUseKind.RefuseUntamed, TamingRules.Decide(camel, saddle, true, false, ""));
        Assert.Equal(MobUseKind.None, TamingRules.Decide(camel, 0, false, false, ""));

        camel.Tame("ana");
        // Tamed but bare: an empty hand only tells it to stay, never mounts
        Assert.Equal(MobUseKind.ToggleStay, TamingRules.Decide(camel, 0, false, false, "ana"));
        Assert.Equal(MobUseKind.ToggleStay, TamingRules.Decide(camel, 0, false, true, "ana"));
        Assert.Equal(MobUseKind.RefuseNotYours, TamingRules.Decide(camel, saddle, true, false, "bo"));
        Assert.Equal(MobUseKind.Saddle, TamingRules.Decide(camel, saddle, true, false, "ana"));

        camel.Bond!.Saddles = 1;
        Assert.Equal(MobUseKind.Mount, TamingRules.Decide(camel, 0, false, false, "ana"));
        Assert.Equal(MobUseKind.RefuseNotYours, TamingRules.Decide(camel, 0, false, false, "bo"));
        // One saddle does for every seat: another in hand just rides
        Assert.Equal(MobUseKind.Mount, TamingRules.Decide(camel, saddle, true, false, "ana"));

        // A crouched click takes a saddle off whatever is in hand, ahead of a saddling or a feeding, for its owner only
        var (food, other) = FoodsOf(camel);
        Assert.Equal(MobUseKind.Unsaddle, TamingRules.Decide(camel, 0, false, true, "ana"));
        Assert.Equal(MobUseKind.Unsaddle, TamingRules.Decide(camel, saddle, true, true, "ana"));
        Assert.Equal(MobUseKind.Unsaddle, TamingRules.Decide(camel, food, false, true, "ana"));
        Assert.Equal(MobUseKind.Unsaddle, TamingRules.Decide(camel, other, false, true, "ana"));
        Assert.Equal(MobUseKind.RefuseNotYours, TamingRules.Decide(camel, other, false, true, "bo"));
        // ...and never while somebody sits on it
        camel.Bond.Seat(1, 5);
        Assert.Equal(MobUseKind.RefuseRidden, TamingRules.Decide(camel, other, false, true, "ana"));

        // A mount that is not one (a tamed dragonfly is one; a deer is not tameable at all) never takes a saddle
        var deer = Standing(NewManager(), Deer.EntityName);
        Assert.Equal(MobUseKind.None, TamingRules.Decide(deer, saddle, true, false, ""));
    }

    [Fact]
    public void RawMeatHoldsAWildDragonflyOffUntilItIsHurt()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var dragonfly = Assert.IsType<Dragonfly>(manager.Spawn(Dragonfly.EntityName, new Vector3(8f, 6f, 8f), spawnIn: false));
        var player = PlayerAt(11f, 8f);
        player.HeldItem = FoodsOf(dragonfly).Food;

        Run(manager, chunks, [player], 12f);
        Assert.Equal(0, player.DamageTaken);
        Assert.True(Vector3.Distance(dragonfly.Position, player.Eye) < TamingConfig.LureHoldBlocks + 2f,
            "a lured dragonfly should hover by the meat");

        dragonfly.TakeDamage(1);
        Run(manager, chunks, [player], 12f);
        Assert.True(player.DamageTaken > 0, "a hurt dragonfly should no longer be held off by meat");
    }

    [Fact]
    public void ATamedDragonflyNeverBitesAnyone()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var dragonfly = Assert.IsType<Dragonfly>(manager.Spawn(Dragonfly.EntityName, new Vector3(8f, 6f, 8f), spawnIn: false));
        dragonfly.Tame("ana");
        var owner = PlayerAt(11f, 8f);
        owner.Name = "ana";
        var stranger = PlayerAt(8f, 11f);
        stranger.Name = "bo";

        Assert.False(dragonfly.Heeds([owner, stranger]));
        Run(manager, chunks, [owner, stranger], 15f);
        Assert.Equal(0, owner.DamageTaken + stranger.DamageTaken);
    }

    [Fact]
    public void ATamedAnimalStaysWhereItIsUntilToldToFollow()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var camel = Standing(manager, Deer.CamelName, 4f, 4f);
        camel.Tame("");
        var owner = PlayerAt(18f, 4f);

        var before = camel.Position;
        Run(manager, chunks, [owner], 8f);
        Assert.True(Vector3.Distance(before, camel.Position) < TamingConfig.FollowStopBlocks,
            "a tamed camel should not walk after its owner unasked");

        camel.Bond!.Staying = false;
        Run(manager, chunks, [owner], 15f);
        var gap = new Vector2(camel.Position.X - owner.Eye.X, camel.Position.Z - owner.Eye.Z).Length();
        Assert.True(gap < TamingConfig.FollowStartBlocks, $"the camel stayed {gap} blocks from its owner");
    }

    [Theory]
    [InlineData(Deer.CamelName)]
    [InlineData(Deer.CowName)]
    [InlineData(Deer.GoatName)]
    [InlineData(Boar.BuffaloName)]
    [InlineData(SkittishCritter.MouseName)]
    public void AStayingAnimalSettlesInItsPoseByDayUntilItIsWanted(string name)
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var animal = Standing(manager, name, 4f, 4f);
        var wild = Standing(manager, name, 12f, 12f);
        var standing = animal.Animation.LocalTransform("Torso");
        animal.Tame("");
        var owner = PlayerAt(6f, 4f);

        // Its owner beside it does not get it up, as they would wake a sleeping one
        Run(manager, chunks, [owner], 5f);
        Assert.True(animal.Bond!.Settled, $"the {name} never settled");
        Assert.False(animal.IsAsleep);
        Assert.NotEqual(standing, animal.Animation.LocalTransform("Torso"));
        Assert.False(wild.IsAsleep);

        // A mirror takes the pose from the bond alone
        var mirror = Standing(NewManager(), name);
        mirror.MirrorBond(new NetBond(animal.Bond.NetFlags, TameBond.SharedOwnerId, 0, null, 1f));
        for (var t = 0f; t < 3f; t += Dt) mirror.AnimateMirror(Dt);
        Assert.NotEqual(standing, mirror.Animation.LocalTransform("Torso"));

        animal.Bond.Staying = false;
        Run(manager, chunks, [owner], 0.1f);
        Assert.False(animal.Bond.Settled);
    }

    [Fact]
    public void ASettledMountGetsUpForARiderAndSettlesAgainWithoutOne()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var camel = Standing(manager, Deer.CamelName, 4f, 4f);
        camel.Tame("");
        var owner = PlayerAt(6f, 4f);
        Run(manager, chunks, [owner], 5f);
        Assert.True(camel.Bond!.Settled);

        camel.Bond.Seat(1, 0);
        Run(manager, chunks, [owner], 0.1f);
        Assert.False(camel.Bond.Settled, "it carried a passenger lying down");
        camel.Bond.UnseatAll();
        Run(manager, chunks, [owner], 5f);
        Assert.True(camel.Bond.Settled);

        // Steered, it is up from the first step
        camel.Bond.Seat(0, 0);
        camel.Carry(camel.Position, Vector3.Zero, 0f, true);
        Assert.False(camel.Bond.Settled);
    }

    [Fact]
    public void AStayingDragonflyKeepsItsPerch()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var dragonfly = Assert.IsType<Dragonfly>(manager.Spawn(Dragonfly.EntityName, new Vector3(8f, 3f, 8f), spawnIn: false));
        dragonfly.Tame("");
        Run(manager, chunks, [PlayerAt(10f, 8f)], 15f);
        Assert.True(dragonfly.IsPerched);
        Assert.False(dragonfly.Bond!.Settled);
    }

    [Fact]
    public void AFollowingAnimalLeftBehindNeverTurnsUpBesideItsOwner()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var camel = Standing(manager, Deer.CamelName, 4f, 4f);
        camel.Tame("");
        camel.Bond!.Staying = false;

        // Fifty blocks off, a second of walking brings it no more than a second of walking closer
        var before = camel.Position;
        Run(manager, chunks, [PlayerAt(54f, 4f)], 1f);
        Assert.True(Vector3.Distance(before, camel.Position) < 10f, "the camel jumped to its owner");
    }

    [Fact]
    public void ATamedAnimalLeavingPlayIsSetAsideWholeAndLeftOutOfTheNaturalCaps()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var wild = Standing(manager, Deer.CamelName, 4f, 4f);
        var pet = Standing(manager, Deer.CamelName, 8f, 8f);
        pet.Tame("");
        Assert.Equal(1, manager.LivingKept);

        var parked = new List<Animal>();
        manager.ParkTamed = parked.Add;
        Run(manager, chunks, [PlayerAt(4000f, 4000f)], 1f);

        Assert.Equal([pet], parked);
        Assert.False(pet.IsDying);
        Assert.DoesNotContain(pet, manager.Mobs);
        Assert.True(wild.IsDying || !manager.Mobs.Contains(wild), "a wild animal out of play should fade");
    }

    [Fact]
    public void OnlyTheOwnerAndTheirGroupSteerAndOthersRideBehindOnlyWhileOneOfThemDoes()
    {
        var camel = Standing(NewManager(), Deer.CamelName);
        var spec = camel.Type.Mount!;
        Assert.True(spec.SeatCount >= 2, "the camel should carry two");
        camel.Tame("ana");
        var bond = camel.Bond!;

        // Bare, it carries nobody
        Assert.Equal(-1, TamingRules.SeatFor(bond, spec, maySteer: true));

        // One saddle opens both seats: the front its owner's, the one behind a stranger's only once the owner sits in front
        bond.Saddles = 1;
        Assert.Equal(0, TamingRules.SeatFor(bond, spec, maySteer: true));
        Assert.Equal(-1, TamingRules.SeatFor(bond, spec, maySteer: false));
        Assert.Equal(MobUseKind.RefuseNotYours, TamingRules.Decide(camel, 0, false, false, "bo"));
        // The owner's group rides it alone too, but only the owner takes the saddle off
        Assert.Equal(MobUseKind.Mount, TamingRules.Decide(camel, 0, false, false, "bo", inGroup: true));
        Assert.Equal(MobUseKind.RefuseNotYours, TamingRules.Decide(camel, 0, false, true, "bo", inGroup: true));
        bond.Seat(0, 1);
        Assert.Equal(1, TamingRules.SeatFor(bond, spec, maySteer: false));
        Assert.Equal(MobUseKind.Mount, TamingRules.Decide(camel, 0, false, false, "bo"));
        bond.Seat(1, 2);
        Assert.Equal(-1, TamingRules.SeatFor(bond, spec, maySteer: false));
        Assert.True(camel.IsDriven);

        // The owner gets off: the one behind keeps its seat but never steers, and cannot move up; the owner can
        bond.Unseat(0);
        Assert.False(camel.IsDriven);
        Assert.True(camel.IsRidden);
        Assert.Equal(1, bond.SeatOf(2));
        Assert.Equal(-1, TamingRules.SeatFor(bond, spec, maySteer: false));
        Assert.Equal(0, TamingRules.SeatFor(bond, spec, maySteer: true));
    }

    [Fact]
    public void ADeadMountDropsEverySaddleItWore()
    {
        var manager = NewManager();
        var camel = Standing(manager, Deer.CamelName);
        camel.Tame("ana");
        camel.Bond!.Saddles = camel.Type.Mount!.SeatCount;
        var drops = new DropManager();
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        camel.TakeDamage(camel.MaxHealth * 10);
        for (var t = 0f; t < 5f; t += Dt) manager.Update(Dt, chunks, drops, []);
        var saddle = Item(MountItems.SaddleItem);
        Assert.Equal(camel.Type.Mount.SeatCount, drops.Drops.CountOf(saddle));
    }

    [Fact]
    public void ABondSurvivesASave()
    {
        var camel = Standing(NewManager(), Deer.CamelName);
        camel.Tame("ana");
        camel.Bond!.Saddles = camel.Type.Mount!.SeatCount;
        camel.Bond.Staying = true;

        var json = JsonSerializer.Serialize(MobSaveCodec.Capture(camel, null));
        var saved = JsonSerializer.Deserialize<EntitySaveData.MobData>(json)!;
        var restored = Standing(NewManager(), Deer.CamelName);
        restored.RestoreBond(saved.Tame!.Owner!, saved.Tame.SaddleCount(), saved.Tame.Stay);
        Assert.Equal(camel.Bond.Saddles, restored.Bond!.Saddles);

        Assert.True(restored.IsTamed);
        Assert.True(restored.Bond!.IsOwnedBy("ana"));
        Assert.False(restored.Bond.IsOwnedBy("bo"));
        Assert.True(restored.IsSaddled);
        Assert.True(restored.Bond.Staying);
        Assert.Null(MobSaveCodec.Capture(Standing(NewManager(), Deer.CamelName), null).Tame);
    }

    [Fact]
    public void ASaveFromBeforeTwoSeatsKeepsItsOneSaddle()
    {
        // A file of the one-saddle days names only "Saddled"
        var old = JsonSerializer.Deserialize<EntitySaveData.TameData>("""{ "Owner": "ana", "Saddled": true, "Stay": false }""")!;
        var restored = Standing(NewManager(), Deer.CamelName);
        restored.RestoreBond(old.Owner!, old.SaddleCount(), old.Stay);
        Assert.Equal(1, restored.Bond!.Saddles);
        Assert.True(restored.IsSaddled);
    }

    [Fact]
    public void TheBondReachesAMirrorThroughItsNetFlags()
    {
        var camel = Standing(NewManager(), Deer.CamelName);
        camel.Tame("ana");
        camel.Bond!.Saddles = 1;
        var mirror = Standing(NewManager(), Deer.CamelName);

        mirror.MirrorBond(new NetBond(camel.Bond.NetFlags, 7, (byte)camel.Bond.Saddles, [0, 0], 1f));
        Assert.True(mirror.IsTamed);
        Assert.True(mirror.IsSaddled);
        Assert.True(mirror.Bond!.IsOwnedBy(TameBond.MirrorKey(7)));
        Assert.False(mirror.Bond.IsOwnedBy(TameBond.MirrorKey(8)));

        // A pet tamed in a singleplayer world is anybody's on every client
        mirror.MirrorBond(new NetBond(camel.Bond.NetFlags, TameBond.SharedOwnerId, 1, null, 1f));
        Assert.True(mirror.Bond.IsOwnedBy(TameBond.MirrorKey(8)));

        mirror.MirrorBond(default);
        Assert.False(mirror.IsTamed);
    }
}
