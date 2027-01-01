using VkBuffer = Silk.NET.Vulkan.Buffer;

namespace VoxelEngine.Graphics.Vulkan.Objects;

/// <summary>One GL buffer object and the Vulkan buffer behind it now.</summary>
internal sealed class GlBuffer
{
    internal VkBuffer Handle;
    internal GpuAllocation Memory;
    internal ulong Size;
    internal BufferStore Store;

    /// <summary>The last submission that read or wrote it.</summary>
    internal ulong LastUse;

    /// <summary>The last submission whose call-order commands (not its uploads) used it.</summary>
    internal ulong LastMainUse;
}
