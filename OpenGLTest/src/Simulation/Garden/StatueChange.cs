namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// What has changed about one statue since it was carved, by its lower cell: what is saved (all but the crumbling) and sent
/// (<see cref="Networking.StatueNetCodec"/>).
/// </summary>
/// <param name="Cell">The statue's lower world cell.</param>
/// <param name="HeldId">The item in its hands, 0 for none.</param>
/// <param name="Sealed">Whether its hands have closed for good.</param>
/// <param name="HeadYaw">Where its head is turned to from its body, radians.</param>
/// <param name="HeadPitch">Where its head is lifted to, radians.</param>
/// <param name="CrumbleIn">Seconds until it breaks, null while it stands safely.</param>
public readonly record struct StatueChange((int X, int Y, int Z) Cell, ushort HeldId, bool Sealed, float HeadYaw,
    float HeadPitch, float? CrumbleIn = null);
