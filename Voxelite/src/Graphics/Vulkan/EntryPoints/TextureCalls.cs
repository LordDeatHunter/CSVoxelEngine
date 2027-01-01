using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using Silk.NET.Vulkan;
using VoxelEngine.Graphics.Vulkan.Objects;

namespace VoxelEngine.Graphics.Vulkan.EntryPoints;

/// <summary>Texture and sampler objects.</summary>
internal static unsafe class TextureCalls
{
    private static VulkanBackend Vk => EntryPointTable.Backend;
    private static GlBindings Bindings => Vk.Bindings;

    [UnmanagedCallersOnly]
    private static void GenTextures(int count, uint* names)
    {
        for (var i = 0; i < count; i++) names[i] = Vk.Textures.Create(false);
    }

    [UnmanagedCallersOnly]
    private static void CreateTextures(GLEnum target, int count, uint* names)
    {
        for (var i = 0; i < count; i++) names[i] = Vk.Textures.Create(target == GLEnum.Texture2DArray);
    }

    [UnmanagedCallersOnly]
    private static void DeleteTextures(int count, uint* names)
    {
        for (var i = 0; i < count; i++)
        {
            if (Vk.Textures.Find(names[i]) is not { } texture) continue;
            // Its last draws, and a clear it is still owed, come before its image goes
            if (Vk.Recorder.Target.Holds(texture)) Vk.Recorder.Interrupt();
            Vk.Recorder.Unbind(texture);
            Vk.Textures.Delete(names[i]);
        }
    }

    [UnmanagedCallersOnly] private static void ActiveTexture(GLEnum unit) => Bindings.ActiveUnit = unit - GLEnum.Texture0;

    [UnmanagedCallersOnly]
    private static void BindTexture(GLEnum target, uint name)
    {
        var array = IsArray(target);
        var texture = Vk.Textures.Find(name);
        // A generated name gets its kind from its first binding
        if (texture is { Image: null }) texture.IsArray = array;
        Vk.Recorder.BindTexture(Bindings.ActiveUnit, array, texture);
    }

    [UnmanagedCallersOnly]
    private static void BindTextureUnit(uint unit, uint name)
    {
        if (Vk.Textures.Find(name) is { } texture)
        {
            Vk.Recorder.BindTexture((int)unit, texture.IsArray, texture);
            return;
        }
        Vk.Recorder.BindTexture((int)unit, false, null);
        Vk.Recorder.BindTexture((int)unit, true, null);
    }

    private static bool IsArray(GLEnum target) => target switch
    {
        GLEnum.Texture2D => false,
        GLEnum.Texture2DArray => true,
        _ => throw new VulkanException($"texture target {target} is not implemented"),
    };

    private static GlTexture Bound(GLEnum target) => Vk.Recorder.BoundTexture(Bindings.ActiveUnit, IsArray(target))
        ?? throw new VulkanException($"no texture is bound to {target}");

    private static GlTexture Named(uint name) => Vk.Textures.Find(name) ?? throw new VulkanException($"there is no texture {name}");

    [UnmanagedCallersOnly]
    private static void BindImageTexture(uint unit, uint name, int level, byte layered, int layer, GLEnum access, GLEnum format) =>
        Vk.Recorder.BindImage((int)unit, Vk.Textures.Find(name), level);

    [UnmanagedCallersOnly] private static void TexParameteri(GLEnum target, GLEnum name, int value) => SetParameter(Bound(target), name, value);
    [UnmanagedCallersOnly] private static void TexParameterf(GLEnum target, GLEnum name, float value) => SetParameter(Bound(target), name, value);
    [UnmanagedCallersOnly] private static void TexParameterfv(GLEnum target, GLEnum name, float* values) => SetParameter(Bound(target), name, *values);
    [UnmanagedCallersOnly] private static void TextureParameteri(uint texture, GLEnum name, int value) => SetParameter(Named(texture), name, value);
    [UnmanagedCallersOnly] private static void TextureParameterf(uint texture, GLEnum name, float value) => SetParameter(Named(texture), name, value);

    private static void SetParameter(GlTexture texture, GLEnum name, float value)
    {
        Apply(ref texture.Sampling, name, value);
        texture.Sampler = default;
        Vk.Recorder.TexturesChanged();
    }

    private static void Apply(ref SamplingState state, GLEnum name, float value)
    {
        var choice = (GLEnum)(int)value;
        switch (name)
        {
            case GLEnum.TextureMinFilter: state.MinFilter = choice; break;
            case GLEnum.TextureMagFilter: state.MagFilter = choice; break;
            case GLEnum.TextureWrapS: state.WrapS = choice; break;
            case GLEnum.TextureWrapT: state.WrapT = choice; break;
            case GLEnum.TextureCompareMode: state.CompareMode = choice; break;
            case GLEnum.TextureCompareFunc: state.CompareFunc = choice; break;
            case GLEnum.TextureMaxAnisotropy: state.Anisotropy = value; break;
            case GLEnum.TextureMaxLevel: state.MaxLevel = (int)value; break;
            // The engine's borders are all one or all zero, the two Vulkan has built in
            case GLEnum.TextureBorderColor: state.WhiteBorder = value > 0.5f; break;
            default: throw new VulkanException($"texture parameter {name} is not implemented");
        }
    }

    // Storage may replace an image the current framebuffer draws into
    private static void Allocate(GlTexture texture, GLEnum format, int width, int height, int levels, int layers)
    {
        var attached = Vk.Recorder.Target.Holds(texture);
        if (attached) Vk.Recorder.Interrupt();
        Vk.Textures.Allocate(texture, Vk.Textures.FormatOf(format), (uint)width, (uint)height, levels, layers);
        if (attached) Vk.Recorder.TargetChanged();
        Vk.Recorder.TexturesChanged();
    }

    [UnmanagedCallersOnly]
    private static void TexImage2D(GLEnum target, int level, int internalFormat, int width, int height, int border, GLEnum format,
        GLEnum type, void* pixels)
    {
        if (level != 0) throw new VulkanException("glTexImage2D of a mipmap level is not implemented");
        var texture = Bound(target);
        Allocate(texture, (GLEnum)internalFormat, width, height, 1, 1);
        if (pixels != null) Vk.Textures.Upload(texture, 0, 0, 0, 0, (uint)width, (uint)height, 1, pixels, Bindings.UnpackAlignment);
    }

    [UnmanagedCallersOnly]
    private static void TexImage3D(GLEnum target, int level, int internalFormat, int width, int height, int depth, int border,
        GLEnum format, GLEnum type, void* pixels)
    {
        if (level != 0) throw new VulkanException("glTexImage3D of a mipmap level is not implemented");
        var texture = Bound(target);
        // Vulkan fixes the level count now: an array texture gets its mipmaps generated next, up to its maximum level
        var levels = Math.Min(BitOperations.Log2((uint)Math.Max(width, height)), texture.Sampling.MaxLevel) + 1;
        Allocate(texture, (GLEnum)internalFormat, width, height, levels, depth);
        if (pixels != null)
            Vk.Textures.Upload(texture, 0, 0, 0, 0, (uint)width, (uint)height, (uint)depth, pixels, Bindings.UnpackAlignment);
    }

    [UnmanagedCallersOnly]
    private static void TexStorage2D(GLEnum target, int levels, GLEnum format, int width, int height) =>
        Allocate(Bound(target), format, width, height, levels, 1);

    [UnmanagedCallersOnly]
    private static void TexStorage3D(GLEnum target, int levels, GLEnum format, int width, int height, int depth) =>
        Allocate(Bound(target), format, width, height, levels, depth);

    [UnmanagedCallersOnly]
    private static void TextureStorage2D(uint texture, int levels, GLEnum format, int width, int height) =>
        Allocate(Named(texture), format, width, height, levels, 1);

    [UnmanagedCallersOnly]
    private static void TexSubImage2D(GLEnum target, int level, int x, int y, int width, int height, GLEnum format, GLEnum type, void* pixels) =>
        Vk.Textures.Upload(Bound(target), level, x, y, 0, (uint)width, (uint)height, 1, pixels, Bindings.UnpackAlignment);

    [UnmanagedCallersOnly]
    private static void TexSubImage3D(GLEnum target, int level, int x, int y, int layer, int width, int height, int depth, GLEnum format,
        GLEnum type, void* pixels) =>
        Vk.Textures.Upload(Bound(target), level, x, y, layer, (uint)width, (uint)height, (uint)depth, pixels, Bindings.UnpackAlignment);

    [UnmanagedCallersOnly] private static void GenerateMipmap(GLEnum target) => Vk.Textures.GenerateMipmaps(Bound(target));

    [UnmanagedCallersOnly]
    private static void TextureView(uint view, GLEnum target, uint source, GLEnum format, uint firstLevel, uint levels, uint firstLayer, uint layers) =>
        VulkanTextures.ShareImage(Named(view), Named(source), (int)firstLayer, (int)layers);

    [UnmanagedCallersOnly]
    private static void CopyTexSubImage2D(GLEnum target, int level, int toX, int toY, int x, int y, int width, int height)
    {
        if (level != 0 || toX != 0 || toY != 0 || x != 0 || y != 0) throw new VulkanException("glCopyTexSubImage2D copies only from corner to corner");
        var texture = Bound(target);
        var read = Bindings.Framebuffers[Bindings.ReadFramebuffer];
        var depth = texture.Image?.Aspect == ImageAspectFlags.DepthBit;
        var source = (depth ? read.Depth : read.Colors[0])?.Image ?? throw new VulkanException("glCopyTexSubImage2D has nothing to copy from");
        Vk.Textures.Copy(source, depth ? 0 : read.ColorLevels[0], texture, (uint)width, (uint)height);
    }

    [UnmanagedCallersOnly]
    private static void ClearTexImage(uint texture, int level, GLEnum format, GLEnum type, void* data)
    {
        var color = (float*)data;
        Vk.Textures.Clear(Named(texture), color == null ? default : new ClearColorValue(color[0], color[1], color[2], 1f), 1f);
    }

    [UnmanagedCallersOnly]
    private static void CreateSamplers(int count, uint* names)
    {
        for (var i = 0; i < count; i++) names[i] = Vk.Textures.CreateSampler();
    }

    [UnmanagedCallersOnly]
    private static void DeleteSamplers(int count, uint* names)
    {
        for (var i = 0; i < count; i++) Vk.Textures.DeleteSampler(names[i]);
    }

    [UnmanagedCallersOnly] private static void BindSampler(uint unit, uint name) => Vk.Recorder.BindSampler((int)unit, Vk.Textures.FindSampler(name));
    [UnmanagedCallersOnly] private static void SamplerParameteri(uint sampler, GLEnum name, int value) => SetSampler(sampler, name, value);
    [UnmanagedCallersOnly] private static void SamplerParameterf(uint sampler, GLEnum name, float value) => SetSampler(sampler, name, value);

    private static void SetSampler(uint name, GLEnum parameter, float value)
    {
        if (Vk.Textures.FindSampler(name) is not { } sampler) return;
        Apply(ref sampler.Sampling, parameter, value);
        sampler.Sampler = default;
        Vk.Recorder.TexturesChanged();
    }
}
