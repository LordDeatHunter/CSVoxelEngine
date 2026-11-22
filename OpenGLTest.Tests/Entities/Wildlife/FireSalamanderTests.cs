using System;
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
/// The fire salamander, driven headless: calm it minds nobody however close they stand; hurt it hisses first, then
/// runs its attacker down and its bite sets them burning; with nobody left to be angry at it calms down again.
/// </summary>
public sealed class FireSalamanderTests
{
    public FireSalamanderTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static StubTarget PlayerAt(float x, float z) =>
        new(StubTarget.EyeAt(new Vector3(x, 1f, z))) { Effects = new StatusEffectSet() };

    private static (WildlifeManager Manager, FireSalamander Salamander, ChunkManager Chunks) NewSalamander()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require));
        var salamander = Assert.IsType<FireSalamander>(manager.Spawn(FireSalamander.EntityName,
            new Vector3(8f, 1f + WildlifeConfig.SalamanderHeight * 0.5f, 8f), spawnIn: false));
        return (manager, salamander, chunks);
    }

    private static bool RunUntil(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets,
        float seconds, Func<bool> done)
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
    public void CalmItMindsNobodyHoweverCloseTheyStand()
    {
        var (manager, salamander, chunks) = NewSalamander();
        var player = PlayerAt(8f + WildlifeConfig.SalamanderBiteReach * 0.5f, 8f);
        RunUntil(manager, chunks, [player], 8f, () => false);
        Assert.False(salamander.IsProvoked);
        Assert.Equal(0, player.DamageTaken);
        Assert.False(salamander.ShowsHealthbar);
    }

    [Fact]
    public void HurtItHissesThenRunsItsAttackerDownAndItsBiteBurns()
    {
        var (manager, salamander, chunks) = NewSalamander();
        var attacker = PlayerAt(8f + WildlifeConfig.SalamanderBiteReach * 4f, 8f);
        salamander.TakeDamage(1);
        Assert.True(salamander.IsProvoked);

        var hissed = false;
        var ran = false;
        Assert.True(RunUntil(manager, chunks, [attacker], 15f, () =>
        {
            hissed |= salamander.Animation.IsPlaying(FireSalamander.ThreatClip);
            ran |= salamander.IsRunning;
            // Nothing lands before the hiss has played
            if (!hissed) Assert.Equal(0, attacker.DamageTaken);
            return attacker.DamageTaken > 0;
        }), "the angry salamander never bit its attacker");
        Assert.True(hissed, "it bit without its warning");
        Assert.True(ran, "it strolled at its attacker instead of running");
        Assert.True(attacker.Effects!.IsActive(StatusEffectRegistry.Require(FireSalamander.BurningEffect)));
    }

    [Fact]
    public void WithNobodyLeftToBeAngryAtItCalmsDown()
    {
        var (manager, salamander, chunks) = NewSalamander();
        salamander.TakeDamage(1);
        var farAway = PlayerAt(8f + MobConfig.MobNoticeRadiusBlocks * 3f, 8f);
        RunUntil(manager, chunks, [farAway], WildlifeConfig.SalamanderAngerSeconds + 1f, () => false);
        Assert.False(salamander.IsProvoked);
    }
}
