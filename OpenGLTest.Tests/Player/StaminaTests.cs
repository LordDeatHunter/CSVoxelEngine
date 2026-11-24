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
    public void RestingRefillsFasterThanWalkingWhichBeatsTheAirAndASprintNeverRefills()
    {
        Assert.True(PlayerStamina.RegenRate(StaminaActivity.Idle) > PlayerStamina.RegenRate(StaminaActivity.Walking));
        Assert.True(PlayerStamina.RegenRate(StaminaActivity.Walking) > PlayerStamina.RegenRate(StaminaActivity.Airborne));
        Assert.True(PlayerStamina.RegenRate(StaminaActivity.Airborne) > 0f);
        Assert.Equal(0f, PlayerStamina.RegenRate(StaminaActivity.Sprinting));
    }

    [Fact]
    public void ASprintTrumpsTheAirWhichTrumpsMoving()
    {
        Assert.Equal(StaminaActivity.Sprinting, PlayerStamina.Classify(sprinting: true, airborne: true, moving: true));
        Assert.Equal(StaminaActivity.Airborne, PlayerStamina.Classify(sprinting: false, airborne: true, moving: true));
        Assert.Equal(StaminaActivity.Walking, PlayerStamina.Classify(sprinting: false, airborne: false, moving: true));
        Assert.Equal(StaminaActivity.Idle, PlayerStamina.Classify(sprinting: false, airborne: false, moving: false));
    }

    [Fact]
    public void ASprintDrainsThePoolEveryFrame()
    {
        var stamina = new PlayerStamina();
        var previous = stamina.Current;
        for (var i = 0; i < 20; i++)
        {
            stamina.Tick(Dt, StaminaActivity.Sprinting, free: false);
            Assert.True(stamina.Current < previous);
            previous = stamina.Current;
        }
    }

    [Fact]
    public void ASpendPausesTheRefillBeforeItResumes()
    {
        var stamina = new PlayerStamina();
        Assert.True(stamina.TrySpend(stamina.Max * 0.5f, free: false));
        var spent = stamina.Current;
        stamina.Tick(Dt, StaminaActivity.Idle, free: false);
        Assert.Equal(spent, stamina.Current);

        for (var t = 0f; t < StaminaConfig.RegenPauseSeconds + 0.5f; t += Dt)
            stamina.Tick(Dt, StaminaActivity.Idle, free: false);
        Assert.True(stamina.Current > spent);
        Assert.True(stamina.Current <= stamina.Max);
    }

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
        Assert.True(stamina.Current >= stamina.Max * StaminaConfig.ExhaustedRecoverShare);
    }

    [Fact]
    public void AFreePlayerIsKeptFullAndRested()
    {
        var stamina = new PlayerStamina();
        while (stamina.Current > 0f)
            stamina.Tick(Dt, StaminaActivity.Sprinting, free: false);
        stamina.Tick(Dt, StaminaActivity.Sprinting, free: true);
        Assert.Equal(stamina.Max, stamina.Current);
        Assert.False(stamina.IsExhausted);
    }

    [Fact]
    public void ARespawnRefillsTheStamina()
    {
        var health = new PlayerHealth();
        Assert.True(health.Stamina.TrySpend(health.Stamina.Max, free: false));
        health.Respawn();
        Assert.Equal(health.Stamina.Max, health.Stamina.Current);
        Assert.True(health.Stamina.CanSprint);
    }
}
