using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Status;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Hell;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The critters' rules: one hit point, harmless, never a champion, keeping their hours when they spawn
/// and fading out when the hours end, each on the wire as its own kind, a budget of their own beside the animals',
/// each realm's species only in their own biomes, the light that draws a moth, the step that squashes the tiny
/// ones, the shell a shelled one withdraws into, the bolt of a skittish one and the dart frog's skin.
/// </summary>
public sealed class CritterTests
{
    private const float Dt = 1f / 60f;

    public CritterTests() => TestContent.EnsureLoaded();

    private static readonly WildlifeKind[] Critters =
        System.Enum.GetValues<WildlifeKind>().Where(WildlifeSpecies.IsCritter).ToArray();

    private static WildlifeManager NewManager() =>
        new(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);

    private static Animal SpawnAt(WildlifeManager manager, WildlifeKind kind, Vector3 center) =>
        manager.Spawn(WildlifeSpecies.NameOf(kind), center, spawnIn: false)!;

    [Fact]
    public void EveryCritterHasOneHitPointAndHarmsNobody()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(8.5f, 1f, 8.5f)));
        foreach (var kind in Critters)
        {
            var critter = SpawnAt(manager, kind, new Vector3(8.5f, 1.5f, 8.5f));
            Assert.False(critter.TryTakeStrike(), $"{kind} strikes");
            critter.TakeDamage(1);
            Assert.Equal(!critter.IsAmbient, critter.IsDead);
        }

        // A player stands right among a fresh lot for a while: whatever each makes of it, nobody is hurt
        foreach (var kind in Critters)
            SpawnAt(manager, kind, new Vector3(8.5f, 1.5f, 8.5f));
        var drops = new DropManager();
        for (var t = 0f; t < 1f; t += Dt)
            manager.Update(Dt, chunks, drops, [player]);
        Assert.Equal(0, player.DamageTaken);

        Assert.False(WildlifeSpecies.IsCritter(WildlifeKind.Deer));
        Assert.Contains(WildlifeKind.Firefly, Critters);
    }

    [Fact]
    public void AnAmbientCritterTakesNoDamageAndNothingAimsAtIt()
    {
        var manager = NewManager();
        var ambient = SpawnAt(manager, WildlifeKind.Firefly, new Vector3(4.5f, 8.5f, 8.5f));
        Assert.True(ambient.IsAmbient);
        var goblin = new VoxelEngine.Entities.Goblins.Goblin(EntityRegistry.Require("goblin"),
            new Vector3(6.5f, 8.5f, 8.5f), ammo: 0, spawnIn: false);
        Assert.False(goblin.IsAmbient);

        var (chunks, center) = MeshTestWorld.WalledArea();
        MeshTestWorld.FillAll(center, BlockType.Air);
        var eye = new Vector3(1.5f, 8.5f, 8.5f);
        List<Mob> mobs = [ambient, goblin];

        // A swing along the line passes through the critter and lands on the goblin behind it
        var struck = new List<VoxelEngine.Interaction.SwingTarget>();
        VoxelEngine.Interaction.Combat.GatherTargets(mobs, eye, Vector3.UnitX, cone: true,
            VoxelEngine.Interaction.Combat.PunchReach, chunks, struck);
        Assert.Same(goblin, Assert.Single(struck).Mob);
        Assert.Null(VoxelEngine.UI.Hud.EntityLookLabel.Pick([ambient], eye, Vector3.UnitX, 10f, chunks));
        Assert.Null(ThrownProjectile.FindMobHit(ambient.Position, 0.5f, [ambient]));
        Assert.Same(goblin, ThrownProjectile.FindMobHit(goblin.Position, 0.5f, mobs));
        Assert.Empty(VoxelEngine.Magic.SpellTargeting.Within(mobs, ambient.Position, 0.1f));

        // No strike, fall or effect hurts it, while the goblin still takes the same blow
        var strikes = new VoxelEngine.Interaction.MobStrikes(null!, null!,
            new VoxelEngine.Audio.WorldSounds(null, serverMode: true), serverMode: true);
        Assert.False(strikes.StrikeMob(ambient, 99, eye));
        ambient.TakeDamage(99);
        Assert.False(ambient.IsDead);
        Assert.Equal(ambient.MaxHealth, ambient.Health);
        Assert.Equal(0, ambient.HitsTaken);
        Assert.True(strikes.StrikeMob(goblin, 1, eye));
    }

    [Fact]
    public void ASpawnKeepsTheCrittersHours()
    {
        // A night critter is never picked by day, a day critter never by night, at any roll
        for (var i = 0; i < 400; i++)
        {
            var roll = i / 400f;
            Assert.NotEqual(WildlifeKind.Firefly,
                WildlifeSpawnRules.Pick(Biome.Forest, nearWater: true, roll, _ => true, night: 0f)?.Kind);
            Assert.NotEqual(WildlifeKind.Butterfly,
                WildlifeSpawnRules.Pick(Biome.Forest, nearWater: true, roll, _ => true, night: 1f)?.Kind);
            Assert.NotEqual(WildlifeKind.Beetle,
                WildlifeSpawnRules.Pick(Biome.Desert, nearWater: false, roll, _ => true, night: 1f)?.Kind);
            Assert.NotEqual(WildlifeKind.Moth,
                WildlifeSpawnRules.Pick(Biome.Forest, nearWater: true, roll, _ => true, night: 0f)?.Kind);
        }

        // ...and each is picked in its own hours
        var nightPicks = Enumerable.Range(0, 400)
            .Select(i => WildlifeSpawnRules.Pick(Biome.Forest, true, i / 400f, _ => true, night: 1f)?.Kind);
        var dayPicks = Enumerable.Range(0, 400)
            .Select(i => WildlifeSpawnRules.Pick(Biome.Forest, true, i / 400f, _ => true, night: 0f)?.Kind);
        Assert.Contains(WildlifeKind.Firefly, nightPicks.OfType<WildlifeKind>());
        Assert.Contains(WildlifeKind.Butterfly, dayPicks.OfType<WildlifeKind>());
        // A spawn turn that picks a critter places a group of it (the earthworm is no spawn turn's: mined earth
        // turns it up, one at a time)
        foreach (var kind in Critters.Where(kind => kind != WildlifeKind.Earthworm))
            Assert.True(WildlifeSpecies.GroupOf(kind).Max > 1, $"{kind} comes alone");
    }

    [Fact]
    public void ACritterOutOfItsHoursFadesOutAndAnAnimalAboutAllDayStays()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var player = new List<IMobTarget> { new StubTarget(StubTarget.EyeAt(new Vector3(8.5f, 1f, 4.5f))) };
        var firefly = SpawnAt(manager, WildlifeKind.Firefly, new Vector3(8.5f, 2f, 8.5f));
        var frog = SpawnAt(manager, WildlifeKind.Frog, new Vector3(10.5f, 1.2f, 8.5f));
        var drops = new DropManager();

        // At night the firefly keeps flying
        for (var t = 0f; t < 0.5f; t += Dt)
            manager.Update(Dt, chunks, drops, player, night: 1f);
        Assert.False(firefly.IsDying);

        // Come the day it fades out, dropping nothing, while the frog, about at every hour, stays
        for (var t = 0f; t < 0.5f; t += Dt)
            manager.Update(Dt, chunks, drops, player, night: 0f);
        Assert.True(firefly.IsDying || firefly.IsDead || !manager.Mobs.Contains(firefly));
        Assert.False(frog.IsDying);
        Assert.Empty(drops.Drops);
    }

    [Fact]
    public void CrittersFillABudgetOfTheirOwnBesideTheAnimals()
    {
        var caps = new MobCaps();
        var manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require), caps);
        var emptyHaste = caps.WildlifeSpawnHaste;
        Animal? last = null;
        for (var i = 0; i < caps.CritterCap; i++)
            last = SpawnAt(manager, WildlifeKind.Moth, new Vector3(8.5f, 2f + i, 8.5f));

        // A full swarm stops its own spawner and takes no animal's place, nor slows the herds' refill
        Assert.False(caps.AllowsCritterSpawn);
        Assert.True(caps.AllowsWildlifeSpawn);
        Assert.Equal(emptyHaste, caps.WildlifeSpawnHaste);

        // An animal is no critter: it leaves the swarm's budget as it was, and one critter gone makes room again
        SpawnAt(manager, WildlifeKind.Deer, new Vector3(4.5f, 2f, 4.5f));
        Assert.False(caps.AllowsCritterSpawn);
        last!.TakeDamage(1);
        last.BeginDying();
        Assert.True(caps.AllowsCritterSpawn);
    }

    [Fact]
    public void ARealmsCritterIsOnlyEverPickedInABiomeOfItsOwn()
    {
        AssertKeepsToItsBiomes(CritterSpawnRules.Cave);
        AssertKeepsToItsBiomes(CritterSpawnRules.Hell);
    }

    private static void AssertKeepsToItsBiomes<TBiome>(RealmCritterRule<TBiome>[] rules) where TBiome : struct, System.Enum
    {
        Assert.NotEmpty(rules);
        foreach (var biome in System.Enum.GetValues<TBiome>())
        {
            for (var i = 0; i < 50; i++)
            {
                // Whatever the hour and the roll, the pick lives in the biome asked for, and is a critter
                var night = i % 2;
                if (CritterSpawnRules.Pick(rules, biome, night, i / 50f, _ => true) is not { } kind) continue;
                Assert.True(WildlifeSpecies.IsCritter(kind));
                Assert.Contains(rules, rule => rule.Kind == kind && rule.Biomes.Contains(biome));
                Assert.True(CritterHoursRule.Admits(WildlifeSpecies.HoursOf(kind), night));
            }

            // A species whose content is not registered is never picked
            Assert.Null(CritterSpawnRules.Pick(rules, biome, 1f, 0.5f, _ => false));
        }

        // Every rule is picked somewhere: in each of its biomes, in its hours, when it alone is available
        foreach (var rule in rules)
        foreach (var biome in rule.Biomes)
        {
            var night = WildlifeSpecies.HoursOf(rule.Kind) == CritterHours.Day ? 0f : 1f;
            Assert.Equal(rule.Kind, CritterSpawnRules.Pick(rules, biome, night, 0.5f, kind => kind == rule.Kind));
        }
    }

    [Fact]
    public void ALightDrawsOnlyTheKindItIsAndOnlyInSight()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var chunks = MobTestWorld.Floor(stone);
        var chunk = chunks.Chunks[Vector3.Zero];
        // A torch in one corner, lava (a natural glow) in the other, too far apart to see both from either
        chunk.SetBlockRaw(13, 1, 13, ContentRegistry.RequireBlock("torch").Id, 0);
        chunk.SetBlockRaw(2, 1, 2, ContentRegistry.RequireBlock("lava").Id, 0);
        var byTorch = new Vector3(13.5f, 1.5f, 10.5f);
        var byLava = new Vector3(4.5f, 1.5f, 3.5f);

        Assert.Equal((13, 1, 13), LightLure.Nearest(chunks, byTorch, LightDraw.ManMade));
        Assert.Equal((13, 1, 13), LightLure.Nearest(chunks, byTorch, LightDraw.Any));
        Assert.Null(LightLure.Nearest(chunks, byTorch, LightDraw.None));
        // Lava is no man-made light: it draws only the kinds any glow draws
        Assert.Null(LightLure.Nearest(chunks, byLava, LightDraw.ManMade));
        Assert.Equal((2, 1, 2), LightLure.Nearest(chunks, byLava, LightDraw.Any));

        // A wall between hides the torch
        chunk.SetBlockRaw(13, 1, 12, stone, 0);
        Assert.Null(LightLure.Nearest(chunks, byTorch, LightDraw.ManMade));
    }

    [Fact]
    public void AMothGathersAtATorchAndAnAshMothHeedsNone()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        chunks.Chunks[Vector3.Zero].SetBlockRaw(12, 1, 8, ContentRegistry.RequireBlock("torch").Id, 0);
        var torch = new Vector3(12.5f, 1.5f, 8.5f);
        var manager = NewManager();
        var moth = (Moth)SpawnAt(manager, WildlifeKind.Moth, new Vector3(7.5f, 2f, 8.5f));
        var ash = (Moth)SpawnAt(manager, WildlifeKind.AshMoth, new Vector3(7.5f, 2f, 6.5f));

        for (var t = 0f; t < 6f; t += Dt)
        {
            moth.Update(Dt, chunks, null, moth.WanderGoal(1, Dt, chunks));
            ash.Update(Dt, chunks, null, ash.WanderGoal(1, Dt, chunks));
        }

        Assert.Equal((12, 1, 8), moth.Light);
        Assert.Null(ash.Light);
        // It circles the flame: within its widest circle of it, give or take its own bob and lag
        var reach = WildlifeConfig.LightLureOrbitMaxBlocks + 1.5f;
        Assert.True(Vector3.Distance(moth.Position, torch) <= reach,
            $"the moth is {Vector3.Distance(moth.Position, torch):0.0} blocks from the torch after six seconds");
    }

    [Fact]
    public void AStepSquashesATinyCritterOfTheGroundAndACarefulOneSparesIt()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var drops = new DropManager();
        var beetle = SpawnAt(manager, WildlifeKind.Beetle, new Vector3(8.5f, 1.2f, 8.5f));
        var frog = SpawnAt(manager, WildlifeKind.Frog, new Vector3(4.5f, 1.2f, 4.5f));
        Assert.True(WildlifeSpecies.IsSquashable(beetle.Kind));
        Assert.False(WildlifeSpecies.IsSquashable(frog.Kind), "a frog is too big to squash");
        Assert.False(WildlifeSpecies.IsSquashable(WildlifeKind.Butterfly), "a flyer is never underfoot");

        // Somebody far off: both settle on the floor
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(1.5f, 1f, 14.5f)));
        var targets = new List<IMobTarget> { player };
        for (var i = 0; i < 30; i++) manager.Update(Dt, chunks, drops, targets);
        Assert.True(beetle.IsGrounded);

        // Standing over it without moving, sneaking across it and flying over it all spare it
        void StandOver(Animal critter) =>
            player.Eye = StubTarget.EyeAt(new Vector3(critter.Position.X, 1f, critter.Position.Z));
        StandOver(beetle);
        manager.Update(Dt, chunks, drops, targets);
        player.Velocity = new Vector3(3f, 0f, 0f);
        player.IsSneaking = true;
        StandOver(beetle);
        manager.Update(Dt, chunks, drops, targets);
        player.IsSneaking = false;
        player.IsFlying = true;
        StandOver(beetle);
        manager.Update(Dt, chunks, drops, targets);
        Assert.False(beetle.IsDead || beetle.IsDying, "a still, sneaking or flying player squashed the beetle");

        // Walking over the frog does nothing; walking over the beetle squashes it, and it drops nothing
        player.IsFlying = false;
        StandOver(frog);
        manager.Update(Dt, chunks, drops, targets);
        Assert.False(frog.IsDead || frog.IsDying);
        StandOver(beetle);
        manager.Update(Dt, chunks, drops, targets);
        Assert.True(beetle.IsDead || beetle.IsDying, "a walking player's step left the beetle alive");
        Assert.Empty(drops.Drops);
    }

    [Theory]
    [InlineData(WildlifeKind.Snail)]
    [InlineData(WildlifeKind.HermitCrab)]
    public void AShellCritterWithdrawsWhileSomebodyIsNearAndComesOutOnceTheyLeave(WildlifeKind kind)
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var drops = new DropManager();
        var shelled = (ShellCritter)SpawnAt(manager, kind, new Vector3(8.5f, 1.2f, 8.5f));
        var far = StubTarget.EyeAt(new Vector3(1.5f, 1f, 1.5f));
        var near = StubTarget.EyeAt(new Vector3(8.5f, 1f, 8.5f + WildlifeConfig.ShellWithdrawRangeBlocks * 0.5f));
        var player = new StubTarget(far);
        var targets = new List<IMobTarget> { player };
        void Run(float seconds)
        {
            for (var t = 0f; t < seconds; t += Dt) manager.Update(Dt, chunks, drops, targets);
        }

        Run(0.5f);
        Assert.False(shelled.IsWithdrawn, "it hid from somebody far away");

        // A player in creative flight comes near: no threat, it stays out
        player.Eye = near;
        player.IsFlying = true;
        Run(0.3f);
        Assert.False(shelled.IsWithdrawn, "it hid from a player no hit of its could matter to");

        // On foot it hides and holds its ground for as long as they stay
        player.IsFlying = false;
        Run(0.3f);
        Assert.True(shelled.IsWithdrawn);
        var where = shelled.Position;
        Run(WildlifeConfig.ShellHideSeconds * 2f);
        Assert.True(shelled.IsWithdrawn, "it came out with the player still beside it");
        Assert.Equal(where.X, shelled.Position.X, 1);
        Assert.Equal(where.Z, shelled.Position.Z, 1);

        // A client's mirror hides and comes out by the posture byte alone
        var mirror = (ShellCritter)WildlifeSpecies.Create(shelled.Type, shelled.Position, spawnIn: false)!;
        mirror.MirrorNetPosture(shelled.NetPosture);
        Assert.True(mirror.IsWithdrawn);

        // They leave: it stays in a little longer, then comes out
        player.Eye = far;
        Run(WildlifeConfig.ShellHideSeconds * 0.5f);
        Assert.True(shelled.IsWithdrawn, "it came out the moment the player turned away");
        Run(WildlifeConfig.ShellHideSeconds);
        Assert.False(shelled.IsWithdrawn);
        mirror.MirrorNetPosture(shelled.NetPosture);
        Assert.False(mirror.IsWithdrawn);
    }

    [Theory]
    [InlineData(WildlifeKind.Mouse)]
    [InlineData(WildlifeKind.Grasshopper)]
    public void ASkittishCritterBoltsFromWhoeverComesNearAndFasterThanItStrolls(WildlifeKind kind)
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var drops = new DropManager();
        var tuning = SkittishCritter.TuningOf(kind);
        var critter = (SkittishCritter)SpawnAt(manager, kind, new Vector3(8.5f, 1.2f, 8.5f));
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(8.5f + tuning.RangeBlocks * 0.5f, 1f, 8.5f)))
        {
            IsFlying = true,
        };
        var targets = new List<IMobTarget> { player };
        void Run(float seconds)
        {
            for (var t = 0f; t < seconds; t += Dt) manager.Update(Dt, chunks, drops, targets);
        }
        float Gap() => Vector2.Distance(new Vector2(critter.Position.X, critter.Position.Z),
            new Vector2(player.Eye.X, player.Eye.Z));

        // A flying player beside it is no threat
        Run(0.3f);
        Assert.False(critter.IsFleeing);

        // On foot they are: it bolts, away from them, covering more ground than its stroll could
        player.IsFlying = false;
        var gap = Gap();
        const float Seconds = 1f;
        Run(Seconds);
        Assert.True(critter.IsFleeing);
        Assert.True(Gap() - gap > tuning.WalkSpeed * Seconds,
            $"it only got {Gap() - gap:0.00} blocks away in a second, no more than a stroll");

        // Left alone it calms down
        player.Eye = StubTarget.EyeAt(new Vector3(-12.5f, 1f, -12.5f));
        Run(WildlifeConfig.SkittishFleeSeconds + 0.5f);
        Assert.False(critter.IsFleeing);
    }

    // A hopper never slides: standing on the ground it stays where it is, and all the ground it covers it covers
    // in the air, strolling and bolting alike
    [Theory]
    [InlineData(WildlifeKind.Grasshopper)]
    [InlineData(WildlifeKind.Jerboa)]
    public void AHopperCoversGroundOnlyInTheAir(WildlifeKind kind)
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var critter = (SkittishCritter)WildlifeSpecies.Create(
            EntityRegistry.Require(WildlifeSpecies.NameOf(kind)), new Vector3(8.5f, 1.2f, 8.5f), spawnIn: false)!;
        Assert.True(critter.Hops);
        var tuning = SkittishCritter.TuningOf(kind);
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(8.5f, 1f, 8.5f)));
        var goal = new Vector3(-20.5f, 1.2f, 8.5f);

        float Watch(float seconds, IMobTarget? target, Vector3? wander)
        {
            var leaped = 0f;
            for (var t = 0f; t < seconds; t += Dt)
            {
                var before = critter.Position;
                var grounded = critter.IsGrounded;
                critter.Update(Dt, chunks, target, wander);
                var step = new Vector2(critter.Position.X - before.X, critter.Position.Z - before.Z).Length();
                if (grounded && critter.IsGrounded)
                    Assert.True(step < 1e-4f, $"it slid {step:0.0000} blocks along the ground in one frame");
                else
                    leaped += step;
            }
            return leaped;
        }

        Watch(0.5f, null, null);
        Assert.True(Watch(8f, null, goal) > 0.5f, "strolling, it never leaped");
        // They come at it from the side it strolled toward, so it bolts back over the open floor
        player.Eye = StubTarget.EyeAt(critter.Position - new Vector3(tuning.RangeBlocks * 0.5f, 0f, 0f));
        Assert.True(Watch(1.5f, player, null) > tuning.WalkSpeed, "bolting, it never leaped");
    }

    [Fact]
    public void ADartFrogsSkinPoisonsBareFeetAndBootsKeepItOff()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var drops = new DropManager();
        var dart = SpawnAt(manager, WildlifeKind.DartFrog, new Vector3(8.5f, 1.2f, 8.5f));
        var frog = SpawnAt(manager, WildlifeKind.Frog, new Vector3(4.5f, 1.2f, 4.5f));
        Assert.NotNull(dart.TouchEffect);
        Assert.Null(frog.TouchEffect);

        StubTarget At(Animal animal, bool boots) =>
            new(StubTarget.EyeAt(new Vector3(animal.Position.X, 1f, animal.Position.Z)))
            {
                Effects = new StatusEffectSet(), FeetCovered = boots,
            };
        var barefoot = At(dart, boots: false);
        var booted = At(dart, boots: true);
        var onFrog = At(frog, boots: false);
        manager.Update(Dt, chunks, drops, [barefoot, booted, onFrog]);

        Assert.True(barefoot.Effects!.Mask != 0, "bare feet on a dart frog took no venom");
        Assert.True(booted.Effects!.Mask == 0, "boots let the venom through");
        Assert.True(onFrog.Effects!.Mask == 0, "an ordinary frog poisoned somebody");
    }

    [Fact]
    public void EachCritterIsItsOwnKindOnTheWire()
    {
        var seen = new HashSet<NetEntityKind>();
        foreach (var kind in Critters)
        {
            var net = NetEntity.KindOf(kind);
            Assert.True(seen.Add(net));
            Assert.True(NetEntity.TryGetWildlife(net, out var back));
            Assert.Equal(kind, back);
        }
    }
}
