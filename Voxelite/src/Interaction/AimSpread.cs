using System;
using System.Numerics;

namespace VoxelEngine.Interaction;

/// <summary>
/// How far a shot or a throw strays from the crosshair when the body launching it is moving, GL-free: standing still it
/// flies true; walking, running or falling it leaves along a random direction inside a cone that widens with the
/// body's speed (<see cref="PlayerConfig.AimSpreadDeadSpeed"/>, <see cref="PlayerConfig.AimSpreadPerSpeed"/>) up to
/// <see cref="PlayerConfig.AimSpreadMaxRadians"/>. The shooter's own side strays the aim before the launch, and that
/// strayed direction is what its intent carries, so a server shoots exactly the shot its client predicted.
/// </summary>
internal static class AimSpread
{
    /// <summary>The half angle of the cone, radians, a shot strays within for a body moving at
    /// <paramref name="velocity"/> (blocks per second).</summary>
    internal static float ConeRadians(Vector3 velocity)
    {
        var speed = velocity.Length() - PlayerConfig.AimSpreadDeadSpeed;
        return speed <= 0f ? 0f : MathF.Min(PlayerConfig.AimSpreadMaxRadians, speed * PlayerConfig.AimSpreadPerSpeed);
    }

    /// <summary>The unit <paramref name="aim"/> strayed by a random angle inside the cone of
    /// <paramref name="velocity"/> (<see cref="ConeRadians"/>), spread evenly over the cone's disk. The aim itself when
    /// the body is still.</summary>
    internal static Vector3 Stray(Vector3 aim, Vector3 velocity, Random random)
    {
        var cone = ConeRadians(velocity);
        if (cone <= 0f || aim.LengthSquared() < 1e-8f) return aim;
        aim = Vector3.Normalize(aim);
        var side = Vector3.Cross(aim, MathF.Abs(aim.Y) > 0.99f ? Vector3.UnitX : Vector3.UnitY);
        side = Vector3.Normalize(side);
        var up = Vector3.Cross(side, aim);
        var off = cone * MathF.Sqrt(random.NextSingle());
        var around = random.NextSingle() * MathF.Tau;
        var tilt = side * MathF.Cos(around) + up * MathF.Sin(around);
        return Vector3.Normalize(aim * MathF.Cos(off) + tilt * MathF.Sin(off));
    }
}
