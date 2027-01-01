using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Particles.Splashes;
using VoxelEngine.Player;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// Draws the splashes bodies throw up out of a fluid (<see cref="FluidSplashMesh"/>) after the world's translucent surfaces,
/// with the world shader's own look of that fluid: water refracts and mirrors, lava glows, oil shows its film. A draw a
/// splash, so that each has the light where it stands. Render thread only.
/// </summary>
internal sealed class FluidSplashPass : IDisposable
{
    private readonly GL _gl;
    private readonly RenderManager _owner;
    private readonly FluidSplashMesh _mesh = new();
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;

    internal FluidSplashPass(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        _ebo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        Mesh.ConfigureVertexAttribs(gl);
        gl.BindVertexArray(0);
    }

    /// <summary>Draws <paramref name="splashes"/> over this frame's copy of the scene, which they refract.</summary>
    internal void Render(Camera camera, IReadOnlyList<FluidSplash> splashes)
    {
        if (splashes.Count == 0) return;
        _mesh.Build(splashes, camera.RenderEye);
        var shader = _owner.WorldShader;
        shader.Use();
        _owner.BindWorldTextures();
        // The root channels set their own before each of their draws (ChannelPass.RenderWater), so these may stay
        shader.SetUniform("uWaterAbsorb", WaterRenderConfig.WaterAbsorb);
        shader.SetUniform("uWaterScatter", ColorSpace.SrgbToLinear(WaterRenderConfig.WaterScatter));
        // The mirror of the sea lies flat: a skin that stands takes what is on screen, or nothing with reflections off
        shader.SetUniform("uWaterSsrMode", GameSettings.WaterReflections ? 2f : 0f);
        _owner.SetDrawLook(0f, Vector4.Zero, Vector4.Zero);

        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer, CollectionsMarshal.AsSpan(_mesh.Vertices), BufferUsageARB.StreamDraw);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        _gl.BufferData<uint>(BufferTargetARB.ElementArrayBuffer, CollectionsMarshal.AsSpan(_mesh.Indices), BufferUsageARB.StreamDraw);
        // The skins are closed: the far side of one never shows through the near one
        _gl.Enable(EnableCap.CullFace);
        _gl.CullFace(TriangleFace.Back);
        var viewProj = camera.GetViewProjection();
        foreach (var patch in _mesh.Patches)
        {
            var model = Matrix4x4.CreateTranslation(patch.Origin);
            _owner.SetDrawUniforms(model, model * viewProj, 1f, _owner.LightAt(patch.Origin + new Vector3(0f, 0.5f, 0f)));
            unsafe
            {
                _gl.DrawElements(PrimitiveType.Triangles, (uint)patch.IndexCount, DrawElementsType.UnsignedInt,
                    (void*)(patch.FirstIndex * sizeof(uint)));
            }
        }
        _gl.Disable(EnableCap.CullFace);
        _gl.BindVertexArray(0);
    }

    /// <summary>Frees the buffers.</summary>
    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
    }
}
