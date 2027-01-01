using System.Collections.Generic;
using Silk.NET.OpenGL;
using VoxelEngine.Graphics.Vulkan.Objects;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>The bindings GL calls act on that no draw reads: which buffer, texture unit, vertex array and framebuffers are
/// current, with the names a query gives back, and the objects that are nothing but names to the other components.</summary>
internal sealed class GlBindings(GlFramebuffer window)
{
    internal readonly Dictionary<uint, GlVertexArray> Arrays = [];
    internal readonly Dictionary<uint, GlFramebuffer> Framebuffers = new() { [0] = window };
    internal readonly Dictionary<uint, GlTexture> Renderbuffers = [];
    internal readonly Dictionary<GLEnum, uint> Buffers = [];

    internal uint NextArray = 1, NextFramebuffer = 1, NextRenderbuffer = 1;
    internal uint Array, DrawFramebuffer, ReadFramebuffer, Renderbuffer;
    internal int ActiveUnit;
    internal uint UnpackAlignment = 4;
    internal GLEnum Error = GLEnum.NoError;
}
