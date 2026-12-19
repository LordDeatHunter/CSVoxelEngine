using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>The earthworm's rules (mined earth turns one up, it is gone once it strays from its patch, killed it
/// drops itself) and the tumbleweed's (the wind rolls it, a storm makes it a blow that breaks on whoever it meets,
/// broken it leaves its sticks).</summary>
public sealed class EarthAndWindTests
{
    private const float Dt = 1f / 60f;

    public EarthAndWindTests() => TestContent.EnsureLoaded();

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);

    private static ChunkManager Floor() => MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);

    private static StubTarget Far() => new(StubTarget.EyeAt(new Vector3(-12.5f, 1f, -12.5f)));

    [Fact]
    public void MinedEarthNowAndThenTurnsUpAWormOverSolidGround()
    {
        Assert.True(BlockType.ById[ContentRegistry.RequireBlock("dirt").Id]!.Worms);
        Assert.True(BlockType.ById[ContentRegistry.RequireBlock("grass").Id]!.Worms);
        Assert.False(BlockType.ById[ContentRegistry.RequireBlock("stone").Id]!.Worms);

        Assert.True(Earthworm.TurnsUp(0f));
        Assert.False(Earthworm.TurnsUp(WildlifeConfig.EarthwormChance));

        var chunks = Floor();
        var manager = NewManager();
        Assert.Null(manager.TurnUpWorm(chunks, new Vector3(8f, 1f, 8f), 0.999f));
        Assert.Null(manager.TurnUpWorm(chunks, new Vector3(8f, 5f, 8f), 0f));
        var worm = Assert.IsType<Earthworm>(manager.TurnUpWorm(chunks, new Vector3(8f, 1f, 8f), 0f));
        Assert.InRange(worm.Position.X, 8f, 9f);
        Assert.InRange(worm.Position.Y, 1f, 1.2f);
        Assert.False(worm.HasStrayed);
    }

    [Fact]
    public void AWormIsGoneOnceItStraysFromItsPatchAndKilledItDropsItself()
    {
        var chunks = Floor();
        var manager = NewManager();
        var drops = new DropManager();
        var far = Far();
        var worm = Assert.IsType<Earthworm>(manager.TurnUpWorm(chunks, new Vector3(8f, 1f, 8f), 0f));

        // Led off its patch it has strayed past the leash, and the manager takes it away without a drop
        var goal = worm.Position + new Vector3(WildlifeConfig.EarthwormLeashBlocks + 3f, 0f, 0f);
        for (var t = 0f; t < 60f && !worm.HasStrayed; t += Dt) worm.Update(Dt, chunks, null, goal);
        Assert.True(worm.HasStrayed, $"it never left: at {worm.Position}");
        for (var t = 0f; t < 20f && manager.Mobs.Contains(worm); t += Dt) manager.Update(Dt, chunks, drops, [far]);
        Assert.DoesNotContain(worm, manager.Mobs);
        Assert.Empty(drops.Drops);

        // Killed on its patch it leaves the worm item
        var second = manager.TurnUpWorm(chunks, new Vector3(4f, 1f, 4f), 0f)!;
        second.TakeDamage(1);
        for (var t = 0f; t < 10f && manager.Mobs.Contains(second); t += Dt) manager.Update(Dt, chunks, drops, [far]);
        var item = Assert.Single(drops.Drops);
        Assert.Equal(ContentRegistry.RequireItem("worm").Id, item.BlockId);
    }

    private static (WildlifeManager Manager, Tumbleweed Weed, ChunkManager Chunks, DropManager Drops) Rolling(
        Vector2 wind, bool stormy)
    {
        var chunks = Floor();
        var manager = NewManager();
        manager.SetWind(wind, stormy);
        var name = Tumbleweed.EntityName;
        var weed = Assert.IsType<Tumbleweed>(manager.Spawn(name,
            new Vector3(2.5f, 1f + WildlifeSpecies.HeightOf(name) * 0.5f, 8.5f), spawnIn: false));
        return (manager, weed, chunks, new DropManager());
    }

    [Fact]
    public void TheWindRollsATumbleweedAndAStormRollsItFaster()
    {
        float Rolled(Vector2 wind, bool stormy)
        {
            var (manager, weed, chunks, drops) = Rolling(wind, stormy);
            var far = Far();
            var start = weed.Position.X;
            for (var t = 0f; t < 2f; t += Dt) manager.Update(Dt, chunks, drops, [far]);
            return weed.Position.X - start;
        }

        var still = Rolled(Vector2.Zero, false);
        var breeze = Rolled(Vector2.UnitX, false);
        var storm = Rolled(Vector2.UnitX, true);
        Assert.InRange(still, -0.05f, 0.05f);
        Assert.True(breeze > 1f, $"the wind only rolled it {breeze:0.00} blocks");
        Assert.True(storm > breeze * 2f, $"a storm rolled it {storm:0.00} blocks, a breeze {breeze:0.00}");
        Assert.True(Rolled(-Vector2.UnitX, false) < -1f, "it does not go where the wind goes");
    }

    [Fact]
    public void OnlyInAStormATumbleweedHurtsWhoeverItMeetsAndBreaksOnThem()
    {
        // In a breeze it bumps into the player and neither is the worse for it
        var (manager, weed, chunks, drops) = Rolling(Vector2.UnitX, stormy: false);
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(7.5f, 1f, 8.5f)));
        for (var t = 0f; t < 6f; t += Dt) manager.Update(Dt, chunks, drops, [player]);
        Assert.Equal(0, player.DamageTaken);
        Assert.False(weed.IsDying);

        // In a storm it hits them once, lightly, and is done for; its sticks stay behind
        (manager, weed, chunks, drops) = Rolling(Vector2.UnitX, stormy: true);
        player = new StubTarget(StubTarget.EyeAt(new Vector3(9.5f, 1f, 8.5f)));
        for (var t = 0f; t < 10f && manager.Mobs.Contains(weed); t += Dt) manager.Update(Dt, chunks, drops, [player]);
        Assert.InRange(player.DamageTaken, WildlifeConfig.TumbleweedDamageMin, WildlifeConfig.TumbleweedDamageMax);
        Assert.DoesNotContain(weed, manager.Mobs);
        Assert.NotEmpty(drops.Drops);
        Assert.All(drops.Drops, drop => Assert.Equal(ContentRegistry.RequireItem("branch").Id, drop.BlockId));
    }

    [Fact]
    public void ATumbleweedBreakingOnWhoeverItRamsSoundsItsBreakOnceFromWhereItIs()
    {
        List<(string Group, Vector3 At)> Heard(bool stormy, out Tumbleweed weed)
        {
            var (manager, rolled, chunks, drops) = Rolling(Vector2.UnitX, stormy);
            weed = rolled;
            var played = new List<(string, Vector3)>();
            var heardWeed = rolled;
            manager.PlaySound = (group, at) => played.Add((group, at - heardWeed.Position));
            var player = new StubTarget(StubTarget.EyeAt(new Vector3(9.5f, 1f, 8.5f)));
            for (var t = 0f; t < 10f && manager.Mobs.Contains(rolled); t += Dt) manager.Update(Dt, chunks, drops, [player]);
            return played;
        }

        // A breeze only bumps it into the player: nothing breaks, so nothing sounds
        Assert.Empty(Heard(stormy: false, out _));

        // A storm breaks it on them: its own death sound, once, from the weed itself (no strike sounds it)
        var played = Heard(stormy: true, out var weed);
        var (group, offset) = Assert.Single(played);
        Assert.NotNull(weed.DeathSoundGroup);
        Assert.Equal(weed.DeathSoundGroup, group);
        Assert.True(offset.Length() < 0.01f);
    }
}
