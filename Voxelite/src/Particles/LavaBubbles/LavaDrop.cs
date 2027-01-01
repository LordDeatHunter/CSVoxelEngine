using System.Numerics;

namespace VoxelEngine.Particles.LavaBubbles;

/// <summary>A drop of lava a burst flung, gone when it falls back to the surface it came from.</summary>
internal struct LavaDrop
{
    public Vector3 Position;
    public Vector3 Velocity;
    public float Size;
    public float Seed;
    public float FloorY;
}
