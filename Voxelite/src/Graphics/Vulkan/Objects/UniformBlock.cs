using VkBuffer = Silk.NET.Vulkan.Buffer;

namespace VoxelEngine.Graphics.Vulkan.Objects;

/// <summary>The values of one of a program's two uniform blocks, and where they were last copied to for the GPU.</summary>
internal sealed class UniformBlock(int binding, int bytes)
{
    internal int Binding { get; } = binding;
    internal byte[] Bytes { get; } = new byte[bytes];

    /// <summary>Whether <see cref="Bytes"/> changed since the last copy.</summary>
    internal bool Dirty = true;

    /// <summary>Where the last copy is, good within the submission <see cref="Serial"/>.</summary>
    internal VkBuffer Buffer;
    internal ulong Offset;
    internal ulong Serial;
}
