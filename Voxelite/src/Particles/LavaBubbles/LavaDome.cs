namespace VoxelEngine.Particles.LavaBubbles;

/// <summary>A bubble's dome at one moment: its half width and height in blocks, how hard its skin strains and how far it
/// has torn open (both 0..1).</summary>
internal readonly record struct LavaDome(float Width, float Height, float Strain, float Torn);
