using System.Collections.Generic;
using Silk.NET.Vulkan;
using Sampler = Silk.NET.Vulkan.Sampler;

namespace VoxelEngine.Graphics.Vulkan.Objects;

/// <summary>One GL texture object: its image, the part of it that it shows, and its sampling state.</summary>
internal sealed class GlTexture
{
    internal bool IsArray;
    internal VulkanImage? Image;
    internal int BaseLayer;
    internal int Layers = 1;
    internal SamplingState Sampling = new();

    /// <summary>The sampler for <see cref="Sampling"/>; default until asked for, and again after a change.</summary>
    internal Sampler Sampler;

    /// <summary>The view the shaders sample, over every level.</summary>
    internal ImageView SampledView;

    /// <summary>One-level views, for attachments and storage images.</summary>
    internal readonly Dictionary<int, ImageView> LevelViews = [];
}
