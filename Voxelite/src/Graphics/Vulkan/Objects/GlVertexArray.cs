using System.Collections.Generic;

namespace VoxelEngine.Graphics.Vulkan.Objects;

/// <summary>One GL vertex array object.</summary>
internal sealed class GlVertexArray
{
    internal const int MaxAttributes = 16;

    internal readonly GlAttribute[] Attributes = new GlAttribute[MaxAttributes];
    internal GlBuffer? Indices;

    /// <summary>The layout per program that drew with it, dropped when an attribute changes.</summary>
    internal readonly Dictionary<int, VertexLayout> Layouts = [];
}
