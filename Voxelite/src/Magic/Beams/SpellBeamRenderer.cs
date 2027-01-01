using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;

namespace VoxelEngine.Magic.Beams;

/// <summary>
/// Draws every <see cref="SpellBeam"/> as an additive laser ribbon (<see cref="SpellBeamRibbon"/>, shaded by
/// <c>spell-beam-fragment.glsl</c>) and every <see cref="SpellFlare"/> as an additive quad facing the camera
/// (<c>spell-flare-fragment.glsl</c>): each is its own draw, since its element's glow decides how much of it the bloom
/// picks up. Additive light needs no sort; the depth is tested but never written and back faces are kept. Binds no
/// texture. The caller turns the glow buffer's writes on around it. Main thread only.
/// </summary>
public sealed class SpellBeamRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly Shader _beamShader;
    private readonly Shader _flareShader;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private readonly Vertex[] _verts = new Vertex[SpellBeamRibbon.VerticesPerBeam];
    private bool _disposed;

    public SpellBeamRenderer(GL gl)
    {
        _gl = gl;
        var vertex = FileUtils.ReadFile("assets/shaders/world-ribbon-vertex.glsl");
        _beamShader = new Shader(gl, vertex, FileUtils.ReadFile("assets/shaders/spell-beam-fragment.glsl"));
        _flareShader = new Shader(gl, vertex, FileUtils.ReadFile("assets/shaders/spell-flare-fragment.glsl"));

        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer,
            (nuint)(_verts.Length * Vertex.Size), _verts, BufferUsageARB.DynamicDraw);
        _ebo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        ushort[] indices = [0, 1, 2, 0, 2, 3];
        gl.BufferData<ushort>(BufferTargetARB.ElementArrayBuffer,
            (nuint)(indices.Length * sizeof(ushort)), indices, BufferUsageARB.StaticDraw);
        Mesh.ConfigureVertexAttribs(gl);
        gl.BindVertexArray(0);

        // Shader.SetUniform writes to the bound program, so bind it before the constant uniforms
        _beamShader.Use();
        _beamShader.SetUniform("uCoreWidth", SpellConfig.BeamCoreWidth);
        _beamShader.SetUniform("uTexels", SpellConfig.BeamTexelsPerBlock);
    }

    /// <summary>Draws the flashed beams, the held channels' beams and the flares as seen from
    /// <paramref name="cameraPos"/>, faded out between <paramref name="fadeNear"/> and <paramref name="fadeFar"/>
    /// blocks; restores the blend function, depth mask and cull state it changes.</summary>
    public void Render(IReadOnlyList<SpellBeam> flashed, IReadOnlyList<SpellBeam> held, IReadOnlyList<SpellFlare> flares,
        in Matrix4x4 viewProj, Vector3 cameraPos, float time, float fadeNear, float fadeFar)
    {
        if (flashed.Count == 0 && held.Count == 0 && flares.Count == 0) return;

        var cull = _gl.IsEnabled(EnableCap.CullFace);
        _gl.Disable(EnableCap.CullFace);
        _gl.Enable(EnableCap.Blend);
        _gl.DepthMask(false);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One);
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);

        if (flashed.Count + held.Count > 0)
        {
            Begin(_beamShader, viewProj, cameraPos, time, fadeNear, fadeFar);
            DrawBeams(flashed, cameraPos);
            DrawBeams(held, cameraPos);
        }
        if (flares.Count > 0)
        {
            Begin(_flareShader, viewProj, cameraPos, time, fadeNear, fadeFar);
            foreach (var flare in flares)
            {
                if (flare.Build(cameraPos, _verts) == 0) continue;
                _flareShader.SetUniform("uGlow", flare.Glow);
                _flareShader.SetUniform("uKind", (int)flare.Kind);
                DrawQuad();
            }
        }

        _gl.BindVertexArray(0);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(true);
        if (cull) _gl.Enable(EnableCap.CullFace);
    }

    private static void Begin(Shader shader, in Matrix4x4 viewProj, Vector3 cameraPos, float time, float fadeNear,
        float fadeFar)
    {
        shader.Use();
        shader.SetUniform("uVP", viewProj);
        shader.SetUniform("uCameraPos", cameraPos);
        shader.SetUniform("uTime", time);
        shader.SetUniform("uFadeNear", fadeNear);
        shader.SetUniform("uFadeFar", fadeFar);
    }

    private void DrawBeams(IReadOnlyList<SpellBeam> beams, Vector3 cameraPos)
    {
        foreach (var beam in beams)
        {
            if (SpellBeamRibbon.Build(beam, cameraPos, _verts, 0) == 0) continue;
            _beamShader.SetUniform("uGlow", beam.Glow);
            DrawQuad();
        }
    }

    private void DrawQuad()
    {
        _gl.BufferSubData<Vertex>(BufferTargetARB.ArrayBuffer, 0, new ReadOnlySpan<Vertex>(_verts));
        unsafe
        {
            _gl.DrawElements(PrimitiveType.Triangles, 6, DrawElementsType.UnsignedShort, null);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _beamShader.Dispose();
        _flareShader.Dispose();
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
        GC.SuppressFinalize(this);
    }
}
