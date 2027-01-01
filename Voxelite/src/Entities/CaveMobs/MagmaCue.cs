namespace VoxelEngine.Entities.CaveMobs;

/// <summary>A moment of a <see cref="MagmaElemental"/>'s clips the show answers (<see cref="MagmaElemental.TryTakeCue"/>),
/// raised from the clip's own events, so the authoritative world and a client's mirror play it alike.</summary>
public enum MagmaCue : byte
{
    /// <summary>The body breaks the lava's surface (the emerge and the entrance).</summary>
    Surface,

    /// <summary>It roars (the entrance and the roar between two phases).</summary>
    Roar,

    /// <summary>Dying, a part of it runs down into the lava (the arms, then the slumping body).</summary>
    Melt,

    /// <summary>The lava closes over it: a dive's or its death's <c>sink</c> event.</summary>
    Sink,
}
