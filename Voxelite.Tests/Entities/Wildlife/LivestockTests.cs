using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The animals a player keeps, while still wild: each comes for its own food in a player's hand and stops short of them,
/// and turns away from it once wronged; a wronged cow or goat bolts, a wronged buffalo goes for whoever did it however near
/// somebody else stands, and lets it go in the end. Food wins one over in stages (<see cref="FoodTrust"/>): it bolts from
/// whoever comes at it too fast while it is wary, forgets it once left alone, and lets a sneaking one walk up.
/// </summary>
public sealed class LivestockTests
{
    private const float Dt = 1f / 60f;

    public LivestockTests() => TestContent.EnsureLoaded();

    private static ChunkManager Ground() => MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);

    private static (WildlifeManager Manager, Animal Animal) Wild(string name, float x = 8f, float z = 8f)
    {
        var manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);
        var at = new Vector3(x, 1f + WildlifeSpecies.HeightOf(name) * 0.5f, z);
        return (manager, Assert.IsAssignableFrom<Animal>(manager.Spawn(name, at, spawnIn: false)));
    }

    private static StubTarget PlayerAt(float x, float z, ushort held = 0) =>
        new(StubTarget.EyeAt(new Vector3(x, 1f, z))) { HeldItem = held };

    private static ushort FoodOf(Animal animal) => ContentRegistry.ItemIds.Values.First(animal.Type.Tame!.Accepts);

    private static float Gap(Animal animal, StubTarget player) =>
        new Vector2(animal.Position.X - player.Eye.X, animal.Position.Z - player.Eye.Z).Length();

    private static void Run(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float seconds)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt) manager.Update(Dt, chunks, drops, targets);
    }

    // Every biome whose spawn roll can pick the species at noon, on ordinary ground or up in the mountains
    private static Biome[] HomesOf(WildlifeKind kind, bool highland) => Enum.GetValues<Biome>()
        .Where(biome => Enumerable.Range(0, 1000).Any(i =>
            WildlifeSpawnRules.Pick(biome, nearWater: false, i / 1000f, _ => true, highland)?.Kind == kind))
        .ToArray();

    [Fact]
    public void EachOneSpawnsInItsOwnCountryAndTheGoatComesDownOnlyInTheTaiga()
    {
        Assert.Equal([Biome.Forest, Biome.Steppe], HomesOf(WildlifeKind.Cow, highland: false).Order());
        Assert.Equal([Biome.Frozen], HomesOf(WildlifeKind.Buffalo, highland: false));
        Assert.Equal([Biome.Taiga], HomesOf(WildlifeKind.MountainGoat, highland: false));
        Assert.Equal([Biome.Taiga], HomesOf(WildlifeKind.Moose, highland: false));
        Assert.Equal([Biome.Savanna], HomesOf(WildlifeKind.Ostrich, highland: false));
        Assert.True(HomesOf(WildlifeKind.MountainGoat, highland: true).Length > 1);
    }

    [Theory]
    [InlineData(Deer.CowName)]
    [InlineData(Deer.GoatName)]
    [InlineData(Boar.BuffaloName)]
    [InlineData("mouse")]
    [InlineData(Deer.OstrichName)]
    [InlineData(Boar.MooseName)]
    public void AWildOneComesForItsFoodAndStopsShortOfWhoeverHoldsIt(string name)
    {
        var (manager, animal) = Wild(name);
        var player = PlayerAt(16f, 8f, FoodOf(animal));

        Run(manager, Ground(), [player], 15f);

        Assert.InRange(Gap(animal, player), animal.BodyHalfExtent, TamingConfig.LureStopBlocks + 2f);
        Assert.Equal(0, player.DamageTaken);
    }

    [Theory]
    [InlineData(Deer.CowName)]
    [InlineData(Deer.GoatName)]
    [InlineData(Boar.BuffaloName)]
    [InlineData("mouse")]
    [InlineData(Dragonfly.EntityName)]
    public void AWaryOneBoltsFromARushAndTrustsAgainOnceLeftAlone(string name)
    {
        var (manager, animal) = Wild(name, 16f);
        var chunks = Ground();
        var player = PlayerAt(21f, 8f, FoodOf(animal));

        Run(manager, chunks, [player], 0.2f);
        Assert.Equal(FoodMood.Wary, animal.FoodMood);
        player.Velocity = new Vector3(-PlayerPhysics.BaseSpeed, 0f, 0f);
        Run(manager, chunks, [player], TamingConfig.SpookReactSeconds + 0.2f);
        Assert.Equal(FoodMood.Spooked, animal.FoodMood);
        player.Velocity = Vector3.Zero;
        var before = Gap(animal, player);
        Run(manager, chunks, [player], 1f);
        Assert.True(Gap(animal, player) > before + 1f, "it should run from whoever rushed it");

        // Left alone it is plainly wild again, and the food wins it over from the start
        player.Eye += new Vector3(40f, 0f, 0f);
        Run(manager, chunks, [player], TamingConfig.SpookCalmSeconds + 0.5f);
        Assert.Equal(FoodMood.None, animal.FoodMood);
        player.Eye = StubTarget.EyeAt(new Vector3(animal.Position.X + 5f, 1f, animal.Position.Z));
        Run(manager, chunks, [player], 0.2f);
        Assert.Equal(FoodMood.Wary, animal.FoodMood);
        Assert.Equal(0, player.DamageTaken);
    }

    [Theory]
    [InlineData(Deer.GoatName, 8f)]
    // From outside the range it bolts at: the food has to be seen first
    [InlineData(Deer.OstrichName, 13f)]
    public void ASneakingHolderWinsItAndTheFoodPutAwayLosesItAfterAMoment(string name, float from)
    {
        var (manager, goat) = Wild(name);
        var chunks = Ground();
        var food = FoodOf(goat);
        var player = PlayerAt(8f + from, 8f, food);
        var pace = PlayerPhysics.BaseSpeed * PlayerConfig.SneakSpeedFactor;

        player.IsSneaking = true;
        player.Velocity = new Vector3(-pace, 0f, 0f);
        var drops = new DropManager();
        for (var t = 0f; Gap(goat, player) > 3f && t < 10f; t += Dt)
        {
            player.Eye += player.Velocity * Dt;
            manager.Update(Dt, chunks, drops, [player]);
        }
        Assert.Equal(FoodMood.Wary, goat.FoodMood);
        player.Velocity = Vector3.Zero;
        Run(manager, chunks, [player], TamingConfig.WarySeconds);
        Assert.Equal(FoodMood.Hungry, goat.FoodMood);

        // Hungry, it is past being scared; the food gone it bolts, though not at once
        player.Velocity = new Vector3(-PlayerPhysics.BaseSpeed, 0f, 0f);
        Run(manager, chunks, [player], 1f);
        Assert.Equal(FoodMood.Hungry, goat.FoodMood);
        player.Velocity = Vector3.Zero;
        player.HeldItem = 0;
        Run(manager, chunks, [player], TamingConfig.FoodGraceSeconds * 0.5f);
        Assert.Equal(FoodMood.Hungry, goat.FoodMood);
        Run(manager, chunks, [player], TamingConfig.FoodGraceSeconds + 1f);
        Assert.Equal(FoodMood.None, goat.FoodMood);
        Assert.True(Assert.IsType<Deer>(goat).IsFleeing);
    }

    [Fact]
    public void AMouseBegsBeforeItsFoodOnAClientToo()
    {
        var (manager, mouse) = Wild(SkittishCritter.MouseName);
        var mirror = Wild(SkittishCritter.MouseName).Animal;
        var standing = mirror.Animation.LocalTransform("Torso");
        var player = PlayerAt(11f, 8f, FoodOf(mouse));

        Run(manager, Ground(), [player], TamingConfig.WarySeconds + 4f);
        mirror.MirrorNetPosture(mouse.NetPosture);
        for (var t = 0f; t < 1f; t += Dt) mirror.AnimateMirror(Dt);
        Assert.NotEqual(standing, mirror.Animation.LocalTransform("Torso"));

        player.HeldItem = 0;
        Run(manager, Ground(), [player], TamingConfig.FoodGraceSeconds + 0.5f);
        Assert.Equal(0, mouse.NetPosture);
    }

    [Theory]
    [InlineData(Deer.CowName)]
    [InlineData(Deer.GoatName)]
    public void AWrongedGrazerBoltsFromTheFoodItCameFor(string name)
    {
        var (manager, animal) = Wild(name);
        var player = PlayerAt(10f, 8f, FoodOf(animal));
        var before = Gap(animal, player);

        animal.Resent(player.Eye);
        Run(manager, Ground(), [player], 2f);

        Assert.True(Gap(animal, player) > before + 2f, "it should have run from whoever wronged it");
    }

    [Fact]
    public void ABuffaloMindsNobodyUntilOneWrongsItAndThenOnlyThatOne()
    {
        var (manager, buffalo) = Wild(Boar.BuffaloName);
        var chunks = Ground();
        var culprit = PlayerAt(16f, 8f);
        var bystander = PlayerAt(8f, 11f);

        Run(manager, chunks, [culprit, bystander], 5f);
        Assert.Equal(0, culprit.DamageTaken + bystander.DamageTaken);

        buffalo.Resent(culprit.Eye);
        Run(manager, chunks, [culprit, bystander], 6f);
        Assert.True(culprit.DamageTaken > 0, "the one who wronged it was never gored");
        Assert.Equal(0, bystander.DamageTaken);

        // It lets it go, with the culprit still standing there
        Run(manager, chunks, [culprit, bystander], WildlifeConfig.BuffaloTuning.AngerSeconds);
        Assert.Null(buffalo.Quarry);
        var gored = culprit.DamageTaken;
        Run(manager, chunks, [culprit, bystander], 6f);
        Assert.Equal(gored, culprit.DamageTaken);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACrowdedMooseWarnsAndChargesOnlyWhoeverStays(bool backsOff)
    {
        var (manager, animal) = Wild(Boar.MooseName);
        var moose = Assert.IsType<Boar>(animal);
        var chunks = Ground();
        var player = PlayerAt(8f + WildlifeConfig.MooseCrowdRangeBlocks - 0.5f, 8f);

        Run(manager, chunks, [player], 0.3f);
        Assert.True(moose.IsProvoked);
        Assert.True(moose.Animation.IsPlaying(Boar.ThreatClip));
        Assert.Equal(0, player.DamageTaken);

        if (backsOff) player.Eye += new Vector3(WildlifeConfig.MooseCrowdRangeBlocks + 4f, 0f, 0f);
        Run(manager, chunks, [player], 5f);
        Assert.Equal(backsOff, player.DamageTaken == 0);
        Assert.Equal(backsOff, !moose.IsProvoked);
    }

    [Fact]
    public void ABlowDuringTheWarningIsNotLetOff()
    {
        var (manager, animal) = Wild(Boar.MooseName);
        var chunks = Ground();
        var player = PlayerAt(8f + WildlifeConfig.MooseCrowdRangeBlocks - 0.5f, 8f);

        Run(manager, chunks, [player], 0.3f);
        animal.Resent(player.Eye);
        player.Eye += new Vector3(WildlifeConfig.MooseCrowdRangeBlocks + 2f, 0f, 0f);
        Run(manager, chunks, [player], 6f);

        Assert.True(player.DamageTaken > 0, "it let off somebody who hurt it");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FoodHeldOutCallsOffACrowdedOnesAngerButNotAHurtOnes(bool hurt)
    {
        var (manager, moose) = Wild(Boar.MooseName);
        var chunks = Ground();
        var player = PlayerAt(8f + WildlifeConfig.MooseCrowdRangeBlocks - 0.5f, 8f);
        Run(manager, chunks, [player], 0.3f);
        Assert.True(Assert.IsType<Boar>(moose).IsProvoked);

        if (hurt) moose.Resent(player.Eye);
        player.HeldItem = FoodOf(moose);
        Run(manager, chunks, [player], 6f);

        Assert.Equal(hurt, player.DamageTaken > 0);
    }

    [Theory]
    [InlineData(Boar.BuffaloName)]
    [InlineData(Boar.MooseName)]
    public void ATamedOneNeverTurnsOnAnybodyCloseOrWrongingIt(string name)
    {
        var (manager, animal) = Wild(name);
        animal.Tame("");
        var owner = PlayerAt(11f, 8f);

        Run(manager, Ground(), [owner], 3f);
        animal.Resent(owner.Eye);
        Run(manager, Ground(), [owner], 5f);

        Assert.False(Assert.IsType<Boar>(animal).IsProvoked);
        Assert.Null(animal.Quarry);
        Assert.Equal(0, owner.DamageTaken);
    }
}
