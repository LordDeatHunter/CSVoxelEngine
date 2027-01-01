using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player.Dodge;
using VoxelEngine.Player.Posing;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The dodge (<see cref="PlayerDodge"/>, <see cref="DodgeRules"/>, <see cref="DodgeMotion"/>).</summary>
public sealed class DodgeTests
{
    public DodgeTests() => TestContent.EnsureLoaded();
    private static readonly Vector3 Away = new(1f, 0f, 0f);

    [Fact]
    public void AServerPlayerDodgesTheBlowsItsClientsDodgeIntentCovers()
    {
        var player = new ServerPlayer(1, "A", Vector3.Zero);
        var health = player.Status.Health;
        Assert.True(player.Dodge.TryStart(DodgeDirection.Back, stamina: null, free: true));
        Assert.False(player.TakeHit(10, HitKind.Melee, Away, 4f, 0f));
        Assert.Equal(health, player.Status.Health);

        player.Dodge.Update(CombatConfig.DodgeSeconds);
        Assert.True(player.TakeHit(10, HitKind.Melee, Away, 4f, 0f));
        Assert.True(player.Status.Health < health);
    }
}
