using System;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The fall-damage rule (<see cref="FallTracker"/>), driven by explicit feet sequences.</summary>
public sealed class FallTrackerTests
{
    /// <summary>One observation's motion, well inside the teleport guard, like a frame's fall.</summary>
    private const float Step = 0.25f;

    private const float Max = FallTracker.DefaultMaxStepBlocks;
    private const float Ledge = 50f;

    [Fact]
    public void ALandingPastTheGraceHurtsByTheFallDamageCurve()
    {
        Assert.Equal(0, Drop(PlayerHealth.FallMinBlocks - 1f));

        var longDrop = PlayerHealth.FallMinBlocks + 3f;
        var damage = Drop(longDrop);
        Assert.True(damage > 0);
        Assert.Equal(PlayerHealth.FallDamage(longDrop), damage);
    }

    [Fact]
    public void AStepLargerThanMaxStepIsATeleportNotAFall()
    {
        // One step bigger than the guard and longer than the grace, then a short fall.
        var jump = MathF.Max(Max, PlayerHealth.FallMinBlocks) + 1f;
        var arrival = Ledge - jump;
        var land = arrival - 1f;

        int Run(float maxStep)
        {
            var tracker = new FallTracker();
            var damage = Stand(tracker, Ledge, maxStep: maxStep);
            damage += tracker.Observe(arrival, grounded: false, flying: false, inWater: false, creative: false, maxStep);
            damage += Airborne(tracker, arrival, land, maxStep: maxStep);
            return damage + Stand(tracker, land, maxStep: maxStep);
        }

        Assert.Equal(0, Run(Max));

        // The very same path read with a guard wider than the step is one long fall.
        var asFall = Run(jump + 1f);
        Assert.True(asFall > 0);
        Assert.Equal(PlayerHealth.FallDamage(Ledge - land), asFall);
    }

    /// <summary>Stands on <see cref="Ledge"/>, falls <paramref name="drop"/> blocks and lands, returning the landing's damage.</summary>
    private static int Drop(float drop, bool inWater = false, bool creative = false)
    {
        var tracker = new FallTracker();
        Assert.Equal(0, Stand(tracker, Ledge));
        Assert.Equal(0, Airborne(tracker, Ledge, Ledge - drop));
        return Stand(tracker, Ledge - drop, inWater, creative);
    }

    private static int Stand(FallTracker tracker, float feet, bool inWater = false, bool creative = false,
        float maxStep = Max) =>
        tracker.Observe(feet, grounded: true, flying: false, inWater, creative, maxStep);

    /// <summary>
    /// Airborne observations from one <see cref="Step"/> past <paramref name="from"/> up to and
    /// including <paramref name="to"/>, returning their summed damage.
    /// </summary>
    private static int Airborne(FallTracker tracker, float from, float to, float maxStep = Max)
    {
        var steps = Math.Max(1, (int)MathF.Round(MathF.Abs(to - from) / Step));
        var direction = MathF.Sign(to - from);
        var damage = 0;
        for (var i = 1; i <= steps; i++)
        {
            var feet = i == steps ? to : from + direction * i * Step;
            damage += tracker.Observe(feet, grounded: false, flying: false, inWater: false, creative: false, maxStep);
        }
        return damage;
    }
}
