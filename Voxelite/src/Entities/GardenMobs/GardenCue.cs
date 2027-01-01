using System;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// What a garden mob's body just did that is worth a sound, a few chips or a jolt (<see cref="GardenMob.TakeCues"/>). The
/// simulating world and a client's mirror raise the same ones from the clips they both play, so none rides the wire.
/// </summary>
[Flags]
public enum GardenCue : ushort
{
    None = 0,

    /// <summary>Stone cracks loose: a statue wakes, or breaks.</summary>
    Crack = 1,

    /// <summary>The first heavy step off its spot.</summary>
    Step = 2,

    /// <summary>A blow swung through (a fist, a claw, a gore).</summary>
    Swing = 4,

    /// <summary>Both fists hit the ground.</summary>
    Slam = 8,

    /// <summary>A bush bursts out of the ground.</summary>
    Burst = 16,

    /// <summary>A leap leaves the ground.</summary>
    Leap = 32,

    /// <summary>A seed or a fan of them leaves.</summary>
    Shoot = 64,

    /// <summary>A bloom's petals shut.</summary>
    Shut = 128,

    /// <summary>A hoof scrapes the ground.</summary>
    Paw = 256,

    /// <summary>A charge sets off.</summary>
    Charge = 512,

    /// <summary>A charge ran into a wall.</summary>
    Stun = 1024,
}
