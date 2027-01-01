namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>What a T-rex's clip just did to the world, for the side that decides it to bill (<see cref="TRex.TryTakeBlow"/>).</summary>
public enum TRexBlow : byte
{
    None,
    Bite,
    Grab,
    Throw,
    Tail,
    Stomp,
    Roar,

    /// <summary>It rammed the rock before it on purpose: stones come down on whoever is out of its reach.</summary>
    Ram,

    /// <summary>Its charge ran into rock: a few stones come down.</summary>
    Crash,
}
