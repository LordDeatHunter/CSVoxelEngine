using System;
using Silk.NET.Vulkan;
using Sampler = Silk.NET.Vulkan.Sampler;

namespace VoxelEngine.Graphics.Vulkan.Objects;

/// <summary>A Vulkan image, shared by a texture and the views made of it, and what each of its levels was last used for.</summary>
internal sealed class VulkanImage
{
    internal required Image Handle { get; init; }
    internal required GpuAllocation Memory { get; init; }
    internal required Format Format { get; init; }
    internal required ImageAspectFlags Aspect { get; init; }
    internal required uint Width { get; init; }
    internal required uint Height { get; init; }
    internal required int Levels { get; init; }
    internal required int Layers { get; init; }

    /// <summary>Per level, its last use in recording order.</summary>
    internal ImageUse[] Uses = [];

    /// <summary>Scratch of <see cref="ImageBarriers.Transition"/>: the state its open barrier leaves.</summary>
    internal ImageUse Previous;

    internal ulong LastMainUse;

    /// <summary>How many textures (the owner and its views) hold it.</summary>
    internal int Holders = 1;

    internal (uint Width, uint Height) SizeOf(int level) => (Math.Max(1, Width >> level), Math.Max(1, Height >> level));
}
