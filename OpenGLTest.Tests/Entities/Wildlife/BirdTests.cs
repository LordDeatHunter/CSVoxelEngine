using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>The shy birds' rules: one flees whoever a hit could hurt and nobody else, never harming anybody; a blow
/// alarms it past its usual range; only a thief among them takes a loose item, and it drops the errand when hurt.</summary>
public sealed class BirdTests
{
    private const float Dt = 1f / 60f;

    private static readonly WildlifeKind[] Birds = [WildlifeKind.Owl, WildlifeKind.Seagull, WildlifeKind.Parrot];

    public BirdTests() => TestContent.EnsureLoaded();

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);

    private static Bird Aloft(WildlifeManager manager, WildlifeKind kind, float x = 8.5f, float z = 8.5f) =>
        Assert.IsType<Bird>(manager.Spawn(WildlifeSpecies.NameOf(kind), new Vector3(x, 5f, z), spawnIn: false));

    private static float Gap(Animal bird, StubTarget player) =>
        Vector2.Distance(new Vector2(bird.Position.X, bird.Position.Z), new Vector2(player.Eye.X, player.Eye.Z));

    [Fact]
    public void ABirdFliesFromWhoeverComesNearAndHarmsNobody()
    {
        foreach (var kind in Birds)
        {
            var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
            var manager = NewManager();
            var drops = new DropManager();
            var bird = Aloft(manager, kind);
            var range = Bird.TuningOf(kind).FleeRangeBlocks;
            var player = new StubTarget(StubTarget.EyeAt(new Vector3(8.5f + range * 0.5f, 1f, 8.5f))) { IsFlying = true };
            var targets = new List<IMobTarget> { player };

            // A flying player beside it is no threat
            Assert.False(bird.Heeds(targets), $"{kind} minds a flying player");

            // On foot they are: it puts more than its flee range between them, and keeps its beak to itself
            player.IsFlying = false;
            Assert.True(bird.Heeds(targets));
            for (var t = 0f; t < 4f; t += Dt) manager.Update(Dt, chunks, drops, targets);
            Assert.True(Gap(bird, player) > range, $"{kind} stayed {Gap(bird, player):0.0} blocks from the player");
            Assert.False(bird.TryTakeStrike());
            Assert.Equal(0, player.DamageTaken);
        }
    }

    [Fact]
    public void ABlowAlarmsABirdPastItsUsualRange()
    {
        var manager = NewManager();
        var bird = Aloft(manager, WildlifeKind.Owl);
        var range = Bird.TuningOf(WildlifeKind.Owl).FleeRangeBlocks;
        var between = (range + WildlifeConfig.BirdAlarmRangeBlocks) * 0.5f;
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(8.5f + between, 1f, 8.5f)));
        Assert.False(bird.Heeds([player]));

        bird.TakeDamage(1);

        Assert.True(bird.IsAlarmed);
        Assert.True(bird.Heeds([player]));
    }

    [Fact]
    public void AFleeingBirdHeadsAwayFromTheThreatAndNeverDown()
    {
        var position = new Vector3(3f, 6f, -2f);
        var threat = new Vector3(5f, 2f, 1f);

        var goal = Bird.FleeGoal(position, threat, lift: 3f);

        var before = Vector2.Distance(new Vector2(position.X, position.Z), new Vector2(threat.X, threat.Z));
        var after = Vector2.Distance(new Vector2(goal.X, goal.Z), new Vector2(threat.X, threat.Z));
        Assert.Equal(before + WildlifeConfig.BirdFleeLeadBlocks, after, 3);
        Assert.True(goal.Y >= position.Y);
        Assert.True(Bird.FleeGoal(position with { Y = 1f }, threat, lift: 3f).Y >= threat.Y + 3f);
    }

    [Fact]
    public void OnlyAThiefAmongTheBirdsTakesALooseItemAndABlowCallsItOff()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var far = new StubTarget(StubTarget.EyeAt(new Vector3(-40.5f, 1f, -40.5f)));

        foreach (var kind in Birds)
        {
            var manager = NewManager();
            var drops = new DropManager();
            var bird = Aloft(manager, kind);
            drops.SpawnAt(ContentRegistry.RequireBlock("stone").Id, new Vector3(4.5f, 1.2f, 8.5f));
            for (var t = 0f; t < 30f && drops.Drops.Count > 0; t += 0.05f)
            {
                drops.Update(0.05f, far.Eye, chunks, _ => false);
                manager.Update(0.05f, chunks, drops, [far]);
            }

            var thief = Bird.TuningOf(kind).ThiefRangeBlocks > 0f;
            Assert.Equal(thief, drops.Drops.Count == 0);
            Assert.Equal(thief, !bird.WantsPrize && bird.Prize == null && bird.ThiefRangeBlocks > 0f);
        }

        // On its way to a prize, a blow puts the errand out of its head
        var hurtManager = NewManager();
        var hurtDrops = new DropManager();
        var gull = Aloft(hurtManager, WildlifeKind.Seagull);
        hurtDrops.SpawnAt(ContentRegistry.RequireBlock("stone").Id, new Vector3(-2.5f, 1.2f, 8.5f));
        for (var t = 0f; t < 10f && gull.Prize == null; t += 0.05f)
        {
            hurtDrops.Update(0.05f, far.Eye, chunks, _ => false);
            hurtManager.Update(0.05f, chunks, hurtDrops, [far]);
        }
        Assert.NotNull(gull.Prize);
        gull.TakeDamage(1);
        Assert.Null(gull.Prize);
        Assert.False(gull.WantsPrize);
    }
}
