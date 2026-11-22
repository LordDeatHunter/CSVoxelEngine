using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The jungle's new predators (plans/PROGRESSION.md PR-11), driven headless: a stalker stays hidden (no health bar)
/// until it pounces, crouches before it springs, and lands its pounce on a player in reach; a venom spitter keeps its
/// distance, backing off from a close player, and its glob (or the puddle where it splats) envenoms its target.
/// </summary>
public sealed class JunglePredatorTests
{
    public JunglePredatorTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static StubTarget PlayerAt(float x, float z) =>
        new(StubTarget.EyeAt(new Vector3(x, 1f, z))) { Effects = new StatusEffectSet() };

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static T Standing<T>(WildlifeManager manager, string name, float x, float z) where T : Animal =>
        Assert.IsType<T>(manager.Spawn(name, new Vector3(x, 1f + WildlifeSpecies.HeightOf(name) * 0.5f, z), spawnIn: false));

    private static bool RunUntil(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets,
        float seconds, System.Func<bool> done)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
        {
            manager.Update(Dt, chunks, drops, targets);
            if (done()) return true;
        }
        return false;
    }

    [Fact]
    public void AStalkerHidesCrouchesThenPouncesOnAPlayerInRange()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var stalker = Standing<JungleStalker>(manager, JungleStalker.EntityName, 8f, 8f);
        Assert.False(stalker.ShowsHealthbar);

        var prey = PlayerAt(8f + WildlifeConfig.StalkerPounceRangeBlocks * 0.6f, 8f);
        var crouched = false;
        Assert.True(RunUntil(manager, chunks, [prey], 15f, () =>
        {
            crouched |= stalker.IsCrouching;
            return prey.DamageTaken > 0;
        }), "the stalker never landed a pounce");
        Assert.True(crouched, "it sprang without its tell");
        Assert.True(stalker.IsRevealed);
    }

    [Fact]
    public void ASpitterBacksOffFromAClosePlayerAndEnvenomsOneItHits()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var manager = NewManager();
        var spitter = Standing<VenomSpitter>(manager, VenomSpitter.EntityName, 8f, 8f);

        var close = PlayerAt(8f + WildlifeConfig.SpitterKeepAwayBlocks * 0.4f, 8f);
        var start = Vector3.Distance(spitter.Position, close.Eye);
        RunUntil(manager, chunks, [close], 2f, () => false);
        Assert.True(Vector3.Distance(spitter.Position, close.Eye) > start, "the spitter did not back off");

        var manager2 = NewManager();
        var spitter2 = Standing<VenomSpitter>(manager2, VenomSpitter.EntityName, 8f, 8f);
        var target = PlayerAt(8f + (WildlifeConfig.SpitterKeepAwayBlocks + WildlifeConfig.SpitterSpitRangeBlocks) * 0.5f, 8f);
        var venom = StatusEffectRegistry.Require(Centipede.VenomEffect);
        // Its glob, or the puddle where it splats, envenoms the target
        Assert.True(RunUntil(manager2, chunks, [target], 15f, () => target.Effects!.IsActive(venom)),
            "no glob ever envenomed the target");
        Assert.True(spitter2.AttackCount > 0);
    }
}
