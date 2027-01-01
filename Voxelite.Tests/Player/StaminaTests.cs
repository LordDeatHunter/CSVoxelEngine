using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The stamina pool: the less the player does the faster it refills, a sprint only drains, a spend pauses
/// the refill, a cost is paid whole or refused, an emptied pool forbids sprinting until a share is back, and a free
/// (creative or flying) player never tires.</summary>
public sealed class StaminaTests
{
    private const float Dt = 1f / 20f;

    [Fact]
    public void ACostThePoolCannotCoverIsRefusedAndChangesNothing()
    {
        var stamina = new PlayerStamina();
        Assert.True(stamina.TrySpend(stamina.Max - 1f, free: false));
        var left = stamina.Current;
        Assert.False(stamina.TrySpend(left + 1f, free: false));
        Assert.Equal(left, stamina.Current);
        Assert.False(stamina.TrySpend(float.NaN, free: false));
        Assert.True(stamina.TrySpend(left + 1f, free: true));
        Assert.Equal(left, stamina.Current);
    }

    [Fact]
    public void AnEmptiedPoolForbidsSprintingUntilAShareHasRefilled()
    {
        var stamina = new PlayerStamina();
        while (stamina.Current > 0f)
            stamina.Tick(Dt, StaminaActivity.Sprinting, free: false);
        Assert.True(stamina.IsExhausted);
        Assert.False(stamina.CanSprint);

        var sawAboveZeroButStillTired = false;
        for (var t = 0f; t < 30f && stamina.IsExhausted; t += Dt)
        {
            stamina.Tick(Dt, StaminaActivity.Idle, free: false);
            if (stamina.Current > 0f && stamina.IsExhausted)
            {
                sawAboveZeroButStillTired = true;
                Assert.False(stamina.CanSprint);
            }
        }
        Assert.True(sawAboveZeroButStillTired);
        Assert.False(stamina.IsExhausted);
        Assert.True(stamina.CanSprint);
        Assert.True(stamina.Current >= stamina.Max * CombatConfig.ExhaustedRecoverShare);
    }
}
