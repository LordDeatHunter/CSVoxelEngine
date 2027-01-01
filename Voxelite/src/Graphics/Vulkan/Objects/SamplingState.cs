using Silk.NET.OpenGL;
using Sampler = Silk.NET.Vulkan.Sampler;

namespace VoxelEngine.Graphics.Vulkan.Objects;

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
