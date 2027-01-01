namespace VoxelEngine.Entities;

/// <summary>
/// What kind of blow a mob hit is, which decides what can stop it: a raised guard turns a <see cref="Melee"/>
/// blow from the front, only a shield turns a <see cref="Heavy"/> one, any guard stops a <see cref="Projectile"/>, and
/// nothing blocks an <see cref="Area"/> hit (a shockwave, a burst, a falling tree), which is dodged instead.
/// </summary>
public enum HitKind : byte
{
    /// <summary>A swing, bite, claw or body blow from in front: any raised guard turns it.</summary>
    Melee,

    /// <summary>A crushing blow (a boss's bludgeon, a charging body): only a shield turns it.</summary>
    Heavy,

    /// <summary>Something thrown, shot or spat: any guard stops it from the front.</summary>
    Projectile,

    /// <summary>A shockwave, burst, eruption or shove: never blocked, dodged by leaving it or jumping it.</summary>
    Area,
}
