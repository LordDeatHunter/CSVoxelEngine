
namespace VoxelEngine.Graphics.Vulkan.Shaders;

/// <summary>A plain uniform: where its elements sit in the block every stage of the program shares.</summary>
internal sealed record GlslUniform(string Name, GlslType Type, int Count, int Offset, int Stride);

/// <summary>A sampler or image uniform: its descriptor, and the texture or image unit its first element starts at.</summary>
internal sealed record GlslOpaque(string Name, string Type, int Count, int Binding, bool IsImage, int Unit);

/// <summary>A vertex shader input.</summary>
internal sealed record GlslInput(int Location, GlslType Type);

/// <summary>A program rewritten for Vulkan: one source per stage, and what the backend needs to feed it.</summary>
internal sealed record GlslProgram(string[] Sources, GlslUniform[] Uniforms, GlslOpaque[] Opaques, int[] StorageBindings,
    GlslInput[] Inputs, int BlockBytes);
