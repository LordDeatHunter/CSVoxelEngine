using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Ghosts;
using VoxelEngine.Player;

namespace VoxelEngine.Rendering.Overlays.Book;

/// <summary>
/// Draws the multiblock a held book shows in the world (<see cref="MultiblockGhost"/>), each cell by its
/// <see cref="GhostLook"/>. An outlined one is the twelve beams of its edges (<see cref="SelectionOutlineMesh"/>), pale
/// where a block is still missing, green and quiet where the right one stands and red where another is in the way, with
/// the selection outline's program and in its place in the frame, after the translucent pass. The missing blocks of a
/// fixed one are drawn as themselves (<see cref="GhostBlocks"/>), after the clouds. The cells a water wheel in hand would
/// fill are outlined the same way (<see cref="RenderCells"/>). Render thread only.
/// </summary>
internal sealed class GhostPass : IDisposable
{
    private const int MaxCells = Content.Shapes.MultiblockShape.MaxSize * Content.Shapes.MultiblockShape.MaxSize
                                                                       * Content.Shapes.MultiblockShape.MaxSize;
    // How far a cell's box stands off its block: out over a block that is there, in where neighbors would share an edge
    private const float Outset = 0.012f;
    private const float Inset = -0.04f;

    // sRGB-authored, decoded once; in GhostCell's order
    private static readonly Vector3[] Colors =
    [
        ColorSpace.SrgbToLinear(new Vector3(0.80f, 0.90f, 1.00f)),
        ColorSpace.SrgbToLinear(new Vector3(0.36f, 0.78f, 0.36f)),
        ColorSpace.SrgbToLinear(new Vector3(0.95f, 0.28f, 0.22f)),
    ];
    private static readonly float[] Opacities = [0.8f, 0.55f, 1f];
    // The order they are drawn in: what is in the way last, over its neighbors' shared edges
    private static readonly GhostCell[] DrawOrder = [GhostCell.Done, GhostCell.Missing, GhostCell.Wrong];

    private readonly GL _gl;
    private readonly RenderManager _owner;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private readonly Vector3[] _vertices = new Vector3[MaxCells * SelectionOutlineMesh.VertexCount];
    private readonly List<GhostSpot> _cells = [];
    private readonly GhostBlocks _blocks;
    private bool _showsBlocks;

    internal GhostPass(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        _blocks = new GhostBlocks(gl, owner);
        var indices = new uint[MaxCells * SelectionOutlineMesh.IndexCount];
        SelectionOutlineMesh.BuildIndices(indices);
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        _ebo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        unsafe
        {
            gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(_vertices.Length * 3 * sizeof(float)), null,
                BufferUsageARB.DynamicDraw);
        }
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        gl.BufferData<uint>(BufferTargetARB.ElementArrayBuffer, indices, BufferUsageARB.StaticDraw);
        unsafe
        {
            gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 3 * sizeof(float), (void*)0);
        }
        gl.EnableVertexAttribArray(0);
        gl.BindVertexArray(0);
    }

    /// <summary>
    /// Draws the outlined cells of <paramref name="ghost"/> over the world <paramref name="blockAt"/> reads, and readies its
    /// blocks for <see cref="RenderBlocks"/>, tinted by <paramref name="columns"/>. With <paramref name="sceneDepthFresh"/>
    /// it tests against the depth copied before the translucent pass, exactly as the selection outline does
    /// (<see cref="SelectionPasses.RenderQueuedOutlines"/>).
    /// </summary>
    internal void Render(MultiblockGhost ghost, Camera camera, bool sceneDepthFresh,
        Func<int, int, int, (ushort Id, byte State)> blockAt, IColumnSource columns)
    {
        _cells.Clear();
        _cells.AddRange(ghost.Cells(blockAt));
        _showsBlocks = ghost.Corner is { } corner && _blocks.Update(_cells, corner, columns);
        DrawOutlines(camera, sceneDepthFresh, ghost.IsFixed);
    }

    /// <summary>Draws the outlines of <paramref name="cells"/> alone, as <see cref="Render"/> draws a structure's that
    /// still follows the look: the cells a placement would fill, pale where they are free and red where something is in the
    /// way.</summary>
    internal void RenderCells(IReadOnlyList<GhostSpot> cells, Camera camera, bool sceneDepthFresh)
    {
        _cells.Clear();
        _cells.AddRange(cells);
        _showsBlocks = false;
        DrawOutlines(camera, sceneDepthFresh, isFixed: false);
    }

    private void DrawOutlines(Camera camera, bool sceneDepthFresh, bool isFixed)
    {
        Span<int> counts = stackalloc int[DrawOrder.Length];
        var built = 0;
        for (var i = 0; i < DrawOrder.Length; i++) built += counts[i] = Build(DrawOrder[i], built, camera);
        if (built == 0) return;

        var shader = _owner.SelectionShader;
        shader.Use();
        _gl.DepthMask(false);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        shader.SetUniform("uDisplayMix", 0);
        shader.SetUniform("uTime", _owner.Lighting.Time);
        shader.SetUniform("uPulsePeriod", HudConfig.SelectionPulsePeriodSeconds);
        shader.SetUniform("uMVP", camera.GetViewProjection());
        shader.SetUniform("uSceneDepthTest", sceneDepthFresh ? 1 : 0);
        if (sceneDepthFresh)
        {
            shader.SetUniform("uSceneDepth", RenderManager.SceneReadUnit);
            _owner.Units.BindUnit(RenderManager.SceneReadUnit, TextureTarget.Texture2D, _owner.Targets.SceneDepthTex);
            _owner.Units.ActiveUnit(0);
            _gl.Disable(EnableCap.DepthTest);
        }
        _gl.Enable(EnableCap.CullFace);
        _gl.CullFace(TriangleFace.Back);
        _gl.BindVertexArray(_vao);
        // All of it in one upload from the buffer's start: the Vulkan renderer refills a streaming buffer no other way
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferSubData<Vector3>(BufferTargetARB.ArrayBuffer, 0, _vertices.AsSpan(0, built * SelectionOutlineMesh.VertexCount));
        var first = 0;
        for (var i = 0; i < DrawOrder.Length; first += counts[i++]) Draw(DrawOrder[i], first, counts[i], isFixed);
        _gl.Disable(EnableCap.CullFace);
        _gl.BindVertexArray(0);
        if (sceneDepthFresh)
        {
            _gl.Enable(EnableCap.DepthTest);
            shader.SetUniform("uSceneDepthTest", 0);
            _owner.Units.BindUnit(RenderManager.SceneReadUnit, TextureTarget.Texture2D, 0);
            _owner.Units.ActiveUnit(0);
        }
        _gl.DepthMask(true);
    }

    /// <summary>Draws the blocks the structure still wants, as <see cref="Render"/> found them this frame. They write depth,
    /// so this goes after the clouds, which show through them, and before the depthless particles.</summary>
    internal void RenderBlocks(Camera camera)
    {
        if (_showsBlocks) _blocks.Draw(camera);
    }

    // Whether a cell has an outline now: a block does too until its mesh is in
    private bool IsOutlined(in GhostSpot spot) =>
        spot.Look == GhostLook.Outline || spot.Look == GhostLook.Block && !_showsBlocks;

    // The boxes of the outlined cells of one state, from box `first` on; returns how many there are
    private int Build(GhostCell state, int first, Camera camera)
    {
        var count = 0;
        foreach (var spot in _cells)
        {
            if (spot.State != state || !IsOutlined(spot) || first + count >= MaxCells) continue;
            var pad = new Vector3(state == GhostCell.Missing ? Inset : Outset);
            var low = new Vector3(spot.Cell.X, spot.Cell.Y, spot.Cell.Z);
            var thickness = MathF.Max(HudConfig.SelectionOutlineMinThickness,
                HudConfig.SelectionOutlinePixelScale * Vector3.Distance(camera.Position, low + new Vector3(0.5f)));
            SelectionOutlineMesh.BuildVertices(low - pad, low + Vector3.One + pad, thickness,
                _vertices.AsSpan((first + count) * SelectionOutlineMesh.VertexCount, SelectionOutlineMesh.VertexCount));
            count++;
        }
        return count;
    }

    // Boxes of one state as one draw. An outline still following the look breathes, a fixed one holds still
    private void Draw(GhostCell state, int first, int count, bool isFixed)
    {
        if (count == 0) return;
        _owner.SelectionShader.SetUniform("uColor", Colors[(int)state]);
        _owner.SelectionShader.SetUniform("uOpacity", Opacities[(int)state]);
        _owner.SelectionShader.SetUniform("uPulseDepth", isFixed ? 0f : SelectionPulse.Depth(mining: false));
        unsafe
        {
            _gl.DrawElements(PrimitiveType.Triangles, (uint)(count * SelectionOutlineMesh.IndexCount),
                DrawElementsType.UnsignedInt, (void*)(first * SelectionOutlineMesh.IndexCount * sizeof(uint)));
        }
    }

    public void Dispose()
    {
        _blocks.Dispose();
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
    }
}
