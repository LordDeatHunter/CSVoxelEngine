using Silk.NET.Vulkan;

namespace Voxelite.Graphics.Vulkan;

/// <summary>One allocation that backs pages of a sparse buffer, and the memory type it came from.</summary>
internal readonly record struct PageMemory(DeviceMemory Memory, ulong Size, uint Type);
