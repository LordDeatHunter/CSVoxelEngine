using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Ghosts;
using VoxelEngine.Interaction.Outlines;
using VoxelEngine.Interaction.Planning;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Rendering.Overlays.Book;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The targeted block's overlays in the selection pass: the mining and placement pop (the
/// cell's own chunk geometry redrawn grown out of the terrain), the breathing selection outline with its
/// display-space face highlight, the outline of what a block of several cells in hand would fill, and the block-breaking
/// crack overlay. Owns the outline, face
/// and pop buffers it draws from; the programs and the crack sprite stay owned by
/// <see cref="RenderManager"/>. Render thread only.
/// </summary>
internal sealed class SelectionPasses : IDisposable
{
    private readonly GL _gl;
    private readonly RenderManager _owner;

    private uint outlineVao;
    private uint outlineVbo;
    private uint outlineEbo;
    // Room for this many beams; an object's outline and a preview's stay well under it (12 edges per box,
    // minus every seam), and a longer outline is cut off rather than overrun the buffer.
    private const int MaxOutlineBeams = 512;
    // How far an outline stands off what it is round, over both sides together, so it never z-fights it
    private const float OutlinePad = 0.01f;
    private readonly Vector3[] _outlineVertices = new Vector3[MaxOutlineBeams * SelectionOutlineMesh.CornersPerBeam];
    // The outlines built this frame and not drawn yet (RenderQueuedOutlines)
    private readonly List<(int FirstBeam, int Beams, Vector3 Color, float Opacity, float PulseDepth)> _queuedOutlines = [];
    private int _queuedBeams;
    // A still target (every frame the crosshair rests on a block) reuses its outline and face region
    private readonly OutlineCache _selectionOutline = new();
    private readonly OutlineCache _previewOutline = new();
    private readonly List<HitboxUnionEdges.Segment> _previewLines = [];
    // What _faceRegion was built from
    private readonly List<BlockHitbox> _faceBoxes = [];
    private List<int> _faceRegion = [];
    private int _faceRegionHit = -1;
    private Vector3 _faceRegionNormal;
    private uint faceVao;
    private uint faceVbo;

    // The pop's streaming buffers (BlockPopGeometry): one VAO whose vertex and index buffers are
    // re-specified with each frame's geometry
    private uint _popVao;
    private uint _popVbo;
    private uint _popEbo;

    // The selection outline's color (sRGB-authored, decoded once)
    private static readonly Vector3 SelectionOutlineColor = ColorSpace.SrgbToLinear(new Vector3(0.8f, 0.8f, 0.85f));
    // Left sRGB: the face highlight is mixed in display space (see RenderBlockSelection)
    private static readonly Vector3 SelectionFaceColorSrgb = new(0.7f, 0.7f, 0.75f);

    private FrameLighting Lighting => _owner.Lighting;
    private TextureUnits Units => _owner.Units;
    private RenderTargets Targets => _owner.Targets;

    internal SelectionPasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        CreateSelectionGeometry();
        CreatePopGeometry();
    }

    /// <summary>
    /// Draws the mining or placement pop: <paramref name="vertices"/> and <paramref name="indices"/> are the popping
    /// cell's own chunk geometry, grown and in world space (<see cref="BlockPopGeometry"/>), lit as one piece by the
    /// light at <paramref name="cell"/>. Its biome tint is baked into the vertex colors like the chunk mesh's, so the
    /// per-draw tint stays white.
    /// </summary>
    internal void RenderBlockPop(Camera camera, List<Vertex> vertices, List<uint> indices, Vector3 cell)
    {
        _owner.WorldShader.Use();
        _owner.BindWorldTextures();

        _gl.BindVertexArray(_popVao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _popVbo);
        _gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer, CollectionsMarshal.AsSpan(vertices), BufferUsageARB.StreamDraw);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _popEbo);
        _gl.BufferData<uint>(BufferTargetARB.ElementArrayBuffer, CollectionsMarshal.AsSpan(indices), BufferUsageARB.StreamDraw);
        var matrix = Matrix4x4.Identity;
        _owner.SetDrawUniforms(matrix, matrix * camera.GetViewProjection(), 1f, _owner.LightAt(cell + new Vector3(0.5f)));
        unsafe
        {
            _gl.DrawElements(PrimitiveType.Triangles, (uint)indices.Count, DrawElementsType.UnsignedInt, null);
        }
        _gl.BindVertexArray(0);
    }

    /// <summary>
    /// Draws the targeted block's face highlight and queues its outline for <see cref="RenderQueuedOutlines"/>, which
    /// draws it after the translucent pass. <paramref name="outline"/> is the whole object's
    /// (<see cref="WholeBlock.OutlineAt"/>; none asks for <paramref name="boxes"/> as one merged shape); the highlight lands
    /// on the hit box's face. <paramref name="grow"/> is the
    /// block's current pop growth so the highlight tracks it while mining. The outline breathes
    /// (<see cref="SelectionPulse"/>) unless <paramref name="mining"/>, which holds it steady so the
    /// crack overlay stays readable.
    /// </summary>
    internal void RenderBlockSelection(Camera camera, Vector3 blockPosition, Vector3 hitNormal, float grow = 0f,
        ushort blockId = 0, int hitBoxIndex = 0, BlockHitbox[]? boxes = null, OutlineShape? outline = null, bool mining = false)
    {
        boxes ??= BlockType.ById[blockId]?.Hitboxes ?? [BlockHitbox.FullCube];
        // Full at the top of each breath: SelectionPulse dips it to SelectionPulseMinOpacity
        QueueOutline(camera, blockPosition, _selectionOutline.SegmentsOf(outline ?? OutlineShape.Of(boxes), OutlinePad + grow),
            SelectionOutlineColor, 1f, SelectionPulse.Depth(mining));
        RenderFaceHighlight(camera, blockPosition, hitNormal, grow, hitBoxIndex, boxes);
    }

    /// <summary>Queues the one outline round everything <paramref name="plan"/> would fill, pale where it fits and red where
    /// it does not, in the colors a held book's structure has them. Only the lines that would show with the object standing
    /// there are drawn (<see cref="HiddenLines"/>).</summary>
    internal void QueuePreview(Camera camera, PlacementPlan plan)
    {
        var (color, opacity) = GhostPass.LookOf(plan.Fits ? GhostCell.Missing : GhostCell.Wrong);
        var outline = plan.Outline();
        HiddenLines.Remove(_previewOutline.SegmentsOf(outline, OutlinePad), outline.Boxes, camera.RenderEye - plan.Main.Cell, _previewLines);
        QueueOutline(camera, plan.Main.Cell, _previewLines, color, opacity,
            SelectionPulse.Depth(mining: false));
    }

    /// <summary>Whether <see cref="RenderBlockSelection"/> or <see cref="QueuePreview"/> queued an outline this frame.</summary>
    internal bool HasQueuedOutlines => _queuedOutlines.Count > 0;

    /// <summary>
    /// Draws the outlines queued this frame (<see cref="HasQueuedOutlines"/>) and empties the queue. It runs after the
    /// translucent pass, so water, glass and ice never blend, refract or absorb over the outline. The water writes
    /// depth, so with <paramref name="sceneDepthFresh"/> (the translucent pass copied the scene's depth just before it
    /// drew, <see cref="TerrainPasses.CopiedSceneDepth"/>) the GL depth test is off and selection-fragment.glsl tests each
    /// fragment against that pre-translucent depth instead: hidden behind solid terrain and entities exactly as
    /// before, drawn over the water surface in front of it. Without a fresh copy (nothing translucent in view) it is an
    /// ordinary depth-tested draw.
    /// </summary>
    internal void RenderQueuedOutlines(Camera camera, bool sceneDepthFresh)
    {
        if (!HasQueuedOutlines) return;

        _owner.SelectionShader.Use();
        _gl.DepthMask(false);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _owner.SelectionShader.SetUniform("uDisplayMix", 0);
        _owner.SelectionShader.SetUniform("uTime", Lighting.Time);
        _owner.SelectionShader.SetUniform("uPulsePeriod", HudConfig.SelectionPulsePeriodSeconds);
        _owner.SelectionShader.SetUniform("uMVP", camera.GetViewProjection());
        _owner.SelectionShader.SetUniform("uSceneDepthTest", sceneDepthFresh ? 1 : 0);
        if (sceneDepthFresh)
        {
            _owner.SelectionShader.SetUniform("uSceneDepth", RenderManager.SceneReadUnit);
            Units.BindUnit(RenderManager.SceneReadUnit, TextureTarget.Texture2D, Targets.SceneDepthTex);
            Units.ActiveUnit(0);
            _gl.Disable(EnableCap.DepthTest);
        }

        // Back faces culled: a beam is a convex box, so each pixel then blends exactly one face of
        // it. Without that the front and back faces both blend, and an alpha a reads as 1-(1-a)^2,
        // which squashed the breath from 70..100 % into ~91..100 %.
        _gl.Enable(EnableCap.CullFace);
        _gl.CullFace(TriangleFace.Back);
        _gl.BindVertexArray(outlineVao);
        // Every queued outline in one upload from the buffer's start: the Vulkan renderer refills a streaming buffer no other way
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, outlineVbo);
        _gl.BufferSubData<Vector3>(BufferTargetARB.ArrayBuffer, 0, _outlineVertices.AsSpan(0, _queuedBeams * SelectionOutlineMesh.CornersPerBeam));
        foreach (var (firstBeam, beams, color, opacity, pulseDepth) in _queuedOutlines)
        {
            // sRGB-authored outline colors, decoded: the selection draws into the linear HDR target
            _owner.SelectionShader.SetUniform("uColor", color);
            _owner.SelectionShader.SetUniform("uOpacity", opacity);
            _owner.SelectionShader.SetUniform("uPulseDepth", pulseDepth);
            unsafe
            {
                _gl.DrawElements(PrimitiveType.Triangles, (uint)(beams * SelectionOutlineMesh.IndicesPerBeam),
                    DrawElementsType.UnsignedInt, (void*)(firstBeam * SelectionOutlineMesh.IndicesPerBeam * sizeof(uint)));
            }
        }
        _gl.Disable(EnableCap.CullFace);
        _gl.BindVertexArray(0);

        if (sceneDepthFresh)
        {
            _gl.Enable(EnableCap.DepthTest);
            _owner.SelectionShader.SetUniform("uSceneDepthTest", 0);
            Units.BindUnit(RenderManager.SceneReadUnit, TextureTarget.Texture2D, 0);
            Units.ActiveUnit(0);
        }
        _gl.DepthMask(true);
        _queuedOutlines.Clear();
        _queuedBeams = 0;
    }

    // Builds an outline local to blockPosition into the outline vertices after the beams already queued this
    // frame, for RenderQueuedOutlines to draw
    private void QueueOutline(Camera camera, Vector3 blockPosition, List<HitboxUnionEdges.Segment> segments, Vector3 color,
        float opacity, float pulseDepth)
    {
        var first = _queuedBeams;
        var beams = Math.Min(segments.Count, MaxOutlineBeams - first);
        if (beams <= 0) return;
        // Thickness grows with distance so the beams keep roughly the same on-screen width
        var thickness = MathF.Max(HudConfig.SelectionOutlineMinThickness,
            HudConfig.SelectionOutlinePixelScale * Vector3.Distance(camera.Position, blockPosition + new Vector3(0.5f)));
        // The outline is a thin beam per union edge (SelectionOutlineMesh) rather than GL lines, since
        // LineWidth is unreliable in a core profile. The vertices are already in world space.
        const int corners = SelectionOutlineMesh.CornersPerBeam;
        for (var i = 0; i < beams; i++)
        {
            var s = segments[i];
            SelectionOutlineMesh.BuildBeam(blockPosition + s.From, blockPosition + s.To, thickness,
                _outlineVertices.AsSpan((first + i) * corners, corners));
        }
        _queuedOutlines.Add((first, beams, color, opacity, pulseDepth));
        _queuedBeams += beams;
    }

    // The display-space highlight on every face connected to the hit box's hit face; drawn in the selection pass, before
    // the translucent pass, which shows it through water like the block itself
    private void RenderFaceHighlight(Camera camera, Vector3 blockPosition, Vector3 hitNormal, float grow,
        int hitBoxIndex, BlockHitbox[] boxes)
    {
        var faceIndex = FaceIndexFromNormal(hitNormal);
        if (faceIndex < 0) return;

        _owner.SelectionShader.Use();
        var viewProj = camera.GetViewProjection();
        _gl.DepthMask(false);
        var hit = Math.Clamp(hitBoxIndex, 0, boxes.Length - 1);
        if (hit != _faceRegionHit || hitNormal != _faceRegionNormal
                                  || !boxes.AsSpan().SequenceEqual(CollectionsMarshal.AsSpan(_faceBoxes)))
        {
            _faceBoxes.Clear();
            _faceBoxes.AddRange(boxes);
            _faceRegion = HitboxFaceRegion.Connected(boxes, hit, hitNormal);
            _faceRegionHit = hit;
            _faceRegionNormal = hitNormal;
        }
        var region = _faceRegion;
        // The face highlight mixes in display space (selection-fragment.glsl), so its color
        // stays sRGB and it reads the very target it writes: one quad touches each texel
        // once, which is what glTextureBarrier makes legal. Blending is off for that draw.
        _owner.SelectionShader.SetUniform("uColor", SelectionFaceColorSrgb);
        _owner.SelectionShader.SetUniform("uOpacity", 0.15f);
        _owner.SelectionShader.SetUniform("uDisplayMix", 1);
        _owner.SelectionShader.SetUniform("uScene", RenderManager.SceneReadUnit);
        Units.BindUnit(RenderManager.SceneReadUnit, TextureTarget.Texture2D, Targets.HdrColorTex);
        _gl.TextureBarrier();
        _gl.Disable(EnableCap.Blend);

        _gl.BindVertexArray(faceVao);
        // Every connected face of the surface lights up, not just the hit box's strip of it
        foreach (var index in region)
        {
            var box = boxes[index];
            var faceModel = Matrix4x4.CreateTranslation(new Vector3(-0.5f))
                            * Matrix4x4.CreateScale(box.Size + new Vector3(grow))
                            * Matrix4x4.CreateTranslation(blockPosition + box.Center + hitNormal * 0.003f);
            _owner.SelectionShader.SetUniform("uMVP", faceModel * viewProj);
            _gl.DrawArrays(GLEnum.TriangleFan, faceIndex * 4, 4);
        }

        _gl.Enable(EnableCap.Blend);
        // Never leave the render target sitting on a sampler unit
        Units.BindUnit(RenderManager.SceneReadUnit, TextureTarget.Texture2D, 0);
        Units.ActiveUnit(0);
        _gl.BindVertexArray(0);
        _gl.DepthMask(true);
    }

    /// <summary>
    /// Draws the block-breaking crack overlay on every face of each of the block's hitboxes:
    /// the sprite steps through <see cref="PlayerConfig.BreakOverlayFrames"/> stacked
    /// frames as progress goes 0 -> 1, the first frame being blank (see break-fragment.glsl).
    /// <paramref name="grow"/> is the block's current pop growth so the overlay tracks it while
    /// mining.
    /// </summary>
    internal void RenderBlockBreaking(Camera camera, Vector3 blockPosition, float progress, float grow = 0f,
        ushort blockId = 0, BlockHitbox[]? boxes = null)
    {
        if (progress <= 0f) return;

        _owner.BreakShader.Use();
        // The face quads wind either way; the outline turns culling off too, but cracks also draw with nothing selected
        _gl.Disable(EnableCap.CullFace);
        _gl.DepthMask(false);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

        boxes ??= BlockType.ById[blockId]?.Hitboxes ?? [BlockHitbox.FullCube];
        var frame = Math.Clamp((int)(progress * PlayerConfig.BreakOverlayFrames), 0,
            PlayerConfig.BreakOverlayFrames - 1);
        _owner.BreakShader.SetUniform("uFrame", (float)frame);
        Units.BindUnit(0, TextureTarget.Texture2DArray, _owner.BreakProgressTexture);

        _gl.BindVertexArray(faceVao);
        // Inflated slightly past the grown box so the overlay never z-fights the block.
        // UVs are cropped to the face's cell-space footprint so thin boxes sample a strip
        // of the crack sprite at full-texel density instead of a squashed whole frame.
        var pad = new Vector3(0.004f + grow);
        var viewProj = camera.GetViewProjection();
        foreach (var box in boxes)
        {
            var model = Matrix4x4.CreateTranslation(new Vector3(-0.5f))
                        * Matrix4x4.CreateScale(box.Size + pad)
                        * Matrix4x4.CreateTranslation(blockPosition + box.Center);
            _owner.BreakShader.SetUniform("uMVP", model * viewProj);
            for (var face = 0; face < 6; face++)
            {
                var (offset, scale) = BreakOverlayUv.ForFace(face, box);
                _owner.BreakShader.SetUniform("uUvOffset", offset);
                _owner.BreakShader.SetUniform("uUvScale", scale);
                _gl.DrawArrays(GLEnum.TriangleFan, face * 4, 4);
            }
        }

        _gl.BindVertexArray(0);
        _gl.DepthMask(true);
    }

    private void CreateSelectionGeometry()
    {
        // The outline's vertices are rewritten per hitbox each frame; its indices never change.
        var outlineIndices = new uint[MaxOutlineBeams * SelectionOutlineMesh.IndicesPerBeam];
        SelectionOutlineMesh.BuildIndices(outlineIndices);

        outlineVao = _gl.GenVertexArray();
        outlineVbo = _gl.GenBuffer();
        outlineEbo = _gl.GenBuffer();

        _gl.BindVertexArray(outlineVao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, outlineVbo);
        unsafe
        {
            _gl.BufferData(BufferTargetARB.ArrayBuffer,
                (nuint)(_outlineVertices.Length * 3 * sizeof(float)), null, BufferUsageARB.DynamicDraw);
        }
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, outlineEbo);
        _gl.BufferData<uint>(BufferTargetARB.ElementArrayBuffer, outlineIndices, BufferUsageARB.StaticDraw);
        unsafe
        {
            _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 3 * sizeof(float), (void*)0);
        }
        _gl.EnableVertexAttribArray(0);

        Span<float> faceVertices =
        [
            // Cube faces in Chunk.CubeFaces order, each a 4-vertex triangle fan, interleaved as
            // position.xyz + face-local uv. The two in-plane axes carry uv 0..1; the break
            // shader crops them to the hitbox face via uUvOffset/uUvScale, so a full cube
            // samples the whole sprite frame and a thin box a strip of it.
            0f, 0f, 0f, 0f, 0f,   1f, 0f, 0f, 1f, 0f,
            1f, 1f, 0f, 1f, 1f,   0f, 1f, 0f, 0f, 1f,
            1f, 0f, 1f, 1f, 0f,   0f, 0f, 1f, 0f, 0f,
            0f, 1f, 1f, 0f, 1f,   1f, 1f, 1f, 1f, 1f,
            0f, 0f, 1f, 1f, 0f,   0f, 0f, 0f, 0f, 0f,
            0f, 1f, 0f, 0f, 1f,   0f, 1f, 1f, 1f, 1f,
            1f, 0f, 0f, 0f, 0f,   1f, 0f, 1f, 1f, 0f,
            1f, 1f, 1f, 1f, 1f,   1f, 1f, 0f, 0f, 1f,
            0f, 1f, 0f, 0f, 0f,   0f, 1f, 1f, 0f, 1f,
            1f, 1f, 1f, 1f, 1f,   1f, 1f, 0f, 1f, 0f,
            0f, 0f, 1f, 0f, 1f,   1f, 0f, 1f, 1f, 1f,
            1f, 0f, 0f, 1f, 0f,   0f, 0f, 0f, 0f, 0f
        ];

        faceVao = _gl.GenVertexArray();
        faceVbo = _gl.GenBuffer();
        _gl.BindVertexArray(faceVao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, faceVbo);
        _gl.BufferData<float>(BufferTargetARB.ArrayBuffer, faceVertices, BufferUsageARB.StaticDraw);
        unsafe
        {
            _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 5 * sizeof(float), (void*)0);
            _gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 5 * sizeof(float),
                (void*)(3 * sizeof(float)));
        }
        _gl.EnableVertexAttribArray(0);
        _gl.EnableVertexAttribArray(1);
        _gl.BindVertexArray(0);
    }

    /// <summary>The pop's VAO over its two streaming buffers, which <see cref="RenderBlockPop"/> fills each draw.</summary>
    private void CreatePopGeometry()
    {
        _popVao = _gl.GenVertexArray();
        _popVbo = _gl.GenBuffer();
        _popEbo = _gl.GenBuffer();
        _gl.BindVertexArray(_popVao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _popVbo);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _popEbo);
        Mesh.ConfigureVertexAttribs(_gl);
        _gl.BindVertexArray(0);
    }
    private static int FaceIndexFromNormal(Vector3 normal)
    {
        if (normal == new Vector3(0, 0, -1)) return 0;
        if (normal == new Vector3(0, 0, 1)) return 1;
        if (normal == new Vector3(-1, 0, 0)) return 2;
        if (normal == new Vector3(1, 0, 0)) return 3;
        if (normal == new Vector3(0, 1, 0)) return 4;
        if (normal == new Vector3(0, -1, 0)) return 5;
        return -1;
    }

    /// <summary>Frees the outline, face and pop buffers, in the order the renderer always
    /// freed them.</summary>
    public void Dispose()
    {
        _gl.DeleteBuffer(outlineVbo);
        _gl.DeleteBuffer(outlineEbo);
        _gl.DeleteVertexArray(outlineVao);
        _gl.DeleteBuffer(faceVbo);
        _gl.DeleteVertexArray(faceVao);
        _gl.DeleteBuffer(_popVbo);
        _gl.DeleteBuffer(_popEbo);
        _gl.DeleteVertexArray(_popVao);
    }
}
