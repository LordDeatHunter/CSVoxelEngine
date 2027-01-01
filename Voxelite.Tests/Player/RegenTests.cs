using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>Passive regeneration: out of combat only, slowed while sprinting, never past the pool.</summary>
public sealed class RegenTests
{
    private const float Step = 0.1f;

    private static void Run(PlayerHealth health, float seconds, bool sprinting = false, bool immune = false)
    {
        for (var t = 0f; t < seconds; t += Step)
            health.UpdateRegen(Step, sprinting, immune);
    }

    private static PlayerHealth Hurt(int damage = 50)
    {
        var health = new PlayerHealth();
        health.TakeDamage(damage);
        return health;
    }

    [Fact]
    public void HealingStartsOnceTheDelayHasPassed()
    {
        var health = Hurt();
        Run(health, PlayerConfig.RegenDelaySeconds + 5f);
        Assert.True(health.Health > PlayerHealth.MaxHealth - 50);
    }
}
