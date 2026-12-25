using Silk.NET.OpenGL;
using Silk.NET.Vulkan;
using BlendFactor = Silk.NET.Vulkan.BlendFactor;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>GL's fixed-function state, as the calls left it.</summary>
internal sealed class RenderState
{
    internal bool Blend, DepthTest, CullFace, PolygonOffset, ScissorTest;
    internal bool DepthMask = true;
    internal GLEnum BlendSrcRgb = GLEnum.One, BlendDstRgb = GLEnum.Zero, BlendSrcAlpha = GLEnum.One, BlendDstAlpha = GLEnum.Zero;
    internal GLEnum DepthFunc = GLEnum.Less;
    internal GLEnum CullMode = GLEnum.Back;
    internal ColorComponentFlags ColorMask = PipelineStates.AllColors;
    internal float OffsetFactor, OffsetUnits;
    internal (int X, int Y, int Width, int Height) Viewport, Scissor;
    internal float DepthNear, DepthFar = 1f;
    internal ClearColorValue ClearColor;
}

/// <summary>GL's names for pipeline state as Vulkan's.</summary>
internal static class PipelineStates
{
    internal const ColorComponentFlags AllColors =
        ColorComponentFlags.RBit | ColorComponentFlags.GBit | ColorComponentFlags.BBit | ColorComponentFlags.ABit;

    internal static CompareOp CompareOf(GLEnum function) => function switch
    {
        GLEnum.Never => CompareOp.Never,
        GLEnum.Less => CompareOp.Less,
        GLEnum.Equal => CompareOp.Equal,
        GLEnum.Lequal => CompareOp.LessOrEqual,
        GLEnum.Greater => CompareOp.Greater,
        GLEnum.Notequal => CompareOp.NotEqual,
        GLEnum.Gequal => CompareOp.GreaterOrEqual,
        _ => CompareOp.Always,
    };

    internal static BlendFactor BlendOf(GLEnum factor) => factor switch
    {
        GLEnum.Zero => BlendFactor.Zero,
        GLEnum.One => BlendFactor.One,
        GLEnum.SrcColor => BlendFactor.SrcColor,
        GLEnum.OneMinusSrcColor => BlendFactor.OneMinusSrcColor,
        GLEnum.DstColor => BlendFactor.DstColor,
        GLEnum.OneMinusDstColor => BlendFactor.OneMinusDstColor,
        GLEnum.SrcAlpha => BlendFactor.SrcAlpha,
        GLEnum.OneMinusSrcAlpha => BlendFactor.OneMinusSrcAlpha,
        GLEnum.DstAlpha => BlendFactor.DstAlpha,
        GLEnum.OneMinusDstAlpha => BlendFactor.OneMinusDstAlpha,
        _ => throw new VulkanException($"blend factor {factor} is not mapped to a Vulkan one"),
    };

    internal static CullModeFlags CullOf(RenderState state) => !state.CullFace ? CullModeFlags.None : state.CullMode switch
    {
        GLEnum.Front => CullModeFlags.FrontBit,
        GLEnum.FrontAndBack => CullModeFlags.FrontAndBack,
        _ => CullModeFlags.BackBit,
    };

    internal static PrimitiveTopology TopologyOf(GLEnum mode) => mode switch
    {
        GLEnum.Triangles => PrimitiveTopology.TriangleList,
        GLEnum.TriangleStrip => PrimitiveTopology.TriangleStrip,
        GLEnum.TriangleFan => PrimitiveTopology.TriangleFan,
        _ => throw new VulkanException($"primitive {mode} is not mapped to a Vulkan one"),
    };

    /// <summary>The vertex format of a GL attribute.</summary>
    internal static Format VertexFormatOf(in GlAttribute attribute) => (attribute.Type, attribute.Size, attribute.Integer, attribute.Normalized) switch
    {
        (GLEnum.Float, 1, false, _) => Format.R32Sfloat,
        (GLEnum.Float, 2, false, _) => Format.R32G32Sfloat,
        (GLEnum.Float, 3, false, _) => Format.R32G32B32Sfloat,
        (GLEnum.Float, 4, false, _) => Format.R32G32B32A32Sfloat,
        (GLEnum.UnsignedByte, 1, false, true) => Format.R8Unorm,
        (GLEnum.UnsignedByte, 4, false, true) => Format.R8G8B8A8Unorm,
        (GLEnum.UnsignedShort, 1, true, _) => Format.R16Uint,
        (GLEnum.UnsignedInt, 1, true, _) => Format.R32Uint,
        _ => throw new VulkanException($"vertex attribute {attribute.Size}x{attribute.Type} is not mapped to a Vulkan format"),
    };
}
