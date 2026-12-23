namespace VoxelEngine.Magic.Arcana;

/// <summary>What pouring gas into an orb did (<see cref="OrbFilling.Pour"/>).</summary>
/// <param name="Fill">The orb's contents after.</param>
/// <param name="Taken">Units the orb took; the rest stays in the pipe.</param>
/// <param name="Full">Whether the orb is now full: the caller swaps the partial orb for one filled <see cref="OrbItem"/>.</param>
public readonly record struct OrbPour(OrbFillComponent Fill, int Taken, bool Full);
