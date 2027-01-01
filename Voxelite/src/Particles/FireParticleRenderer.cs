using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;

namespace VoxelEngine.Particles;

/// <summary>
/// Draws opaque flame anchors, additive embers and glints, then free flames and puffs in depth order.
/// Anchors take priority over transient particles when the shared vertex buffer fills.
/// </summary>
public sealed class FireParticleRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private readonly int _max;
    private bool _disposed;

    private readonly Vertex[] _verts;
    private readonly float[] _depths;
    private readonly int[] _order;
    private readonly FireParticleKind[] _kinds;

    private static readonly (float X, float Y)[] CornerSigns =
        [(-1f, -1f), (-1f, 1f), (1f, 1f), (1f, -1f)];

    public FireParticleRenderer(GL gl)
    {
        _gl = gl;
        _max = ParticleConfig.FireParticleMax;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/fire-particle-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/fire-particle-fragment.glsl"));

        _verts = new Vertex[_max * 4];
        _depths = new float[_max];
        _order = new int[_max];
        _kinds = new FireParticleKind[_max];

        var indices = new ushort[_max * 6];
        for (var i = 0; i < _max; i++)
        {
            var v = (ushort)(i * 4);
            var o = i * 6;
            indices[o + 0] = v;
            indices[o + 1] = (ushort)(v + 1);
            indices[o + 2] = (ushort)(v + 2);
            indices[o + 3] = v;
            indices[o + 4] = (ushort)(v + 2);
            indices[o + 5] = (ushort)(v + 3);
        }

        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);

        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer,
            (nuint)(_verts.Length * Vertex.Size), _verts, BufferUsageARB.DynamicDraw);

        _ebo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        gl.BufferData<ushort>(BufferTargetARB.ElementArrayBuffer,
            (nuint)(indices.Length * sizeof(ushort)), indices, BufferUsageARB.StaticDraw);

        Mesh.ConfigureVertexAttribs(gl);
        gl.BindVertexArray(0);
    }

    public void Render(FireParticleSystem system, Matrix4x4 viewProj, Vector3 cameraPos,
        Vector3 forward, Vector3 fogColor, float fogNear, float fogFar)
    {
        var flames = system.Flames;
        var particles = system.Particles;
        var anchors = Math.Min(flames.Count, _max);
        var count = Math.Min(anchors + particles.Count, _max);
        if (count == 0) return;

        forward.BillboardBasis(out var right, out var up);
        var loose = count - anchors;
        for (var i = 0; i < loose; i++)
        {
            _depths[i] = Vector3.DistanceSquared(particles[i].Position, cameraPos);
            _kinds[i] = particles[i].Kind;
        }
        var embers = OrderForDraw(_kinds.AsSpan(0, loose), _depths.AsSpan(0, loose), _order.AsSpan(0, loose));

        // The fog has the brightness of the hour, which the mist of a fall takes: nothing else here lights it
        var hour = ColorSpace.LinearToSrgb(MathUtils.Clamp01(MathF.Max(fogColor.X, MathF.Max(fogColor.Y, fogColor.Z))));

        for (var slot = 0; slot < count; slot++)
        {
            var p = slot < anchors ? null : particles[_order[slot - anchors]];
            var position = p?.Position ?? flames[slot];
            var half = (p?.Size ?? system.FlameWidth) * 0.5f;
            // An ember a bolt sheds right before the eye would fill it as one flat blob: it never looks larger than from there
            if (p?.Kind == FireParticleKind.Ember)
                half *= MathUtils.Clamp01(Vector3.Distance(position, cameraPos) / ParticleConfig.FireEmberNearBlocks);
            var alpha = (byte)(MathUtils.Clamp01(p?.Alpha ?? 1f) * 255f + 0.5f);
            var (r, g, b) = p?.Color ?? ((byte)255, (byte)255, (byte)255);
            var kind = p?.Kind ?? FireParticleKind.Flame;
            if (kind == FireParticleKind.Mist) (r, g, b) = ((byte)(r * hour), (byte)(g * hour), (byte)(b * hour));
            // Sun and Block are normalized bytes. Six shape codes (fifths, which fire-particle-vertex.glsl turns
            // back into 0..5) and a loop phase (a glint's frame) fit without clipping.
            var shape = kind switch
            {
                FireParticleKind.Ember => 1f / 5f,
                FireParticleKind.Flame => 2f / 5f,
                FireParticleKind.Smoke => 3f / 5f,
                FireParticleKind.Glint => 4f / 5f,
                FireParticleKind.Heal => 1f,
                _ => 0f,
            };
            // A glint's frame (0..2) rides the phase channel, decoded by fire-particle-fragment.glsl; a fall's mist, whiter than
            // the sky behind it, sets it whole
            var phase = kind switch { FireParticleKind.Glint => p!.GlintFrame / 3f, FireParticleKind.Mist => 1f, _ => 0f };
            if (kind == FireParticleKind.Flame)
            {
                // Stationary neighbors flicker out of step. Moving sources keep a continuous phase.
                var seed = position.X * 0.13f + position.Z * 0.17f + position.Y * 0.07f;
                phase = p?.FlamePhase ?? system.FlamePhase + seed;
                phase -= MathF.Floor(phase);
            }
            for (var c = 0; c < 4; c++)
            {
                var (sx, sy) = CornerSigns[c];
                var height = kind == FireParticleKind.Flame ? (sy + 1f) * 1.25f - 0.32f : sy;
                var offset = (right * sx + up * height) * half;
                _verts[slot * 4 + c] = new Vertex(position + offset,
                    r, g, b, alpha, new Vector2(sx * 0.5f + 0.5f, sy * 0.5f + 0.5f),
                    shape, phase, Vector3.UnitY);
            }
        }

        _shader.Use();
        _shader.SetUniform("uLean", right.X * system.Wind.X + right.Z * system.Wind.Y);
        _shader.SetUniform("uVP", viewProj);
        _shader.SetUniform("uCameraPos", cameraPos);
        _shader.SetUniform("uFogColor", fogColor);
        _shader.SetUniform("uFogNear", fogNear);
        _shader.SetUniform("uFogFar", fogFar);

        _gl.Enable(EnableCap.Blend);

        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferSubData<Vertex>(BufferTargetARB.ArrayBuffer, 0,
            new ReadOnlySpan<Vertex>(_verts, 0, count * 4));
        unsafe
        {
            // Discarded cutout pixels leave depth untouched. Solid cores need their own depth
            // so screen-space shading never traces the terrain behind them across the flame.
            if (anchors > 0)
            {
                _gl.DepthMask(true);
                _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
                _gl.DrawElements(PrimitiveType.Triangles, (uint)(anchors * 6),
                    DrawElementsType.UnsignedShort, null);
            }
            _gl.DepthMask(false);
            if (embers > 0)
            {
                _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One);
                _gl.DrawElements(PrimitiveType.Triangles, (uint)(embers * 6),
                    DrawElementsType.UnsignedShort, (void*)(anchors * 6 * sizeof(ushort)));
            }
            if (loose > embers)
            {
                _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
                _gl.DrawElements(PrimitiveType.Triangles, (uint)((loose - embers) * 6),
                    DrawElementsType.UnsignedShort, (void*)((anchors + embers) * 6 * sizeof(ushort)));
            }
        }
        _gl.BindVertexArray(0);

        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(true);
    }

    /// <summary>
    /// Writes the draw order for one batch into <paramref name="order"/> (a permutation of
    /// 0..n-1): every additive particle first (an ember, a glint; <see cref="FireParticle.IsAdditive"/>), in no
    /// particular order since additive light commutes, then
    /// every other particle sorted far-to-near by <paramref name="distSq"/> so the alpha blend
    /// composites correctly. Returns the number of additive ones, i.e. where the blended run starts.
    /// GL-free and allocation-free (an in-place heap sort over the index span).
    /// </summary>
    public static int OrderForDraw(ReadOnlySpan<FireParticleKind> kinds, ReadOnlySpan<float> distSq,
        Span<int> order)
    {
        var n = kinds.Length;
        var head = 0;
        var tail = n;
        for (var i = 0; i < n; i++)
        {
            if (FireParticle.IsAdditive(kinds[i])) order[head++] = i;
            else order[--tail] = i;
        }

        var blended = order.Slice(head, n - head);
        // Min-heap on distance, popping the nearest to the back, leaves the run far-to-near.
        for (var i = blended.Length / 2 - 1; i >= 0; i--) SiftDown(blended, distSq, i, blended.Length);
        for (var end = blended.Length - 1; end > 0; end--)
        {
            (blended[0], blended[end]) = (blended[end], blended[0]);
            SiftDown(blended, distSq, 0, end);
        }
        return head;
    }

    private static void SiftDown(Span<int> heap, ReadOnlySpan<float> key, int i, int size)
    {
        while (true)
        {
            var l = 2 * i + 1;
            if (l >= size) return;
            var m = l;
            if (l + 1 < size && key[heap[l + 1]] < key[heap[l]]) m = l + 1;
            if (key[heap[i]] <= key[heap[m]]) return;
            (heap[i], heap[m]) = (heap[m], heap[i]);
            i = m;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shader.Dispose();
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
        GC.SuppressFinalize(this);
    }
}
