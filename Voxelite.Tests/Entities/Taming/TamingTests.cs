using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Dinosaurs;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using Xunit;
using TamingRules = VoxelEngine.Entities.Taming.Taming;

namespace VoxelEngine.Tests.Entities.Taming;

/// <summary>Taming, headless.</summary>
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
    [InlineData(Deer.OstrichName)]
    [InlineData(Deer.GoatName)]
    [InlineData(Boar.BuffaloName)]
    [InlineData(Boar.MooseName)]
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
    public void TheChestsOfAMountAreSavedWithItAndSpillOnceWhenItDies()
    {
        var item = Item("hide");
        var manager = NewManager();
        var carrier = Standing(manager, Triceratops.EntityName);
        var spec = carrier.Type.Mount!.Chests!;
        carrier.Tame("ana");
        carrier.Bond!.Chests = new ChestState(spec.Slots);
        carrier.Bond.Chests.Set(3, new ChestSlot(item, 60, null));
        // Whoever would take the chests off has to empty them first
        Assert.Equal(MobUseKind.RefusePacked, TamingRules.Decide(carrier, 0, false, true, "ana", atChests: true));

        var json = JsonSerializer.Serialize(MobSaveCodec.Capture(carrier, null));
        var saved = JsonSerializer.Deserialize<EntitySaveData.MobData>(json)!;
        var lost = new List<string>();
        var chests = ChestSaveCodec.Import(saved.Tame!.Chests!, lost);
        Assert.Empty(lost);
        var restored = Standing(manager, Triceratops.EntityName, 4f, 4f);
        restored.RestoreBond(saved.Tame!.Owner!, saved.Tame.SaddleCount(), saved.Tame.Stay, chests);
        Assert.Equal(new ChestSlot(item, 60, null), restored.Bond!.Chests![3]);
        manager.Mobs.Single(m => m == carrier).Bond!.Chests = null;

        // The dead one's go once, contents and chest, and its corpse has none left to save
        var drops = new DropManager();
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        restored.TakeDamage(restored.MaxHealth * 10);
        for (var t = 0f; t < 5f; t += Dt) manager.Update(Dt, chunks, drops, []);
        // Beside the few hides of its own
        Assert.InRange(drops.Drops.CountOf(item), 60, 60 + 8);
        Assert.Equal(1, drops.Drops.CountOf(spec.Item));
        Assert.Null(restored.Bond.Chests);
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
