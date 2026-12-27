using VoxelEngine.Player;
using VoxelEngine.UI;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>First-cut survival: fall damage curve, lava burns, pool/flash behavior.</summary>
public sealed class HealthTests
{
    public HealthTests()
    {
        TestContent.EnsureLoaded();
        if (GameSettings.FieldOfView <= 0f) GameSettings.ResetToDefaults();
    }

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(4.99f, 0)]
    [InlineData(5f, 10)]
    [InlineData(5.9f, 10)]
    [InlineData(6f, 20)]
    [InlineData(12f, 80)]
    [InlineData(13f, 90)]
    [InlineData(30f, 260)]
    public void FallDamageScalesPastFiveBlocks(float drop, int expected) =>
        Assert.Equal(expected, PlayerHealth.FallDamage(drop));

    [Fact]
    public void TakeDamageClampsAtZeroAndMarksDead()
    {
        var health = new PlayerHealth();
        health.TakeDamage(30);
        Assert.Equal(70, health.Health);
        Assert.False(health.IsDead);

        health.TakeDamage(200);
        Assert.Equal(0, health.Health);
        Assert.True(health.IsDead);
    }
}
