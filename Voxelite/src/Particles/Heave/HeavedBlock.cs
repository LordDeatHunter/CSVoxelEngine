using System.Numerics;

namespace VoxelEngine.Particles.Heave;

/// <summary>One ground block of a <see cref="GroundHeave"/>: the center of its cell, its block, the biome tint its copy
/// wears (white for an untinted block), when it starts to move on the heave's clock (a slam's later the farther it stands
/// from the strike), how high it rises, for how many <see cref="Seconds"/>, and whether it <see cref="Trembles"/> (a
/// wind-up's warning shiver, growing until it ends) rather than popping up and settling back once. One of a
/// <see cref="GroundWave"/> names its <paramref name="Wave"/>, whose crest alone says how high it stands.</summary>
public readonly record struct HeavedBlock(Vector3 Center, ushort BlockId, Vector3 Tint, float Start, float Height,
    float Seconds, bool Trembles = false, GroundWave? Wave = null);
