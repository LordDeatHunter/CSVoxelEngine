using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Effects.Surfaces;
using VoxelEngine.Graphics;

namespace VoxelEngine.Particles.LavaBubbles;

/// <summary>
/// Draws the lava's bubbles, their rings and their flung drops (<see cref="LavaBubbleSystem"/>) as instances of one small
/// round mesh, in one draw. The vertex shader bends the mesh into each part and sets it on the lava's own swell; the
/// fragment shader paints the skin (<c>particles/lava_bubble.png</c>) in whole texels, tears it open and glows like the
/// lava. Every pixel is opaque and writes depth, so the order does not matter. Main thread only.
/// </summary>
internal sealed class LavaBubbleRenderer : IDisposable
{
    private const int MaxInstances = LavaBubbleConfig.MaxBubbles * 2 + LavaBubbleConfig.MaxDrops;
    private const int Around = 20;

    // The mesh's circles, by their share of the way from the crown to the foot; past 1 the skin flares out into the lava
    private static readonly float[] Circles = [0f, 0.17f, 0.34f, 0.5f, 0.66f, 0.8f, 0.92f, 1f, 1.12f, 1.25f];

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _texture;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private readonly uint _instanceVbo;
    private readonly uint _indexCount;
    private readonly LavaBubbleInstance[] _instances = new LavaBubbleInstance[MaxInstances];
    private bool _disposed;

    public LavaBubbleRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/lava-bubble-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/lava-bubble-fragment.glsl"));
        _shader.Use();
        _shader.SetUniform("uSkin", 0);
        _shader.SetUniform("uBloom", PostProcessConfig.LavaBloomShare);
        _texture = TextureLoader.LoadFromFile(gl, "assets/textures/particles/lava_bubble.png", srgb: true);

        var (vertices, indices) = BuildMesh();
        _indexCount = (uint)indices.Length;
        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<Vector2>(BufferTargetARB.ArrayBuffer, (nuint)(vertices.Length * 8), vertices, BufferUsageARB.StaticDraw);
        _ebo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        gl.BufferData<ushort>(BufferTargetARB.ElementArrayBuffer, (nuint)(indices.Length * sizeof(ushort)), indices,
            BufferUsageARB.StaticDraw);
        unsafe
        {
            gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 8, (void*)0);
            gl.EnableVertexAttribArray(0);
            _instanceVbo = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instanceVbo);
            gl.BufferData<LavaBubbleInstance>(BufferTargetARB.ArrayBuffer, MaxInstances * LavaBubbleInstance.Size, _instances,
                BufferUsageARB.DynamicDraw);
            gl.VertexAttribPointer(1, 4, VertexAttribPointerType.Float, false, LavaBubbleInstance.Size, (void*)0);
            gl.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, LavaBubbleInstance.Size, (void*)16);
            gl.VertexAttribPointer(3, 2, VertexAttribPointerType.Float, false, LavaBubbleInstance.Size, (void*)32);
        }
        for (uint i = 1; i <= 3; i++)
        {
            gl.EnableVertexAttribArray(i);
            gl.VertexAttribDivisor(i, 1);
        }
        gl.BindVertexArray(0);
    }

    // Each vertex: its share of the turn, its share of the way from the crown to the foot
    private static (Vector2[] Vertices, ushort[] Indices) BuildMesh()
    {
        var vertices = new Vector2[Circles.Length * (Around + 1)];
        for (var c = 0; c < Circles.Length; c++)
            for (var a = 0; a <= Around; a++)
                vertices[c * (Around + 1) + a] = new Vector2(a / (float)Around, Circles[c]);

        var indices = new ushort[(Circles.Length - 1) * Around * 6];
        var at = 0;
        for (var c = 0; c + 1 < Circles.Length; c++)
            for (var a = 0; a < Around; a++)
            {
                var inner = c * (Around + 1) + a;
                var outer = inner + Around + 1;
                indices[at++] = (ushort)inner;
                indices[at++] = (ushort)outer;
                indices[at++] = (ushort)(outer + 1);
                indices[at++] = (ushort)inner;
                indices[at++] = (ushort)(outer + 1);
                indices[at++] = (ushort)(inner + 1);
            }
        return (vertices, indices);
    }

    /// <summary>Draws everything <paramref name="lava"/> holds. <paramref name="time"/> is the world shader's clock, which
    /// the lava heaves and glows by. Leaves blending and culling as it found them, unit 0 holding its own texture.</summary>
    public void Render(LavaBubbleSystem lava, float time, Matrix4x4 viewProj, Vector3 cameraPos, Vector3 fogColor,
        float fogNear, float fogFar)
    {
        var count = Gather(lava, time);
        if (count == 0) return;

        _shader.Use();
        _shader.SetUniform("uVP", viewProj);
        _shader.SetUniform("uCameraPos", cameraPos);
        _shader.SetUniform("uTime", time);
        _shader.SetUniform("uFogColor", fogColor);
        _shader.SetUniform("uFogNear", fogNear);
        _shader.SetUniform("uFogFar", fogFar);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2DArray, _texture);

        // A torn dome shows its inside too
        var cull = _gl.IsEnabled(EnableCap.CullFace);
        var blend = _gl.IsEnabled(EnableCap.Blend);
        _gl.Disable(EnableCap.CullFace);
        _gl.Disable(EnableCap.Blend);
        _gl.DepthMask(true);
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instanceVbo);
        _gl.BufferSubData<LavaBubbleInstance>(BufferTargetARB.ArrayBuffer, 0, new ReadOnlySpan<LavaBubbleInstance>(_instances, 0, count));
        unsafe
        {
            _gl.DrawElementsInstancedBaseInstance(PrimitiveType.Triangles, _indexCount, DrawElementsType.UnsignedShort, null,
                (uint)count, 0);
        }
        _gl.BindVertexArray(0);
        if (blend) _gl.Enable(EnableCap.Blend);
        if (cull) _gl.Enable(EnableCap.CullFace);
    }

    private int Gather(LavaBubbleSystem lava, float time)
    {
        var count = 0;
        foreach (var bubble in lava.Bubbles)
        {
            var glow = GlowAt(bubble.Base, time);
            if (bubble.TryDome(out var dome)) _instances[count++] = LavaBubbleInstance.Dome(bubble, dome, glow);
            if (bubble.TryRing(out var radius, out var progress))
                _instances[count++] = LavaBubbleInstance.Ring(bubble, radius, progress, glow);
        }
        foreach (var drop in lava.Drops) _instances[count++] = LavaBubbleInstance.Drop(drop, GlowAt(drop.Position, time));
        return count;
    }

    // The slow breathing of the lava's glow round the bubble, so it never stands out brighter or darker
    private static float GlowAt(Vector3 at, float time) =>
        LavaPulse.Brightness(new Vector2(at.X, at.Z), time, SurfaceShadingConfig.LavaPulseStrength);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shader.Dispose();
        _gl.DeleteTexture(_texture);
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteBuffer(_instanceVbo);
        _gl.DeleteVertexArray(_vao);
    }
}
