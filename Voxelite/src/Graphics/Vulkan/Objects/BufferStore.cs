using VkBuffer = Silk.NET.Vulkan.Buffer;

namespace VoxelEngine.Graphics.Vulkan.Objects;

/// <summary>How a GL buffer's storage is kept, decided by the call that allocated it.</summary>
internal enum BufferStore : byte
{
    None,
    /// <summary>Card memory written through copies: meshes and the chunk pools.</summary>
    Device,
    /// <summary>CPU-writable memory that is swapped for a fresh piece whenever the GPU may still read the old one: the
    /// per-frame vertex batches, which are refilled from the start and drawn only as far as they were.</summary>
    Streaming,
    /// <summary>CPU-writable memory the engine maps for good and fences itself.</summary>
    Mapped,
    /// <summary>Reserved addresses with memory bound piece by piece.</summary>
    Sparse,
}
