using System;
using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// Where the Magma Elemental's ranged attacks land (GL-free, pure): the lance's lines, the barrage's row and the ground
/// under a fighter wherever that fighter stands. They are what makes standing far off, on a ledge or behind placed
/// blocks no safer than standing close: a lance is as tall as the chamber, and a bomb or a geyser aimed at a fighter
/// comes down at that fighter's own height.
/// </summary>
internal static class MagmaRanged
{
    /// <summary>
    /// The ground a body aimed at <paramref name="target"/> strikes: the arena's own under a fighter in the air or on
    /// it, the fighter's feet when they stand on something higher (a ledge of the wall, a block they placed).
    /// </summary>
    public static Vector3 GroundUnder(MagmaArena arena, IMobTarget target)
    {
        var feet = target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);
        var ground = arena.OnGround(new Vector2(feet.X, feet.Z));
        return target.IsGrounded && feet.Y > ground.Y + 0.5f ? feet : ground;
    }

    /// <summary>The unit direction from <paramref name="from"/> to <paramref name="to"/>; <paramref name="fallback"/>
    /// when they coincide.</summary>
    public static Vector2 LineTo(Vector2 from, Vector2 to, Vector2 fallback)
    {
        var line = to - from;
        return line.LengthSquared() > 0.01f ? Vector2.Normalize(line) : fallback;
    }

    /// <summary>
    /// Lays the lance of <paramref name="boss"/>: a strip from where it stands, <paramref name="feet"/> (at the height of
    /// the ground it is aimed at, so its mark is seen there), toward <paramref name="aim"/>, and in the later phases
    /// one to either side of it (the fan), all struck
    /// <paramref name="seconds"/> from now.
    /// </summary>
    public static void LayLance(MagmaElemental boss, Vector3 feet, Vector2 aim, float seconds)
    {
        var line = LineTo(new Vector2(feet.X, feet.Z), aim, new Vector2(boss.Heading.X, boss.Heading.Z));
        var yaw = MathF.Atan2(line.Y, line.X);
        var fan = MagmaElementalConfig.LanceFan[MagmaElementalConfig.PhaseIndex(boss.Phase)];
        var spread = MathUtils.ToRadians(MagmaElementalConfig.LanceFanDegrees);
        for (var i = 0; i < fan; i++)
        {
            var turned = yaw + (i - (fan - 1) * 0.5f) * spread;
            var start = feet + new Vector3(MathF.Cos(turned), 0f, MathF.Sin(turned)) * MagmaElementalConfig.LanceStart;
            boss.Lay(MagmaMark.Strip(MagmaMarkKind.Lance, start, turned,
                MagmaElementalConfig.LanceLength - MagmaElementalConfig.LanceStart, MagmaElementalConfig.LanceHalfWidth,
                seconds, seconds));
        }
    }

    /// <summary>
    /// Where bomb <paramref name="index"/> of a barrage aimed along <paramref name="line"/> comes down: the row's
    /// middle bomb on <paramref name="target"/> itself (at its own height), the others
    /// <see cref="MagmaElementalConfig.BarrageStepBlocks"/> apart along the line before and behind it.
    /// </summary>
    public static Vector3 BarrageLanding(MagmaArena arena, IMobTarget target, Vector2 line, int index)
    {
        var step = index - (MagmaElementalConfig.BarrageBombs - 1) / 2;
        var on = GroundUnder(arena, target);
        if (step == 0) return on;
        var at = new Vector2(on.X, on.Z) + line * (step * MagmaElementalConfig.BarrageStepBlocks);
        return arena.OnGround(at);
    }
}
