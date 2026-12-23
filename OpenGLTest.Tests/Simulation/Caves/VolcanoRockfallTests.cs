using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Tests.Entities.CaveMobs;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Caves;

/// <summary>
/// The Magma Elemental's boulders and bombs in flight: one leaves when its delay has run and arrives where and when its
/// mark strikes (its arc never reaches terminal speed, so it cannot overshoot); it is gone the moment its mark lands, and
/// all of a boss's are gone when its attack is called off.
/// </summary>
public sealed class VolcanoRockfallTests
{
    public VolcanoRockfallTests() => TestContent.EnsureLoaded();

    private const float Step = 0.02f;

    private static MagmaElemental Boss() => new(EntityRegistry.Require(MagmaElemental.EntityName),
        MagmaFightRig.Center, tier: 0);

    [Fact]
    public void ABoulderFromTheWallArrivesWhereAndWhenItsMarkStrikes()
    {
        var arena = MagmaArena.Flat(new Vector2(MagmaFightRig.Center.X, MagmaFightRig.Center.Z), MagmaFightRig.Center.Y);
        // The steepest and the longest falls: beside the opening, at an arm's tip, across the pool
        foreach (var reach in new[] { 0f, WorldGenerationConfig.VolcanoArenaRadius, -WorldGenerationConfig.VolcanoArenaRadius })
        {
            var landing = MagmaFightRig.Center + new Vector3(reach, 0f, 3f);
            var from = arena.WallPoint(landing, 0.5f);
            const float seconds = MagmaElementalConfig.BoulderFlightSeconds;
            var velocity = VolcanoRockfall.LaunchVelocity(from, landing, seconds);
            Assert.True(velocity.Y - ThrownProjectile.Gravity * seconds > BodyMotion.TerminalVelocity,
                $"a boulder from {from} to {landing} would reach terminal speed and overshoot");

            var rockfall = new VolcanoRockfall();
            var chunks = new ChunkManager(null!);
            rockfall.Drop(Boss(), new MagmaFall(1, from, landing, 0.2f, seconds, Bomb: false));
            rockfall.Update(Step, chunks);
            Assert.Empty(rockfall.Flying);
            for (var time = Step; time < 0.2f + seconds - Step; time += Step) rockfall.Update(Step, chunks);
            var rock = Assert.Single(rockfall.Flying);
            Assert.True(Vector3.Distance(rock.Position, landing) < 2f, $"it is at {rock.Position}, bound for {landing}");
        }
    }

    [Fact]
    public void ItIsGoneWhenItsMarkLandsAndAllOfABosssWhenItsAttackIsCalledOff()
    {
        var rockfall = new VolcanoRockfall();
        var chunks = new ChunkManager(null!);
        var boss = Boss();
        var other = Boss();
        var up = MagmaFightRig.Center + new Vector3(0f, 12f, 0f);
        rockfall.Drop(boss, new MagmaFall(1, up, MagmaFightRig.Center, 0f, 1f, Bomb: false));
        rockfall.Drop(boss, new MagmaFall(2, up, MagmaFightRig.Center, 0f, 1f, Bomb: true));
        rockfall.Drop(boss, new MagmaFall(3, up, MagmaFightRig.Center, 5f, 1f, Bomb: false));
        rockfall.Drop(other, new MagmaFall(1, up, MagmaFightRig.Center, 0f, 1f, Bomb: false));
        rockfall.Update(Step, chunks);
        Assert.Equal(3, rockfall.Flying.Count);

        rockfall.Land(boss, 1);
        Assert.Equal(2, rockfall.Flying.Count);
        // Called off: the one in flight and the one still to leave, but nobody else's
        rockfall.Cancel(boss);
        Assert.Single(rockfall.Flying);
        for (var time = 0f; time < 0.5f; time += Step) rockfall.Update(Step, chunks);
        Assert.Single(rockfall.Flying);
    }
}
