using Silk.NET.Vulkan;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>A range of GPU memory handed out by <see cref="VulkanMemory"/>. <see cref="Mapped"/> is its CPU address, null
/// for memory the CPU cannot see.</summary>
internal readonly unsafe record struct GpuAllocation(MemoryBlock? Block, ulong Offset, ulong Size)
{
    internal DeviceMemory Memory => Block!.Memory;
    internal byte* Mapped => Block == null || Block.Mapped == null ? null : Block.Mapped + Offset;
}
