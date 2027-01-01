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
