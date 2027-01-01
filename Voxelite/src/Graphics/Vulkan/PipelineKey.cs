using Silk.NET.Vulkan;
using BlendFactor = Silk.NET.Vulkan.BlendFactor;
using DynamicState = Silk.NET.Vulkan.DynamicState;
using PolygonMode = Silk.NET.Vulkan.PolygonMode;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>Everything a pipeline is built for; what is not here (viewport, culling, depth state, depth bias) is set while
/// recording.</summary>
internal readonly record struct PipelineKey(int Program, int VertexLayout, uint Blend, ColorComponentFlags Mask0,
    ColorComponentFlags Mask1, Format Color0, Format Color1, Format Depth, PipelineCreateFlags Loops);
