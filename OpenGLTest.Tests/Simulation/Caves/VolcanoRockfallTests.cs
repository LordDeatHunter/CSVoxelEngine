using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Caves;

/// <summary>
/// The Magma Elemental's smash and the boulders it shakes loose: every boulder leaves the chamber's open air and comes
/// down where it was aimed (its arc never reaches terminal speed); one falls on a player standing in the arena and hurts
/// them while one outside the arena is never aimed at; and a client's mirror cues the smash's shake from its own smash
/// clip, and only from that one.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class VolcanoRockfallTests
{
    public VolcanoRockfallTests() => TestContent.EnsureLoaded();

    private const float Step = 0.02f;
    private static readonly float LavaTop = WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1;

    [Fact]
    public void EveryBoulderLeavesTheChambersOpenAirAndComesDownWhereItWasAimed() => VolcanoBossTests.WithSite(site =>
    {
        var random = new Random(7);
        var axis = new Vector3(site.Deep.AxisX + 0.5f, 0f, site.Deep.AxisZ + 0.5f);
        // The steepest and the longest falls: onto the opening's rim, the arms' tips and the pool's far edge
        for (var i = 0; i < 64; i++)
        {
            var angle = i * MathF.Tau / 64;
            var reach = i % 3 == 0 ? 0f : i % 3 == 1 ? WorldGenerationConfig.VolcanoArenaRadius : VolcanoArena.PoolRadius;
            var landing = axis + new Vector3(MathF.Cos(angle) * reach, LavaTop, MathF.Sin(angle) * reach);
            var from = VolcanoRockfall.LaunchPoint(site, landing, random);
            var (cx, cy, cz) = from.BlockCell();
            Assert.Equal(VolcanoCell.Air, VolcanoShape.Classify(site, cx, cy, cz, VolcanoShape.CraterFloorAt(site, cx, cz)));

            const float seconds = MobConfig.MagmaElementalRockfallFlightSeconds;
            var velocity = VolcanoRockfall.LaunchVelocity(from, landing, seconds);
            Assert.True(velocity.Y - ThrownProjectile.Gravity * seconds > BodyMotion.TerminalVelocity,
                $"a boulder from {from} to {landing} would reach terminal speed and overshoot");
            var arrived = from + velocity * seconds - new Vector3(0f, 0.5f * ThrownProjectile.Gravity * seconds * seconds, 0f);
            Assert.True(Vector3.Distance(arrived, landing) < 0.01f);
        }
    });

    [Fact]
    public void ASmashsBouldersFallOnAPlayerInTheArenaButNeverAimAtOneOutsideIt() => VolcanoBossTests.WithSite(site =>
    {
        var chunks = new ChunkManager(null!);
        var onRing = new StubTarget(StubTarget.EyeAt(new Vector3(site.Deep.AxisX + 5.5f, LavaTop, site.Deep.AxisZ + 0.5f)));
        // Far up the shaft, out of the arena
        var upTheShaft = new StubTarget(StubTarget.EyeAt(new Vector3(site.Deep.AxisX + 18.5f, LavaTop + 40f, site.Deep.AxisZ + 0.5f)));
        IMobTarget[] targets = [onRing, upTheShaft];
        for (var seed = 0; seed < 5; seed++)
        {
            var rockfall = new VolcanoRockfall();
            rockfall.Shake(site, targets, new Random(seed));
            var ringHits = 0;
            var shaftHits = 0;
            for (var frame = 0; frame < (int)(5f / Step); frame++)
            {
                rockfall.Update(Step, chunks, targets);
                ringHits += rockfall.Hits.Count(h => h.Target == onRing);
                shaftHits += rockfall.Hits.Count(h => h.Target == upTheShaft);
            }
            Assert.True(ringHits > 0, $"seed {seed}: no boulder fell on the player on the ring");
            Assert.Equal(0, shaftHits);
            Assert.Empty(rockfall.Flying);
        }
    });

    [Fact]
    public void AMirrorCuesTheSmashsShakeFromItsOwnSmashClipOnly() => VolcanoBossTests.WithSite(site =>
    {
        var (x, y, z) = VolcanoArena.OpeningCell(site);
        var mirror = new MagmaElemental(EntityRegistry.Require(MagmaElemental.EntityName),
            new Vector3(x + 0.5f, y + 1 + MobConfig.MagmaElementalHeight * 0.5f, z + 0.5f), tier: 0);
        mirror.MirrorAttackCount(1);
        // The attack count's remainder names the clip: 2 a one-armed slam, 6 the two-fisted smash
        Assert.False(PlaysToImpact(mirror, 2), "a slam shook the view");
        Assert.True(PlaysToImpact(mirror, 6), "the smash never cued its shake");
    });

    // Mirrors an attack count, plays its clip out and reports whether a smash landed on the way
    private static bool PlaysToImpact(MagmaElemental mirror, int count)
    {
        mirror.MirrorAttackCount(count);
        var landed = false;
        for (var frame = 0; frame < (int)(4f / Step); frame++)
        {
            mirror.AnimateMirror(Step);
            landed |= mirror.TryTakeSmashLanded(out _);
        }
        return landed;
    }
}
