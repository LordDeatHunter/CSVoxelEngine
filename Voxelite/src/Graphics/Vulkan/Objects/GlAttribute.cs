using Silk.NET.OpenGL;

namespace VoxelEngine.Graphics.Vulkan.Objects;

/// <summary>One attribute of a vertex array, as <c>glVertexAttribPointer</c> or the calls that set its format, binding and
/// buffer apart left it. <see cref="Offset"/> is the attribute's first byte in the buffer, <see cref="Relative"/> its place
/// in a vertex of <see cref="Binding"/>.</summary>
internal struct GlAttribute
{
    internal bool Enabled, Normalized, Integer;
    internal GlBuffer? Buffer;
    internal int Size;
    internal GLEnum Type;
    internal uint Stride, Divisor, Binding, Relative;
    internal ulong Offset;
}
