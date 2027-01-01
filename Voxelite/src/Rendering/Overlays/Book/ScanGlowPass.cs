using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Player;

namespace VoxelEngine.Rendering.Overlays.Book;

/// <summary>
/// The shimmer over a block the open Codex Arcana has not studied yet while the reader looks at it: every box of the whole
/// object (a multiblock with all its cells) drawn again just off its faces with <c>scan-glow-fragment.glsl</c>, added onto
/// the finished block. It brightens with the scan's hold, and fades where it was when the look leaves or the scan stands. It
/// only ever shows to the reader, whose study it speaks of. Render thread only.
/// </summary>
internal sealed class ScanGlowPass : IDisposable
{
    private const int CubeVertices = 36;

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao;
    private readonly uint _vbo;
    // What it lies on: the last thing looked at while it fades
    private Vector3 _cell;
    private BlockHitbox[] _boxes = [];
    private float _show;
    private float _fill;
    private double _lastTime;

    internal ScanGlowPass(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl, FileUtils.ReadFile("assets/shaders/scan-glow-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/scan-glow-fragment.glsl"));
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<float>(BufferTargetARB.ArrayBuffer, Cube(), BufferUsageARB.StaticDraw);
        unsafe
        {
            gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 6 * sizeof(float), (void*)0);
            gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, 6 * sizeof(float), (void*)(3 * sizeof(float)));
        }
        gl.EnableVertexAttribArray(0);
        gl.EnableVertexAttribArray(1);
        gl.BindVertexArray(0);
    }

    /// <summary>Whether <see cref="Render"/> has anything to draw with nothing to scan: a shimmer still fading.</summary>
    internal bool IsFading => _show > 0f;

    /// <summary>
    /// One frame: over the object at <paramref name="cell"/> with its <paramref name="boxes"/> (local to that cell), or, for
    /// null boxes, fading where it was. <paramref name="fill"/> is the hold's, 0..1.
    /// </summary>
    internal void Render(Camera camera, Vector3 cell, BlockHitbox[]? boxes, float fill, double now)
    {
        var dt = (float)Math.Clamp(now - _lastTime, 0.0, 0.1);
        _lastTime = now;
        if (boxes is { Length: > 0 })
        {
            // Another object starts from nothing; another cell of the same multiblock carries on
            if (_show <= 0f || !SameObject(cell, boxes)) _show = 0f;
            (_cell, _boxes, _fill) = (cell, boxes, fill);
            _show = MathF.Min(1f, _show + dt / BookConfig.GlowInSeconds);
        }
        else
        {
            _show = MathF.Max(0f, _show - dt / BookConfig.GlowOutSeconds);
        }
        if (_show <= 0f) return;

        var (min, max) = BoundsOf(_boxes);
        _shader.Use();
        _shader.SetUniform("uVP", camera.GetViewProjection());
        _shader.SetUniform("uCell", _cell);
        _shader.SetUniform("uEye", camera.RenderEye - _cell);
        _shader.SetUniform("uBoundsMin", min);
        _shader.SetUniform("uBoundsMax", max);
        // From the object's own corner, so it does not jump as the look moves from cell to cell; wrapped for precision
        var corner = _cell + min;
        _shader.SetUniform("uSeed", new Vector3(Wrapped(corner.X), Wrapped(corner.Y), Wrapped(corner.Z)) - min * 2.6f);
        _shader.SetUniform("uTime", (float)(now % 1000.0));
        _shader.SetUniform("uShow", MathUtils.SmoothStep(_show));
        _shader.SetUniform("uFill", _fill);

        _gl.Disable(EnableCap.CullFace);
        _gl.DepthMask(false);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.One, BlendingFactor.One);
        _gl.BindVertexArray(_vao);
        foreach (var box in _boxes)
        {
            _shader.SetUniform("uBoxMin", box.Min);
            _shader.SetUniform("uBoxMax", box.Max);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, CubeVertices);
        }
        _gl.BindVertexArray(0);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(true);
    }

    private static float Wrapped(float coordinate) => coordinate * 0.37f % 64f;

    private bool SameObject(Vector3 cell, BlockHitbox[] boxes)
    {
        var (min, max) = BoundsOf(boxes);
        var (lastMin, lastMax) = BoundsOf(_boxes);
        return Vector3.DistanceSquared(cell + min, _cell + lastMin) < 1e-4f && Vector3.DistanceSquared(cell + max, _cell + lastMax) < 1e-4f;
    }

    private static (Vector3 Min, Vector3 Max) BoundsOf(BlockHitbox[] boxes)
    {
        var (min, max) = (boxes[0].Min, boxes[0].Max);
        foreach (var box in boxes) (min, max) = (Vector3.Min(min, box.Min), Vector3.Max(max, box.Max));
        return (min, max);
    }

    // A unit cube, two triangles a side, each vertex with its side's normal
    private static float[] Cube()
    {
        var vertices = new float[CubeVertices * 6];
        var at = 0;
        ReadOnlySpan<(float U, float V)> corners = [(0f, 0f), (1f, 0f), (1f, 1f), (0f, 0f), (1f, 1f), (0f, 1f)];
        for (var axis = 0; axis < 3; axis++)
        for (var side = 0; side < 2; side++)
            foreach (var (u, v) in corners)
            {
                vertices[at + axis] = side;
                vertices[at + (axis + 1) % 3] = u;
                vertices[at + (axis + 2) % 3] = v;
                vertices[at + 3 + axis] = side * 2 - 1;
                at += 6;
            }
        return vertices;
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _shader.Dispose();
    }
}
