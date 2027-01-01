using System;
using Silk.NET.Maths;
using Silk.NET.OpenGL;

namespace VoxelEngine.Rendering.ScreenSpace;

/// <summary>
/// The render-scale upscale (<see cref="VoxelEngine.Settings.RenderScales"/>): one full-screen triangle shaded by
/// upscale-fragment.glsl, which stretches the post pass's display-space image from the render size over the bound
/// framebuffer with contrast-adaptive sharpening. Like <see cref="PostProcessRenderer"/> it binds no framebuffer and no
/// texture: the caller (<see cref="ScreenPasses.RenderPostProcess"/>) binds the window and puts the image on unit 0.
/// </summary>
public sealed class UpscaleRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao;
    private readonly uint _vbo;
    private bool _disposed;

    public UpscaleRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/rays-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/upscale-fragment.glsl"));
        _shader.Use();
        _shader.SetUniform("uImage", 0);
        _shader.SetUniform("uSharpness", PostProcessConfig.UpscaleSharpness);

        // One triangle covering NDC: the two off-screen corners keep the visible area seamless
        Span<float> vertices = [-1f, -1f, 3f, -1f, -1f, 3f];
        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<float>(BufferTargetARB.ArrayBuffer, vertices, BufferUsageARB.StaticDraw);
        unsafe
        {
            gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), (void*)0);
        }
        gl.EnableVertexAttribArray(0);
        gl.BindVertexArray(0);
    }

    /// <summary>
    /// Stretches the image on unit 0, <paramref name="source"/> pixels, over the bound framebuffer of
    /// <paramref name="output"/> pixels, blending and the depth test off; leaves them as the post pass does (depth on
    /// and writable, SrcAlpha/OneMinusSrcAlpha blending), the state the UI pass expects.
    /// </summary>
    public void Render(Vector2D<int> source, Vector2D<int> output)
    {
        _gl.Disable(EnableCap.DepthTest);
        _gl.DepthMask(false);
        _gl.Disable(EnableCap.Blend);

        _shader.Use();
        _shader.SetUniform("uSourceSize", new System.Numerics.Vector2(source.X, source.Y));
        _shader.SetUniform("uOutputSize", new System.Numerics.Vector2(output.X, output.Y));
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        _gl.BindVertexArray(0);

        _gl.DepthMask(true);
        _gl.Enable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shader.Dispose();
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        GC.SuppressFinalize(this);
    }
}
