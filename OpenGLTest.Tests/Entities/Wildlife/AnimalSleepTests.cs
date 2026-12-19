using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The animals' sleep, driven headless: an animal grows drowsy at its own bedtime and gets up only once the night
/// has thinned past it, lies still through the night and rises with the day, wakes to footsteps but not to a
/// sneak, wakes to a blow and then reacts as its species does, a sleeping hunter leaves a passer-by alone, a
/// flyer comes down to sleep and stays down, a mirror sleeps and wakes with the server's animal, and a species
/// whose model has no sleep clip never sleeps.
/// </summary>
public sealed class AnimalSleepTests
{
    public AnimalSleepTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private const float Night = 1f;
    private const float Day = 0f;

    // Far outside every species' notice and the sleepers' wake range
    private static StubTarget FarPlayer() => PlayerAt(60f, 8f);

    private static StubTarget PlayerAt(float x, float z) => new(StubTarget.EyeAt(new Vector3(x, 1f, z)));

    private static ChunkManager WideFloor() => MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static Animal Standing(WildlifeManager manager, string name, float x = 8f, float z = 8f) =>
        Assert.IsAssignableFrom<Animal>(
            manager.Spawn(name, new Vector3(x, 1f + WildlifeSpecies.HeightOf(name) * 0.5f, z), spawnIn: false));

    private static bool RunUntil(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets,
        float night, float seconds, System.Func<bool> done)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
        {
            manager.Update(Dt, chunks, drops, targets, night: night);
            if (done()) return true;
        }
        return false;
    }

    private static void Run(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets,
        float night, float seconds) => RunUntil(manager, chunks, targets, night, seconds, () => false);

    // The named animal, put to sleep on the floor with nobody near
    private static Animal Asleep(WildlifeManager manager, ChunkManager chunks, string name)
    {
        var animal = Standing(manager, name);
        Assert.True(RunUntil(manager, chunks, [FarPlayer()], Night, 5f, () => animal.IsAsleep),
            $"the {name} did not lie down at night");
        return animal;
    }

    [Fact]
    public void AnAnimalGrowsDrowsyAtItsBedtimeAndRisesOnlyOnceTheNightHasThinnedPastIt()
    {
        const float bedtime = 0.8f;
        var sleep = new AnimalSleep(bedtime);

        Assert.False(sleep.Tick(bedtime - 0.01f, atEase: true, disturbed: false, Dt));
        Assert.False(sleep.IsDrowsy);
        Assert.True(sleep.Tick(bedtime, atEase: true, disturbed: false, Dt));
        Assert.True(sleep.IsAsleep);

        // Just under its bedtime it sleeps on; only a night thinner by the hysteresis gets it up
        Assert.False(sleep.Tick(bedtime - WildlifeConfig.SleepWakeHysteresis * 0.5f, atEase: true, disturbed: false, Dt));
        Assert.True(sleep.IsAsleep);
        Assert.True(sleep.Tick(bedtime - WildlifeConfig.SleepWakeHysteresis * 1.5f, atEase: true, disturbed: false, Dt));
        Assert.False(sleep.IsAsleep);
        Assert.False(sleep.IsDrowsy);
    }

    [Fact]
    public void ADrowsyAnimalSleepsOnlyAtEaseAndUndisturbedAndAStartledOneStaysUpAWhile()
    {
        var sleep = new AnimalSleep(0.5f);
        Assert.False(sleep.Tick(Night, atEase: false, disturbed: false, Dt));
        Assert.False(sleep.Tick(Night, atEase: true, disturbed: true, Dt));
        Assert.True(sleep.IsDrowsy);
        Assert.True(sleep.Tick(Night, atEase: true, disturbed: false, Dt));

        // Somebody too close startles it awake, and it does not lie straight back down when they leave
        Assert.True(sleep.Tick(Night, atEase: true, disturbed: true, Dt));
        Assert.False(sleep.IsAsleep);
        Assert.False(sleep.Tick(Night, atEase: true, disturbed: false, WildlifeConfig.SleepRestlessSeconds * 0.5f));
        Assert.False(sleep.IsAsleep);
        Assert.True(sleep.Tick(Night, atEase: true, disturbed: false, WildlifeConfig.SleepRestlessSeconds));
        Assert.True(sleep.IsAsleep);
    }

    [Theory]
    [InlineData(Deer.EntityName)]
    [InlineData(Boar.EntityName)]
    [InlineData(Boar.DireEntityName)]
    [InlineData(Scorchback.EntityName)]
    [InlineData(Deer.CamelName)]
    public void AWalkerLiesStillThroughTheNightAndRisesWithTheDay(string name)
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var animal = Standing(manager, name);
        var far = FarPlayer();

        Run(manager, chunks, [far], Day, 2f);
        Assert.False(animal.IsAsleep, $"the {name} slept in broad daylight");

        Assert.True(RunUntil(manager, chunks, [far], Night, 5f, () => animal.IsAsleep), $"the {name} stayed up all night");
        var bed = animal.Position;
        var habits = animal.AttackCount;
        Run(manager, chunks, [far], Night, 20f);
        Assert.True(animal.IsAsleep);
        Assert.True(Vector3.Distance(bed, animal.Position) < 0.05f, $"the sleeping {name} wandered off");
        Assert.Equal(habits, animal.AttackCount);
        Assert.True(animal.Animation.LocalTransform("Torso").Translation.Y < -0.05f, $"the sleeping {name} still stands");

        Assert.True(RunUntil(manager, chunks, [far], Day, 1f, () => !animal.IsAsleep), $"the {name} slept into the day");
    }

    [Fact]
    public void ASleeperWakesToFootstepsButNotToASneak()
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var deer = Assert.IsType<Deer>(Asleep(manager, chunks, Deer.EntityName));

        // Inside the range a walking player wakes it from, outside the one a sneaking player does
        var reach = WildlifeConfig.SleepWakeRangeBlocks * MathUtils.Lerp(WildlifeConfig.SleepSneakWakeFactor, 1f, 0.5f);
        var eye = deer.Position + new Vector3(reach, 0f, 0f);
        var sneaking = new StubTarget(eye) { IsSneaking = true };
        Run(manager, chunks, [sneaking], Night, 3f);
        Assert.True(deer.IsAsleep, "a sneaking player woke the deer");
        Assert.False(deer.IsFleeing);

        var walking = new StubTarget(eye);
        Assert.True(RunUntil(manager, chunks, [walking], Night, 0.5f, () => !deer.IsAsleep), "footsteps beside it did not wake the deer");
        Assert.True(RunUntil(manager, chunks, [walking], Night, 0.5f, () => deer.IsFleeing), "the woken deer did not bolt");
    }

    [Fact]
    public void ABlowWakesASleeperAndItTakesItAsItsSpeciesDoes()
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var boar = Assert.IsType<Boar>(Asleep(manager, chunks, Boar.EntityName));

        boar.TakeDamage(1);
        Assert.False(boar.IsAsleep);
        Assert.True(boar.IsProvoked);

        // Angry, it does not lie back down however dark it is
        Run(manager, chunks, [FarPlayer()], Night, 2f);
        Assert.False(boar.IsAsleep);
    }

    [Fact]
    public void ASleepingHunterLeavesAPasserByAlone()
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var dire = Assert.IsType<Boar>(Asleep(manager, chunks, Boar.DireEntityName));

        // Well inside what an awake dire boar notices, outside what wakes a sleeping one
        var distance = MathUtils.Lerp(WildlifeConfig.SleepWakeRangeBlocks, WildlifeConfig.DireBoarNoticeRangeBlocks, 0.5f);
        var passerBy = PlayerAt(dire.Position.X + distance, dire.Position.Z);
        Run(manager, chunks, [passerBy], Night, 5f);
        Assert.True(dire.IsAsleep);
        Assert.False(dire.IsProvoked);

        // By day the same player is its quarry
        Assert.True(RunUntil(manager, chunks, [passerBy], Day, 3f, () => dire.IsProvoked), "an awake dire boar ignored a player it notices");
    }

    [Theory]
    [InlineData(Crow.EntityName)]
    [InlineData(Dragonfly.EntityName)]
    public void AFlyerComesDownToSleepAndStaysDownUntilMorning(string name)
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var flyer = Assert.IsAssignableFrom<FlyingAnimal>(manager.Spawn(name, new Vector3(8f, 6f, 8f), spawnIn: false));
        var far = FarPlayer();

        Assert.True(RunUntil(manager, chunks, [far], Night, 20f, () => flyer.IsAsleep), $"the {name} flew on through the night");
        Assert.True(flyer.IsPerched);

        // Its usual rest would be long over: asleep it sits on
        Run(manager, chunks, [far], Night, WildlifeConfig.FlyerPerchMaxSeconds + 5f);
        Assert.True(flyer.IsAsleep && flyer.IsPerched, $"the sleeping {name} took off in the dark");

        Assert.True(RunUntil(manager, chunks, [far], Day, 5f, () => !flyer.IsPerched), $"the {name} did not fly again by day");
    }

    [Theory]
    [InlineData(Deer.EntityName)]
    [InlineData(Boar.EntityName)]
    [InlineData(Boar.DireEntityName)]
    [InlineData(Crow.EntityName)]
    [InlineData(Dragonfly.EntityName)]
    [InlineData(Scorchback.EntityName)]
    public void AMirrorSleepsAndWakesWithTheServersAnimal(string name)
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var server = Standing(manager, name);
        var mirror = Assert.IsAssignableFrom<Animal>(
            WildlifeSpecies.Create(EntityRegistry.Require(name), server.Position, spawnIn: false));
        Assert.True(RunUntil(manager, chunks, [FarPlayer()], Night, 20f, () => server.IsAsleep), $"the {name} did not sleep");

        mirror.MirrorNetPosture(server.NetPosture);
        Assert.True(mirror.IsAsleep);
        Assert.Equal(server.Posture, mirror.Posture);
        for (var t = 0f; t < 3f; t += Dt) mirror.AnimateMirror(Dt);
        Assert.True(mirror.Animation.LocalTransform("Torso").Translation.Y < -0.05f, $"the mirrored {name} did not lie down");

        server.TakeDamage(1);
        mirror.MirrorNetPosture(server.NetPosture);
        Assert.False(mirror.IsAsleep);
        Assert.Equal(server.Posture, mirror.Posture);
    }

    [Fact]
    public void ANapLiesAnAnimalDownByDayUntilItIsOverAndAStartleEndsIt()
    {
        var sleep = new AnimalSleep(0.8f);
        sleep.Nap(2f);
        Assert.True(sleep.IsNapping);
        Assert.False(sleep.Tick(Day, atEase: false, disturbed: false, Dt));
        Assert.True(sleep.Tick(Day, atEase: true, disturbed: false, Dt));
        Assert.True(sleep.IsAsleep);
        Assert.False(sleep.IsDrowsy);

        // It rests out its nap, then gets up although nothing disturbed it
        Assert.False(sleep.Tick(Day, atEase: true, disturbed: false, 1f));
        Assert.True(sleep.IsAsleep);
        Assert.True(sleep.Tick(Day, atEase: true, disturbed: false, 1.5f));
        Assert.False(sleep.IsAsleep);
        Assert.False(sleep.IsNapping);

        // Startled out of a nap it does not lie straight back down
        sleep.Nap(30f);
        Assert.True(sleep.Tick(Day, atEase: true, disturbed: false, Dt));
        Assert.True(sleep.Rouse());
        Assert.False(sleep.IsNapping);
        Assert.False(sleep.Tick(Day, atEase: true, disturbed: false, Dt));
    }

    [Fact]
    public void AGrazerThatRestsByDayLiesDownLeftAloneAndOneThatDoesNotNeverDoes()
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var camel = Assert.IsType<Deer>(Standing(manager, Deer.CamelName, 8f, 8f));
        var deer = Assert.IsType<Deer>(Standing(manager, Deer.EntityName, 40f, 40f));
        Assert.True(Deer.TuningOf(camel.Kind).RestShare > 0f);
        Assert.Equal(0f, Deer.TuningOf(deer.Kind).RestShare);

        // Its habits roll a rest often enough that a few minutes alone always hold one; the deer only grazes
        var deerLay = false;
        Assert.True(RunUntil(manager, chunks, [FarPlayer()], Day, 600f, () =>
        {
            deerLay |= deer.IsAsleep;
            return camel.IsAsleep;
        }), "the camel never rested by day");
        Assert.False(deerLay, "the deer lay down in broad daylight");
        Assert.True(camel.IsNapping);

        // A blow gets it up and running like any of the deer's kin
        camel.TakeDamage(1);
        Assert.False(camel.IsAsleep);
        Assert.True(camel.IsFleeing);
    }

    [Fact]
    public void AnAnimalNappingByDayGetsUpWhenItsRestIsOver()
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var camel = Standing(manager, Deer.CamelName);
        camel.Nap(3f);
        Assert.True(RunUntil(manager, chunks, [FarPlayer()], Day, 2f, () => camel.IsAsleep), "the camel did not lie down");
        Assert.True(RunUntil(manager, chunks, [FarPlayer()], Day, 4f, () => !camel.IsAsleep), "the camel slept on");
    }

    [Fact]
    public void ASpeciesWhoseModelHasNoSleepClipNeverSleeps()
    {
        var sleepless = WildlifeSpecies.Names.Select(EntityRegistry.Require)
            .Where(type => type.Model.Animations.All(clip => clip.Name != Animal.SleepClip)).ToList();
        Assert.NotEmpty(sleepless);

        foreach (var type in sleepless)
        {
            var animal = WildlifeSpecies.Create(type, new Vector3(8f, 3f, 8f), spawnIn: false)!;
            for (var i = 0; i < 120; i++) animal.TickSleep(Night, [], Dt);
            Assert.False(animal.IsAsleep, $"the {type.Name} has no sleep clip to lie in");
            Assert.False(animal.IsDrowsy);

            // Its posture byte is all its own: the sleep bit is not carved out of it
            Assert.Equal(animal.Posture, animal.NetPosture);
        }
    }

    [Fact]
    public void ASleepingAnimalMakesNoCalls()
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var boar = Asleep(manager, chunks, Boar.EntityName);

        Assert.Null(WildlifeCalls.NearestWithin(manager.Mobs, WildlifeKind.Boar, boar.Position, 8f));
        boar.TakeDamage(1);
        Assert.Equal(boar.Position, WildlifeCalls.NearestWithin(manager.Mobs, WildlifeKind.Boar, boar.Position, 8f));
    }
}
