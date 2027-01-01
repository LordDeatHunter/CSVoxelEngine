using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Effects.Sky;

namespace VoxelEngine.Rendering.ScreenSpace;

/// <summary>
/// The near-player mist pass (mist-fragment.glsl, twin <see cref="Mist"/>): one oversized full-screen triangle, the
/// shape <see cref="ContactAoRenderer"/> draws, that reads the HDR scene depth on unit 0 and outputs the mist's color
/// and share for an alpha blend. It binds no framebuffer, no texture and no blend state -
/// <see cref="ScreenPasses.RenderMist"/> owns all of that.
/// </summary>
public sealed class MistRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao;
    private readonly uint _vbo;
    private bool _disposed;

    public MistRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/rays-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/mist-fragment.glsl"));
        _shader.Use();
        _shader.SetUniform("uDepth", 0);
        _shader.SetUniform("uMistStart", AtmosphereConfig.MistStartBlocks);
        _shader.SetUniform("uSkyDistance", AtmosphereConfig.MistSkyDistanceBlocks);
        _shader.SetUniform("uBelowBaseCap", AtmosphereConfig.MistBelowBaseCap);
        _shader.SetUniform("uSunScatter", AtmosphereConfig.MistSunScatter);
        _shader.SetUniform("uSunExponent", AtmosphereConfig.MistSunExponent);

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

    /// <summary>Draws <paramref name="mist"/> and the uniform <paramref name="veil"/> over it over every pixel of the
    /// bound framebuffer, seen from <paramref name="eye"/>; <paramref name="sunDir"/> and <paramref name="sunColor"/>
    /// (linear, already scaled by how much of the sun shows) light the mist's glow toward the sun.</summary>
    public void Render(Matrix4x4 invViewProj, Vector3 eye, in MistParams mist, in MistVeil veil, Vector3 sunDir,
        Vector3 sunColor)
    {
        _shader.Use();
        _shader.SetUniform("uInvViewProj", invViewProj);
        _shader.SetUniform("uCameraPos", eye);
        _shader.SetUniform("uMistDensity", mist.Density);
        _shader.SetUniform("uMistHeight", mist.HeightBlocks);
        _shader.SetUniform("uMistBaseY", mist.BaseY);
        _shader.SetUniform("uMistPool", mist.PoolShare);
        _shader.SetUniform("uMistColor", mist.Color);
        _shader.SetUniform("uMistMax", mist.MaxAmount);
        _shader.SetUniform("uSunDir", sunDir);
        _shader.SetUniform("uSunColor", sunColor);
        _shader.SetUniform("uVeilDensity", veil.Visible ? veil.Density : 0f);
        _shader.SetUniform("uVeilColor", veil.Color);
        _shader.SetUniform("uVeilMax", veil.Visible ? veil.MaxAmount : 0f);
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        _gl.BindVertexArray(0);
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
