using System.Collections.Generic;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using Silk.NET.Vulkan;

namespace VoxelEngine.Graphics.Vulkan.EntryPoints;

/// <summary>Fixed-function state, queries of it, and what the driver says about itself.</summary>
internal static unsafe class StateCalls
{
    private const int SparsePageSize = 0x82F8;
    private const int NvxTotalMemoryKb = 0x9048;

    private static readonly Dictionary<string, nint> Strings = [];

    private static VulkanBackend Vk => EntryPointTable.Backend;
    private static RenderState State => Vk.Recorder.State;

    // Extensions the engine asks for by name and the backend serves its own way
    private static string[] Extensions => Vk.Buffers.PageBytes > 0
        ? ["GL_NVX_gpu_memory_info", "GL_ARB_sparse_buffer"] : ["GL_NVX_gpu_memory_info"];

    [UnmanagedCallersOnly] private static void Enable(GLEnum cap) => Set(cap, true);
    [UnmanagedCallersOnly] private static void Disable(GLEnum cap) => Set(cap, false);

    private static void Set(GLEnum cap, bool on)
    {
        ref var flag = ref Flag(cap);
        if (flag == on) return;
        flag = on;
        switch (cap)
        {
            case GLEnum.Blend: Vk.Recorder.PipelineChanged(); break;
            case GLEnum.ScissorTest: Vk.Recorder.ScissorChanged(); break;
            default: Vk.Recorder.RasterChanged(); break;
        }
    }

    private static ref bool Flag(GLEnum cap)
    {
        switch (cap)
        {
            case GLEnum.Blend: return ref State.Blend;
            case GLEnum.DepthTest: return ref State.DepthTest;
            case GLEnum.CullFace: return ref State.CullFace;
            case GLEnum.PolygonOffsetFill: return ref State.PolygonOffset;
            case GLEnum.ScissorTest: return ref State.ScissorTest;
            default: throw new VulkanException($"capability {cap} is not mapped to Vulkan state");
        }
    }

    [UnmanagedCallersOnly] private static byte IsEnabled(GLEnum cap) => Flag(cap) ? (byte)1 : (byte)0;

    [UnmanagedCallersOnly] private static void BlendFunc(GLEnum source, GLEnum target) => SetBlend(source, target, source, target);

    [UnmanagedCallersOnly]
    private static void BlendFuncSeparate(GLEnum sourceRgb, GLEnum targetRgb, GLEnum sourceAlpha, GLEnum targetAlpha) =>
        SetBlend(sourceRgb, targetRgb, sourceAlpha, targetAlpha);

    private static void SetBlend(GLEnum sourceRgb, GLEnum targetRgb, GLEnum sourceAlpha, GLEnum targetAlpha)
    {
        (State.BlendSrcRgb, State.BlendDstRgb, State.BlendSrcAlpha, State.BlendDstAlpha) = (sourceRgb, targetRgb, sourceAlpha, targetAlpha);
        Vk.Recorder.PipelineChanged();
    }

    [UnmanagedCallersOnly]
    private static void ColorMask(byte red, byte green, byte blue, byte alpha)
    {
        State.ColorMask = (red != 0 ? ColorComponentFlags.RBit : 0) | (green != 0 ? ColorComponentFlags.GBit : 0)
            | (blue != 0 ? ColorComponentFlags.BBit : 0) | (alpha != 0 ? ColorComponentFlags.ABit : 0);
        Vk.Recorder.PipelineChanged();
    }

    [UnmanagedCallersOnly]
    private static void DepthFunc(GLEnum function)
    {
        State.DepthFunc = function;
        Vk.Recorder.RasterChanged();
    }

    [UnmanagedCallersOnly]
    private static void DepthMask(byte on)
    {
        State.DepthMask = on != 0;
        Vk.Recorder.RasterChanged();
    }

    [UnmanagedCallersOnly]
    private static void CullFace(GLEnum mode)
    {
        State.CullMode = mode;
        Vk.Recorder.RasterChanged();
    }

    [UnmanagedCallersOnly]
    private static void PolygonOffset(float factor, float units)
    {
        (State.OffsetFactor, State.OffsetUnits) = (factor, units);
        Vk.Recorder.RasterChanged();
    }

    [UnmanagedCallersOnly]
    private static void Viewport(int x, int y, int width, int height)
    {
        State.Viewport = (x, y, width, height);
        Vk.Recorder.ViewportChanged();
    }

    [UnmanagedCallersOnly]
    private static void DepthRange(double near, double far)
    {
        (State.DepthNear, State.DepthFar) = ((float)near, (float)far);
        Vk.Recorder.ViewportChanged();
    }

    [UnmanagedCallersOnly]
    private static void Scissor(int x, int y, int width, int height)
    {
        State.Scissor = (x, y, width, height);
        Vk.Recorder.ScissorChanged();
    }

    [UnmanagedCallersOnly]
    private static void ClearColor(float red, float green, float blue, float alpha) => State.ClearColor = new ClearColorValue(red, green, blue, alpha);

    [UnmanagedCallersOnly]
    private static void PixelStorei(GLEnum name, int value)
    {
        if (name == GLEnum.UnpackAlignment) Vk.Bindings.UnpackAlignment = (uint)value;
    }

    [UnmanagedCallersOnly]
    private static GLEnum GetError()
    {
        var error = Vk.Bindings.Error;
        Vk.Bindings.Error = GLEnum.NoError;
        return error;
    }

    [UnmanagedCallersOnly]
    private static void GetIntegerv(GLEnum name, int* values)
    {
        if (name == GLEnum.Viewport)
        {
            (values[0], values[1], values[2], values[3]) = State.Viewport;
            return;
        }
        *values = name switch
        {
            GLEnum.MajorVersion => 4,
            GLEnum.MinorVersion => 6,
            GLEnum.NumExtensions => Extensions.Length,
            GLEnum.DrawFramebufferBinding => (int)Vk.Bindings.DrawFramebuffer,
            GLEnum.ReadFramebufferBinding => (int)Vk.Bindings.ReadFramebuffer,
            GLEnum.VertexArrayBinding => (int)Vk.Bindings.Array,
            GLEnum.DrawIndirectBufferBinding => (int)Vk.Bindings.Buffers.GetValueOrDefault(GLEnum.DrawIndirectBuffer),
            GLEnum.BlendSrcRgb => (int)State.BlendSrcRgb,
            GLEnum.BlendDstRgb => (int)State.BlendDstRgb,
            GLEnum.BlendSrcAlpha => (int)State.BlendSrcAlpha,
            GLEnum.BlendDstAlpha => (int)State.BlendDstAlpha,
            GLEnum.CullFaceMode => (int)State.CullMode,
            GLEnum.MaxTextureSize => (int)Vk.Device.Properties.Limits.MaxImageDimension2D,
            (GLEnum)SparsePageSize => (int)Vk.Buffers.PageBytes,
            (GLEnum)NvxTotalMemoryKb => (int)(Vk.Device.DeviceLocalBytes / 1024),
            _ => throw new VulkanException($"glGetIntegerv({name}) is not implemented"),
        };
    }

    [UnmanagedCallersOnly]
    private static void GetFloatv(GLEnum name, float* values) => *values = name == GLEnum.MaxTextureMaxAnisotropy
        ? Vk.Device.Properties.Limits.MaxSamplerAnisotropy : throw new VulkanException($"glGetFloatv({name}) is not implemented");

    [UnmanagedCallersOnly]
    private static void GetBooleanv(GLEnum name, byte* values)
    {
        switch (name)
        {
            case GLEnum.DepthWritemask:
                *values = State.DepthMask ? (byte)1 : (byte)0;
                break;
            case GLEnum.ColorWritemask:
                for (var i = 0; i < 4; i++) values[i] = ((int)State.ColorMask >> i & 1) != 0 ? (byte)1 : (byte)0;
                break;
            default:
                throw new VulkanException($"glGetBooleanv({name}) is not implemented");
        }
    }

    [UnmanagedCallersOnly]
    private static byte* GetString(GLEnum name) => name switch
    {
        GLEnum.Renderer => Text(Vk.Device.Name),
        GLEnum.Vendor => Text(Vk.Device.VendorName),
        GLEnum.Version => Text($"4.6 over Vulkan {Vk.Device.ApiVersion}"),
        _ => Text(""),
    };

    [UnmanagedCallersOnly]
    private static byte* GetStringi(GLEnum name, uint index) => Text(name == GLEnum.Extensions && index < Extensions.Length ? Extensions[index] : "");

    // GL hands out strings that live as long as the context
    private static byte* Text(string text)
    {
        if (!Strings.TryGetValue(text, out var pointer)) Strings[text] = pointer = Marshal.StringToCoTaskMemUTF8(text);
        return (byte*)pointer;
    }
}
