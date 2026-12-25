using Silk.NET.OpenGL;

namespace VoxelEngine.Graphics.Vulkan.Objects;

/// <summary>One attribute of a vertex array, as <c>glVertexAttribPointer</c> left it.</summary>
internal struct GlAttribute
{
    internal bool Enabled, Normalized, Integer;
    internal GlBuffer? Buffer;
    internal int Size;
    internal GLEnum Type;
    internal uint Stride, Divisor;
    internal ulong Offset;
}
