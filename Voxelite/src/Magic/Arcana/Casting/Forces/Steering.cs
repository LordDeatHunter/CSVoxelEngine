using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Forces;

/// <summary>
/// How a body in straight flight (a lance, a shard) follows the <c>seek</c> trait: a little each step toward the
/// nearest mob ahead of it (<see cref="Seeking.Nearest"/>), aimed at its middle, by the bolt's own reach per point of
/// <see cref="FormTuning.Seek"/> and the bolt's own turn for each block flown, so a fast body curves as tightly as a
/// bolt does. Authoritative only; the body's view carries the new heading.
/// </summary>
internal static class Steering
{
    /// <summary>The unit heading <paramref name="heading"/> turned over <paramref name="blocks"/> of flight toward the
    /// nearest mob ahead of <paramref name="at"/> for a spell of <paramref name="seek"/>; unchanged with none in
    /// reach.</summary>
    public static Vector3 Toward(FormWorld world, Vector3 at, Vector3 heading, int seek, float blocks)
    {
        if (seek <= 0 || Seeking.Nearest(world.Mobs, at, FieldTraitsConfig.SeekReach * seek, heading) is not { } prey)
            return heading;
        return Seeking.Turn(heading, prey.SightOrigin - at,
            FieldTraitsConfig.SeekTurnRate * seek * blocks / SpellConfig.ProjectileSpeed);
    }
}
