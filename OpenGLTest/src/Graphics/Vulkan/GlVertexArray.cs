using System.Collections.Generic;
using Silk.NET.OpenGL;
using Silk.NET.Vulkan;

namespace VoxelEngine.Graphics.Vulkan;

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

/// <summary>A pipeline's vertex input, shared by every vertex array and program that come to the same one.
/// <see cref="Sources"/> names, per binding, the attribute whose buffer it reads and the byte its records start at; -1 is the constant an
/// attribute without data reads.</summary>
internal sealed record VertexLayout(int Id, VertexInputBindingDescription[] Bindings, VertexInputAttributeDescription[] Attributes,
    (int Attribute, ulong Base)[] Sources);

/// <summary>One GL vertex array object.</summary>
internal sealed class GlVertexArray
{
    internal const int MaxAttributes = 16;

    internal readonly GlAttribute[] Attributes = new GlAttribute[MaxAttributes];
    internal GlBuffer? Indices;

    /// <summary>The layout per program that drew with it, dropped when an attribute changes.</summary>
    internal readonly Dictionary<int, VertexLayout> Layouts = [];
}
