using Sampler = Silk.NET.Vulkan.Sampler;

namespace Voxelite.Graphics.Vulkan.Objects;

/// <summary>One GL sampler object.</summary>
internal sealed class GlSampler
{
    internal SamplingState Sampling = new();
    internal Sampler Sampler;
}
