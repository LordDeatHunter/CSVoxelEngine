using System;
using VoxelEngine.Entities;

namespace VoxelEngine.Tests.Support;

/// <summary>A mob as the model sees it: its pool, one typical blow and how often it lands.</summary>
public readonly record struct Foe(string Name, int Health, int Hit, float Pace)
{
    /// <summary>The shipped kind <paramref name="entity"/>'s pool with its <paramref name="hit"/> every
    /// <paramref name="pace"/> seconds, both raised by <paramref name="multiplier"/> (a depth or layer tier) the way the
    /// game rounds them.</summary>
    public static Foe Of(string entity, int hit, float pace, float multiplier = 1f)
    {
        var health = EntityRegistry.Require(entity).MaxHealth;
        return new Foe(entity, Scaled(health, multiplier), Scaled(hit, multiplier), pace);
    }

    private static int Scaled(int amount, float multiplier) =>
        Math.Max(amount, (int)MathF.Round(amount * multiplier, MidpointRounding.AwayFromZero));
}
