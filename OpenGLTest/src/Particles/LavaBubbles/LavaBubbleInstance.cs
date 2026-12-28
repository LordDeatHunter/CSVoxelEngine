using System.Numerics;
using System.Runtime.InteropServices;

namespace VoxelEngine.Particles.LavaBubbles;

/// <summary>What one instance of the bubble mesh is; the numbers are <c>lava-bubble-vertex.glsl</c>'s <c>fKind</c>.</summary>
internal enum LavaBubblePart
{
    Dome = 0,
    Ring = 1,
    Drop = 2,
}

/// <summary>One dome, ring or drop as the instance attributes of <c>lava-bubble-vertex.glsl</c> take it.</summary>
/// <param name="Place">Its place in the world (a dome's and a ring's on the still surface) and its radius.</param>
/// <param name="Shape">A dome's height, strain and torn share; a ring's progress in z; then the part.</param>
/// <param name="Look">Its seed and how bright the lava glows there right now.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct LavaBubbleInstance(Vector4 Place, Vector4 Shape, Vector2 Look)
{
    public const int Size = 40;

    public static LavaBubbleInstance Dome(in LavaBubble bubble, in LavaDome dome, float glow) =>
        new(new Vector4(bubble.Base, dome.Width), new Vector4(dome.Height, dome.Strain, dome.Torn, (float)LavaBubblePart.Dome),
            new Vector2(bubble.Seed, glow));

    public static LavaBubbleInstance Ring(in LavaBubble bubble, float radius, float progress, float glow) =>
        new(new Vector4(bubble.Base, radius), new Vector4(0f, 0f, progress, (float)LavaBubblePart.Ring), new Vector2(bubble.Seed, glow));

    public static LavaBubbleInstance Drop(in LavaDrop drop, float glow) =>
        new(new Vector4(drop.Position, drop.Size), new Vector4(drop.Size, 0f, 0f, (float)LavaBubblePart.Drop), new Vector2(drop.Seed, glow));
}
