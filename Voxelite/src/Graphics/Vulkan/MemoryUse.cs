
namespace VoxelEngine.Graphics.Vulkan;

/// <summary>Where a resource's memory should live.</summary>
internal enum MemoryUse
{
    /// <summary>The card's own memory, written through copies.</summary>
    Device,
    /// <summary>Written by the CPU and read by the GPU: the card's memory where the CPU can map it, else system memory.</summary>
    Upload,
    /// <summary>System memory the CPU writes and a copy reads.</summary>
    Staging,
    /// <summary>Cached system memory the CPU reads back.</summary>
    Readback,
}
