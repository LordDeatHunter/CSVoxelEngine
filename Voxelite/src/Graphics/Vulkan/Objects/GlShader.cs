using Silk.NET.OpenGL;
using VkBuffer = Silk.NET.Vulkan.Buffer;

namespace VoxelEngine.Graphics.Vulkan.Objects;

/// <summary>One GL shader object: its source until the link that compiles it.</summary>
internal sealed class GlShader(ShaderType type)
{
    internal ShaderType Type { get; } = type;
    internal string Source = "";
}
