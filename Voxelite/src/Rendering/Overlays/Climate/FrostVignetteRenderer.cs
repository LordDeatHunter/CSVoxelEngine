using System;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using VoxelEngine.Player.Climate;

namespace VoxelEngine.Rendering.Overlays.Climate;

/// <summary>
/// The frost crystals growing in from the screen's border (<see cref="FrostVignette"/>): the faceted blades and frost
/// ferns <see cref="FrostLayout"/> lays out, uploaded once per aspect ratio and grown in
/// <c>frost-crystals-vertex.glsl</c> to the current intensity, one draw of a few thousand thin triangles inside the UI
/// pass (which provides depth test off and straight alpha blending), before the HUD so it stays readable over them.
/// Nothing is drawn while the intensity is 0.
/// </summary>
public sealed class FrostVignetteRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao;
    private readonly uint _vbo;
    private Vector2D<int> _builtFor;
    private int _vertexCount;
    private bool _disposed;

    public FrostVignetteRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/frost-crystals-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/frost-crystals-fragment.glsl"));
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        // Five vec4 attributes, the layout FrostLayout.FloatsPerVertex describes
        const uint stride = FrostLayout.FloatsPerVertex * sizeof(float);
        for (uint i = 0; i < 5; i++)
        {
            unsafe
            {
                gl.VertexAttribPointer(i, 4, VertexAttribPointerType.Float, false, stride, (void*)(i * 4 * sizeof(float)));
            }
            gl.EnableVertexAttribArray(i);
        }
        gl.BindVertexArray(0);
    }

    /// <summary>Draws <paramref name="frost"/>'s crystals and hit flash over the current framebuffer of
    /// <paramref name="size"/>; skipped at zero intensity.</summary>
    public void Render(Vector2D<int> size, FrostVignette frost)
    {
        if (frost.Intensity <= 0f || size.X <= 0 || size.Y <= 0)
            return;
        if (size != _builtFor)
            Upload(size);

        _shader.Use();
        _shader.SetUniform("uResolution", new System.Numerics.Vector2(size.X, size.Y));
        _shader.SetUniform("uIntensity", MathUtils.Clamp01(frost.Intensity));
        _shader.SetUniform("uDamageFlash", MathUtils.Clamp01(frost.Flash));
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_vertexCount);
        _gl.BindVertexArray(0);
    }

    // Lays the frost out for this window's aspect (a resize relays it)
    private void Upload(Vector2D<int> size)
    {
        var mesh = FrostLayout.Build(size.X / (float)size.Y);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferData<float>(BufferTargetARB.ArrayBuffer, mesh.Vertices, BufferUsageARB.StaticDraw);
        _vertexCount = mesh.VertexCount;
        _builtFor = size;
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
