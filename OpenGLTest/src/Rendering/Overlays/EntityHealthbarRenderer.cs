using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Entities;
using StbImageSharp;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// Five hearts floating above every live mob, always facing the camera. Uses the same
/// <c>assets/textures/ui/heart.png</c> / <c>heart_empty.png</c> sprites as the player HUD
/// (with the same 1px side-padding crop), but drawn as world-space camera-facing billboards
/// in the entity pass rather than screen-space UI, so they sit above the mob's head,
/// occlude against terrain and fog out with distance like the other billboard batches.
/// Each heart is an empty shell with a left-aligned fill overlay cropped to the exact
/// fraction, so the row reads the HP percentage whatever the entity's pool is.
/// Back-to-front so the blend reads correctly. One draw for every row: the CPU writes each row's center and heart
/// fills (<see cref="HeartFills"/>) into an SSBO at binding 4, and <c>entity-heartrow-vertex.glsl</c> builds the quads
/// from the vertex id, every empty shell first and every fill over them, on a two-slice sprite (shell, full heart).
/// Main thread only.
/// </summary>
public sealed class EntityHealthbarRenderer : IDisposable
{
    /// <summary>Hearts per row; the pool is spread proportionally across them.</summary>
    public const int HeartCount = MobConfig.EntityHealthbarHearts;

    /// <summary>Full-heart sprite, as a single-slice array texture like every other sprite.</summary>
    public const string HeartSpritePath = "assets/textures/ui/heart.png";

    /// <summary>Empty-shell sprite, as a single-slice array texture like every other sprite.</summary>
    public const string HeartEmptySpritePath = "assets/textures/ui/heart_empty.png";

    // The HUD sprites are 32px wide with 1px of empty padding down each side; only the
    // middle 30px are drawn, exactly like HudRenderer.DrawHearts.
    private const float HeartUMin = 1f / 32f;
    private const float HeartUMax = 31f / 32f;

    // Binding point of the HeartRows SSBO (entity-heartrow-vertex.glsl); 0-3 are the chunk draws', the tile
    // materials', the Hi-Z cull's and the entity instances'
    private const uint RowsBinding = 4;

    // Floats per row in the SSBO: the center, then a fill per heart
    private const int RowFloats = 3 + HeartCount;

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly int _locVp;
    private readonly int _locCameraPos;
    private readonly int _locRight;
    private readonly int _locUp;
    private readonly int _locRowCount;
    private readonly int _locFogColor;
    private readonly int _locFogNear;
    private readonly int _locFogFar;
    // No vertex buffer: the quads come from the vertex id, but a core context still needs a VAO bound to draw
    private readonly uint _vao;
    private readonly uint _rowsBuffer;
    // Slice 0 the empty shell, slice 1 the full heart
    private readonly uint _hearts;
    private bool _disposed;

    private readonly float[] _rows;
    private readonly float[] _depths;
    private readonly int[] _order;

    public EntityHealthbarRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/entity-heartrow-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/entity-healthbar-fragment.glsl"));
        _shader.Use();
        _shader.SetUniform("uSprite", 0);
        _shader.SetUniform("uSize", MobConfig.EntityHeartSizeBlocks);
        _shader.SetUniform("uHearts", HeartCount);
        _shader.SetUniform("uHeartU", new Vector2(HeartUMin, HeartUMax));
        _locVp = _shader.GetUniformLocation("uVP");
        _locCameraPos = _shader.GetUniformLocation("uCameraPos");
        _locRight = _shader.GetUniformLocation("uRight");
        _locUp = _shader.GetUniformLocation("uUp");
        _locRowCount = _shader.GetUniformLocation("uRowCount");
        _locFogColor = _shader.GetUniformLocation("uFogColor");
        _locFogNear = _shader.GetUniformLocation("uFogNear");
        _locFogFar = _shader.GetUniformLocation("uFogFar");
        _hearts = LoadHearts(gl);

        _rows = new float[MobConfig.MobsMaxAlive * RowFloats];
        _depths = new float[MobConfig.MobsMaxAlive];
        _order = new int[MobConfig.MobsMaxAlive];

        _vao = gl.GenVertexArray();
        _rowsBuffer = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, _rowsBuffer);
        gl.BufferData(BufferTargetARB.ShaderStorageBuffer, (nuint)(_rows.Length * sizeof(float)), ReadOnlySpan<float>.Empty,
            BufferUsageARB.DynamicDraw);
        // Bound once for good: nothing else binds this point
        gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, RowsBinding, _rowsBuffer);
    }

    // The empty shell and the full heart as the two slices of one sprite, sampled exactly as two single-slice ones
    private static uint LoadHearts(GL gl)
    {
        var empty = LoadImage(HeartEmptySpritePath);
        var full = LoadImage(HeartSpritePath);
        if (empty.Width != full.Width || empty.Height != full.Height)
            throw new InvalidOperationException(
                $"'{HeartEmptySpritePath}' and '{HeartSpritePath}' must be the same size to share a sprite.");
        return TextureLoader.UploadArray(gl, [empty.Data, full.Data], empty.Width, empty.Height, srgb: true);
    }

    private static ImageResult LoadImage(string path)
    {
        using var stream = File.OpenRead(path);
        return ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
    }

    /// <summary>
    /// Per-heart fill fractions for a <paramref name="health"/> / <paramref name="maxHealth"/>
    /// pool spread across <see cref="HeartCount"/> hearts: 1 is a full heart, 0 an empty
    /// shell, anything between a proportionally cropped fill. Out-of-range health clamps,
    /// and a non-positive pool fills nothing instead of dividing by zero.
    /// </summary>
    public static void HeartFills(int health, int maxHealth, Span<float> fills)
    {
        if (fills.Length != HeartCount)
            throw new ArgumentOutOfRangeException(nameof(fills),
                $"Expected room for {HeartCount} hearts, got {fills.Length}.");
        if (maxHealth <= 0)
        {
            fills.Fill(0f);
            return;
        }

        var value = MathUtils.Clamp01((float)health / maxHealth) * HeartCount;
        for (var i = 0; i < HeartCount; i++)
            fills[i] = MathUtils.Clamp01(value - i);
    }

    /// <summary>
    /// World Y of the hearts row's center for a body centered at
    /// <paramref name="bodyCenterY"/> whose head sits <paramref name="headAboveCenter"/>
    /// above it (already scaled — pass <see cref="Mob.HeadAboveCenter"/>).
    /// </summary>
    public static float BarCenterY(float bodyCenterY, float headAboveCenter) =>
        bodyCenterY + headAboveCenter + MobConfig.EntityHealthbarLiftBlocks;

    /// <summary>
    /// Draws one five-heart row above each mob in one blended, depth-tested draw with no depth writes: every empty
    /// shell first, then every non-empty fill over them, each far to near.
    /// </summary>
    public void Render(IReadOnlyList<Mob> mobs, Matrix4x4 viewProj, Vector3 cameraPos,
        Vector3 forward, Vector3 fogColor, float fogNear, float fogFar)
    {
        var count = Math.Min(mobs.Count, MobConfig.MobsMaxAlive);
        if (count == 0) return;

        forward.BillboardBasis(out var right, out var up);

        for (var i = 0; i < count; i++)
        {
            _depths[i] = Vector3.DistanceSquared(mobs[i].Position, cameraPos);
            _order[i] = i;
        }
        Array.Sort(_depths, _order, 0, count);

        // Far to near: each row's center over the mob's head, then its hearts' fills
        for (var slot = 0; slot < count; slot++)
        {
            var mob = mobs[_order[count - 1 - slot]];
            var at = slot * RowFloats;
            _rows[at] = mob.Position.X;
            _rows[at + 1] = BarCenterY(mob.Position.Y, mob.HeadAboveCenter);
            _rows[at + 2] = mob.Position.Z;
            HeartFills(mob.Health, mob.MaxHealth, _rows.AsSpan(at + 3, HeartCount));
        }
        _gl.NamedBufferSubData(_rowsBuffer, 0, (nuint)(count * RowFloats * sizeof(float)),
            new ReadOnlySpan<float>(_rows, 0, count * RowFloats));

        _shader.Use();
        _shader.SetUniform(_locVp, viewProj);
        _shader.SetUniform(_locCameraPos, cameraPos);
        _shader.SetUniform(_locRight, right);
        _shader.SetUniform(_locUp, up);
        _shader.SetUniform(_locRowCount, count);
        _shader.SetUniform(_locFogColor, fogColor);
        _shader.SetUniform(_locFogNear, fogNear);
        _shader.SetUniform(_locFogFar, fogFar);

        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2DArray, _hearts);
        _gl.BindVertexArray(_vao);
        // Six vertices a heart, every row twice (the shells, then the fills)
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)(count * HeartCount * 6 * 2));
        _gl.BindVertexArray(0);
        _gl.DepthMask(true);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shader.Dispose();
        _gl.DeleteTexture(_hearts);
        _gl.DeleteBuffer(_rowsBuffer);
        _gl.DeleteVertexArray(_vao);
        GC.SuppressFinalize(this);
    }
}
