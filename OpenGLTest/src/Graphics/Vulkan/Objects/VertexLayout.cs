using Silk.NET.Vulkan;

namespace VoxelEngine.Graphics.Vulkan.Objects;

/// <summary>A pipeline's vertex input, shared by every vertex array and program that come to the same one.
/// <see cref="Sources"/> names, per binding, the attribute whose buffer it reads and the byte its records start at; -1 is the constant an
/// attribute without data reads.</summary>
internal sealed record VertexLayout(int Id, VertexInputBindingDescription[] Bindings, VertexInputAttributeDescription[] Attributes,
    (int Attribute, ulong Base)[] Sources);
