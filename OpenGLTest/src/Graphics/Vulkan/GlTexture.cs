using System;
using System.Collections.Generic;
using Silk.NET.OpenGL;
using Silk.NET.Vulkan;
using Sampler = Silk.NET.Vulkan.Sampler;

namespace VoxelEngine.Graphics.Vulkan;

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

/// <summary>What a GL texture or sampler object says about filtering, in GL's terms.</summary>
internal record struct SamplingState()
{
    internal GLEnum MinFilter = GLEnum.NearestMipmapLinear;
    internal GLEnum MagFilter = GLEnum.Linear;
    internal GLEnum WrapS = GLEnum.Repeat;
    internal GLEnum WrapT = GLEnum.Repeat;
    internal GLEnum CompareMode = GLEnum.None;
    internal GLEnum CompareFunc = GLEnum.Lequal;
    internal float Anisotropy = 1f;
    internal int MaxLevel = 1000;
    internal bool WhiteBorder;
}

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

/// <summary>One GL sampler object.</summary>
internal sealed class GlSampler
{
    internal SamplingState Sampling = new();
    internal Sampler Sampler;
}

/// <summary>One GL framebuffer object: its attachments and which color ones are drawn into.</summary>
internal sealed class GlFramebuffer
{
    internal const int MaxColors = 2;

    internal readonly GlTexture?[] Colors = new GlTexture?[MaxColors];
    internal readonly int[] ColorLevels = new int[MaxColors];
    internal readonly bool[] Drawn = [true, false];
    internal GlTexture? Depth;

    /// <summary>Clears asked for while no pass was open, done by the next pass's load.</summary>
    internal readonly ClearColorValue?[] PendingColor = new ClearColorValue?[MaxColors];
    internal float? PendingDepth;

    internal bool HasPending => PendingDepth != null || PendingColor[0] != null || PendingColor[1] != null;

    internal (uint Width, uint Height) Size
    {
        get
        {
            for (var i = 0; i < MaxColors; i++)
                if (Colors[i]?.Image is { } color) return color.SizeOf(ColorLevels[i]);
            return Depth?.Image is { } depth ? (depth.Width, depth.Height) : (0, 0);
        }
    }

    internal bool Holds(GlTexture texture) => Holds(texture.Image);

    /// <summary>Whether <paramref name="image"/> is one of its attachments.</summary>
    internal bool Holds(VulkanImage? image) =>
        image != null && (Colors[0]?.Image == image || Colors[1]?.Image == image || Depth?.Image == image);
}
