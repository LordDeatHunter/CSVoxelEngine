using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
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
        Assert.Equal(MobUseKind.RefuseNotYours, TamingRules.Decide(camel, saddle, true, false, "bo"));
        Assert.Equal(MobUseKind.Saddle, TamingRules.Decide(camel, saddle, true, false, "ana"));

        camel.Bond!.Saddled = true;
        Assert.Equal(MobUseKind.None, TamingRules.Decide(camel, saddle, true, false, "ana"));
        Assert.Equal(MobUseKind.Mount, TamingRules.Decide(camel, 0, false, false, "ana"));
        Assert.Equal(MobUseKind.RefuseNotYours, TamingRules.Decide(camel, 0, false, false, "bo"));
        Assert.Equal(MobUseKind.Unsaddle, TamingRules.Decide(camel, 0, false, true, "ana"));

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
    public void ATamedAnimalFollowsItsOwnerAndStaysWhenTold()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var camel = Standing(manager, Deer.CamelName, 4f, 4f);
        camel.Tame("");
        var owner = PlayerAt(18f, 4f);

        Run(manager, chunks, [owner], 15f);
        var gap = new Vector2(camel.Position.X - owner.Eye.X, camel.Position.Z - owner.Eye.Z).Length();
        Assert.True(gap < TamingConfig.FollowStartBlocks, $"the camel stayed {gap} blocks from its owner");

        camel.Bond!.Staying = true;
        var before = camel.Position;
        owner.Eye = StubTarget.EyeAt(new Vector3(4f, 1f, 20f));
        Run(manager, chunks, [owner], 8f);
        Assert.True(Vector3.Distance(before, camel.Position) < TamingConfig.FollowStartBlocks,
            "a staying camel should not walk after its owner");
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
    public void ABondSurvivesASave()
    {
        var camel = Standing(NewManager(), Deer.CamelName);
        camel.Tame("ana");
        camel.Bond!.Saddled = true;
        camel.Bond.Staying = true;

        var json = JsonSerializer.Serialize(MobSaveCodec.Capture(camel, null));
        var saved = JsonSerializer.Deserialize<EntitySaveData.MobData>(json)!;
        var restored = Standing(NewManager(), Deer.CamelName);
        restored.RestoreBond(saved.Tame!.Owner!, saved.Tame.Saddled, saved.Tame.Stay);

        Assert.True(restored.IsTamed);
        Assert.True(restored.Bond!.IsOwnedBy("ana"));
        Assert.False(restored.Bond.IsOwnedBy("bo"));
        Assert.True(restored.IsSaddled);
        Assert.True(restored.Bond.Staying);
        Assert.Null(MobSaveCodec.Capture(Standing(NewManager(), Deer.CamelName), null).Tame);
    }

    [Fact]
    public void TheBondReachesAMirrorThroughItsNetFlags()
    {
        var camel = Standing(NewManager(), Deer.CamelName);
        camel.Tame("ana");
        camel.Bond!.Saddled = true;
        var mirror = Standing(NewManager(), Deer.CamelName);

        mirror.MirrorBond(camel.Bond.NetFlags, 7, 0);
        Assert.True(mirror.IsTamed);
        Assert.True(mirror.IsSaddled);
        Assert.True(mirror.Bond!.IsOwnedBy(TameBond.MirrorKey(7)));
        Assert.False(mirror.Bond.IsOwnedBy(TameBond.MirrorKey(8)));

        // A pet tamed in a singleplayer world is anybody's on every client
        mirror.MirrorBond(camel.Bond.NetFlags, TameBond.SharedOwnerId, 0);
        Assert.True(mirror.Bond.IsOwnedBy(TameBond.MirrorKey(8)));

        mirror.MirrorBond(0, 0, 0);
        Assert.False(mirror.IsTamed);
    }
}
