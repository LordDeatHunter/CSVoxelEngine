using System.Collections.Generic;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using Silk.NET.Vulkan;
using VoxelEngine.Graphics.Vulkan.Objects;

namespace VoxelEngine.Graphics.Vulkan.EntryPoints;

/// <summary>Framebuffer objects and renderbuffers, clears and reads of them.</summary>
internal static unsafe class FramebufferCalls
{
    private static VulkanBackend Vk => EntryPointTable.Backend;
    private static GlBindings Bindings => Vk.Bindings;

    [UnmanagedCallersOnly] private static void GenFramebuffers(int count, uint* names) => Create(count, names);
    [UnmanagedCallersOnly] private static void CreateFramebuffers(int count, uint* names) => Create(count, names);

    private static void Create(int count, uint* names)
    {
        for (var i = 0; i < count; i++)
        {
            names[i] = Bindings.NextFramebuffer++;
            Bindings.Framebuffers[names[i]] = new GlFramebuffer();
        }
    }

    [UnmanagedCallersOnly]
    private static void DeleteFramebuffers(int count, uint* names)
    {
        for (var i = 0; i < count; i++)
        {
            if (names[i] == 0) continue;
            if (Bindings.DrawFramebuffer == names[i]) Bind(true, false, 0);
            if (Bindings.ReadFramebuffer == names[i]) Bind(false, true, 0);
            Bindings.Framebuffers.Remove(names[i]);
        }
    }

    [UnmanagedCallersOnly]
    private static void BindFramebuffer(GLEnum target, uint name) =>
        Bind(target != GLEnum.ReadFramebuffer, target != GLEnum.DrawFramebuffer, name);

    private static void Bind(bool draw, bool read, uint name)
    {
        if (read) Bindings.ReadFramebuffer = name;
        if (!draw) return;
        Bindings.DrawFramebuffer = name;
        Vk.Recorder.Target = Bindings.Framebuffers[name];
    }

    [UnmanagedCallersOnly]
    private static void FramebufferTexture2D(GLEnum target, GLEnum attachment, GLEnum textureTarget, uint texture, int level) =>
        Attach(Bindings.Framebuffers[Bindings.DrawFramebuffer], attachment, Vk.Textures.Find(texture), level);

    [UnmanagedCallersOnly]
    private static void NamedFramebufferTexture(uint framebuffer, GLEnum attachment, uint texture, int level) =>
        Attach(Bindings.Framebuffers[framebuffer], attachment, Vk.Textures.Find(texture), level);

    private static void Attach(GlFramebuffer framebuffer, GLEnum attachment, GlTexture? texture, int level)
    {
        var current = Vk.Recorder.Target == framebuffer;
        if (current) Vk.Recorder.Interrupt();
        if (attachment == GLEnum.DepthAttachment)
        {
            if (level != 0) throw new VulkanException("a depth attachment below the first level is not implemented");
            framebuffer.Depth = texture;
        }
        else
        {
            var index = attachment - GLEnum.ColorAttachment0;
            framebuffer.Colors[index] = texture;
            framebuffer.ColorLevels[index] = level;
        }
        if (current) Vk.Recorder.TargetChanged();
    }

    [UnmanagedCallersOnly] private static GLEnum CheckFramebufferStatus(GLEnum target) => Status(Bindings.DrawFramebuffer);
    [UnmanagedCallersOnly] private static GLEnum CheckNamedFramebufferStatus(uint framebuffer, GLEnum target) => Status(framebuffer);

    private static GLEnum Status(uint name) =>
        Bindings.Framebuffers[name].Size.Width > 0 ? GLEnum.FramebufferComplete : GLEnum.FramebufferIncompleteMissingAttachment;

    [UnmanagedCallersOnly]
    private static void DrawBuffer(GLEnum buffer) => SetDrawn(Bindings.DrawFramebuffer, 1, &buffer);

    // Reads and copies always take the first color attachment, GL's default
    [UnmanagedCallersOnly] private static void ReadBuffer(GLEnum buffer) { }

    [UnmanagedCallersOnly]
    private static void NamedFramebufferDrawBuffers(uint framebuffer, int count, GLEnum* buffers) => SetDrawn(framebuffer, count, buffers);

    private static void SetDrawn(uint name, int count, GLEnum* buffers)
    {
        var framebuffer = Bindings.Framebuffers[name];
        for (var i = 0; i < GlFramebuffer.MaxColors; i++)
        {
            var buffer = i < count ? buffers[i] : GLEnum.None;
            if (buffer != GLEnum.None && name != 0 && buffer != GLEnum.ColorAttachment0 + i)
                throw new VulkanException("a draw buffer must write the attachment of its own number");
            framebuffer.Drawn[i] = buffer != GLEnum.None;
        }
        if (Vk.Recorder.Target == framebuffer) Vk.Recorder.PipelineChanged();
    }

    [UnmanagedCallersOnly]
    private static void GenRenderbuffers(int count, uint* names)
    {
        for (var i = 0; i < count; i++)
        {
            names[i] = Bindings.NextRenderbuffer++;
            Bindings.Renderbuffers[names[i]] = new GlTexture();
        }
    }

    [UnmanagedCallersOnly]
    private static void DeleteRenderbuffers(int count, uint* names)
    {
        for (var i = 0; i < count; i++)
        {
            if (!Bindings.Renderbuffers.Remove(names[i], out var renderbuffer)) continue;
            if (Vk.Recorder.Target.Holds(renderbuffer)) Vk.Recorder.Interrupt();
            Vk.Textures.ReleaseStorage(renderbuffer);
        }
    }

    [UnmanagedCallersOnly] private static void BindRenderbuffer(GLEnum target, uint name) => Bindings.Renderbuffer = name;

    [UnmanagedCallersOnly]
    private static void RenderbufferStorage(GLEnum target, GLEnum format, int width, int height) =>
        Vk.Textures.Allocate(Bindings.Renderbuffers[Bindings.Renderbuffer], Vk.Textures.FormatOf(format), (uint)width, (uint)height, 1, 1);

    [UnmanagedCallersOnly]
    private static void FramebufferRenderbuffer(GLEnum target, GLEnum attachment, GLEnum renderbufferTarget, uint renderbuffer) =>
        Attach(Bindings.Framebuffers[Bindings.DrawFramebuffer], attachment, Bindings.Renderbuffers.GetValueOrDefault(renderbuffer), 0);

    [UnmanagedCallersOnly]
    private static void Clear(uint mask) => Vk.Recorder.Clear((mask & (uint)ClearBufferMask.ColorBufferBit) != 0,
        (mask & (uint)ClearBufferMask.DepthBufferBit) != 0, Vk.Recorder.State.ClearColor);

    [UnmanagedCallersOnly]
    private static void ClearNamedFramebufferfv(uint framebuffer, GLEnum buffer, int index, float* value)
    {
        if (buffer != GLEnum.Color || index != 0) throw new VulkanException("glClearNamedFramebuffer clears only the first color attachment");
        var bound = Vk.Recorder.Target;
        Vk.Recorder.Target = Bindings.Framebuffers[framebuffer];
        Vk.Recorder.Clear(true, false, new ClearColorValue(value[0], value[1], value[2], value[3]));
        Vk.Recorder.Target = bound;
    }

    [UnmanagedCallersOnly]
    private static void ReadPixels(int x, int y, int width, int height, GLEnum format, GLEnum type, void* pixels)
    {
        if (format != GLEnum.Rgba || type != GLEnum.UnsignedByte) throw new VulkanException("glReadPixels reads only RGBA bytes");
        var read = Bindings.Framebuffers[Bindings.ReadFramebuffer];
        Vk.Textures.Read(read.Colors[0]?.Image ?? throw new VulkanException("glReadPixels has nothing to read"), read.ColorLevels[0],
            x, y, (uint)width, (uint)height, pixels);
    }
}
