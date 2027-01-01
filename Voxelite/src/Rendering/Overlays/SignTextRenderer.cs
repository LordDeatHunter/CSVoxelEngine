using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.Simulation.Signs;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// Draws what is written on the signs near the eye as dark ink flat on each board's front (<see cref="WorldTextBatch"/>),
/// far ones first, fading out toward <see cref="SignConfig.TextRangeBlocks"/>. Ink is near black, so it needs no light of
/// its own: a dark board hides it. Terrain hides it like any geometry, and it shows from the front only. Main thread only.
/// </summary>
internal sealed class SignTextRenderer(GL gl, BitmapFont font) : IDisposable
{
    private static readonly Rgba Ink = WorldTextBatch.Face(new Vector3(0.1f, 0.06f, 0.03f));

    private readonly WorldTextBatch _texts = new(gl, font, SignConfig.DrawnSigns * SignConfig.Lines, SignConfig.MaxLineLength);
    private readonly List<(float Distance, Vector3 Center, Vector3 Normal, SignWriting Writing)> _shown = [];

    internal void Render(SignManager signs, ChunkManager chunks, Matrix4x4 viewProj, Vector3 cameraPos, Vector3 fogColor,
        float fogNear, float fogFar)
    {
        _shown.Clear();
        foreach (var (cell, writing) in signs.Texts)
        {
            var corner = new Vector3(cell.X, cell.Y, cell.Z);
            var distance = Vector3.Distance(corner + new Vector3(0.5f), cameraPos);
            if (distance >= SignConfig.TextRangeBlocks
                || !chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out var state)
                || BlockType.ById[id]?.SignFaceAt(state) is not { } face)
                continue;
            var normal = HorizontalFacing.FrontOf(state & 3);
            var center = corner + face + normal * SignConfig.TextLift;
            if (Vector3.Dot(cameraPos - center, normal) > 0f) _shown.Add((distance, center, normal, writing));
        }
        if (_shown.Count == 0) return;
        _shown.Sort(static (a, b) => b.Distance.CompareTo(a.Distance));
        if (_shown.Count > SignConfig.DrawnSigns) _shown.RemoveRange(0, _shown.Count - SignConfig.DrawnSigns);

        _texts.Begin();
        foreach (var (distance, center, normal, writing) in _shown)
        {
            var lines = writing.Lines;
            var side = writing.Align switch
            {
                SignAlign.Left => -1f,
                SignAlign.Right => 1f,
                _ => 0f,
            };
            var alpha = MathUtils.Clamp01((SignConfig.TextRangeBlocks - distance) / SignConfig.TextFadeBlocks);
            for (var i = 0; i < lines.Length; i++)
            {
                var up = ((lines.Length - 1) * 0.5f - i) * SignConfig.LinePitch;
                _texts.AddFlat(lines[i], center + Vector3.UnitY * up, normal, Vector3.UnitY, SignConfig.CapHeight,
                    SignConfig.TextWidth, side, Ink, alpha);
            }
        }
        _texts.Draw(viewProj, cameraPos, fogColor, fogNear, fogFar);
    }

    public void Dispose() => _texts.Dispose();
}
