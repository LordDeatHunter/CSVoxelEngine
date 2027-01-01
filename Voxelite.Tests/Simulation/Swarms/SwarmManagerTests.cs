using System;
using System.Linq;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Swarms;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Swarms;

/// <summary>The rules of the insects weapons call (<see cref="SwarmManager"/>): whom they never bite, and that no weapon
/// calls more than may be about.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SwarmManagerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    // Only the swarms move: nothing else can hurt anybody meanwhile
    private void Run(float seconds)
    {
        for (var t = 0f; t < seconds; t += 0.02f) _server.World.Swarms.Update(0.02f);
    }

    [Fact]
    public void ASwarmBitesTheAnimalItsOwnerHitButNeverAPetOrAPlayer()
    {
        var (_, owner) = _server.SurvivalMage("Caller");
        var (_, other) = _server.SurvivalMage("Bystander");
        var swarms = _server.World.Swarms;
        var cow = Assert.IsAssignableFrom<Animal>(_server.Spawn(other, 1.2f, entity: "cow"));
        var (mine, theirs) = (owner.Status.Health, other.Status.Health);

        swarms.RiseAt(cow, new SwarmCall(SwarmKind.Scarab, 12, 12), owner.Status, owner.Position);
        var before = cow.Health;
        Run(2f);
        Assert.True(cow.Health < before);

        // Tamed under their bites: they let go, find nobody but players about, and fade
        cow.Tame("Bystander");
        var tamed = cow.Health;
        Run(SwarmConfig.LifeSeconds + SwarmConfig.FadeSeconds + 1f);
        Assert.Equal(tamed, cow.Health);
        Assert.Equal((mine, theirs), (owner.Status.Health, other.Status.Health));
        Assert.Equal(0, swarms.CountOf(owner.Status));
    }

    [Fact]
    public void NoPlayerAndNoWorldEverHoldsMoreThanItsCap()
    {
        var (_, player) = _server.Mage("Caller");
        var swarms = _server.World.Swarms;
        var foes = Enumerable.Range(0, 3).Select(i => _server.Spawn(player, 3f + i * 3f)).ToArray();
        var call = new SwarmCall(SwarmKind.Scarab, 7, 7);
        var owners = Enumerable.Range(0, SwarmConfig.MaxInWorld / SwarmConfig.MaxPerPlayer + 3).Select(_ => new PlayerHealth()).ToArray();
        foreach (var owner in owners)
        {
            for (var i = 0; i < SwarmConfig.MaxPerPlayer; i++) swarms.RiseAt(foes[i % foes.Length], call, owner, player.Position);
            Assert.InRange(swarms.CountOf(owner), 0, SwarmConfig.MaxPerPlayer);
        }
        Assert.Equal(SwarmConfig.MaxPerPlayer, swarms.CountOf(owners[0]));
        Assert.Equal(SwarmConfig.MaxInWorld, owners.Sum(swarms.CountOf));
    }
}
