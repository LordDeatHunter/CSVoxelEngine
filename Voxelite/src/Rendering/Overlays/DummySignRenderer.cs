using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Rendering.Actors;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// Writes each training dummy's damage per second on the sign its model wears (<see cref="TrainingDummy.SignPart"/>): dark
/// ink flat on the board's front face, carried by the part's own matrix and the body's wobble, so it leans with the board.
/// Far ones first, fading toward <see cref="DummyConfig.SignRangeBlocks"/>. Main thread only.
/// </summary>
internal sealed class DummySignRenderer(GL gl, BitmapFont font) : IDisposable
{
    private const string Caption = "DPS";
    private const int MaxGlyphs = 8;
    private static readonly Rgba Ink = WorldTextBatch.Face(new Vector3(0.1f, 0.06f, 0.03f));

    private readonly WorldTextBatch _texts = new(gl, font, DummyConfig.DrawnSigns * 2, MaxGlyphs);
    private readonly List<(float Distance, TrainingDummy Dummy)> _shown = [];

    internal void Render(IReadOnlyList<TrainingDummy> dummies, MobPasses mobs, Matrix4x4 viewProj, Vector3 cameraPos,
        Vector3 fogColor, float fogNear, float fogFar)
    {
        _shown.Clear();
        foreach (var dummy in dummies)
        {
            var distance = Vector3.Distance(dummy.Position, cameraPos);
            if (distance < DummyConfig.SignRangeBlocks) _shown.Add((distance, dummy));
        }
        if (_shown.Count == 0) return;
        _shown.Sort(static (a, b) => b.Distance.CompareTo(a.Distance));
        if (_shown.Count > DummyConfig.DrawnSigns) _shown.RemoveRange(0, _shown.Count - DummyConfig.DrawnSigns);

        _texts.Begin();
        foreach (var (distance, dummy) in _shown)
        {
            if (mobs.RigOf(dummy.Type) is not { } rig || rig.Skeleton.IndexOf(TrainingDummy.SignPart) is not (>= 0 and var part))
                continue;
            var board = rig.Meshes[part];
            var matrix = dummy.PoseFor(rig.Skeleton, mobs.Frame)[part] * dummy.BodyEffect(dummy.Feet);
            // The model faces -Z, so the board's front is its near face
            var front = new Vector3((board.BoundsMin.X + board.BoundsMax.X) * 0.5f, (board.BoundsMin.Y + board.BoundsMax.Y) * 0.5f,
                board.BoundsMin.Z - DummyConfig.SignTextLift);
            var center = Vector3.Transform(front, matrix);
            var normal = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, matrix));
            if (Vector3.Dot(cameraPos - center, normal) <= 0f) continue;

            var up = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, matrix));
            var alpha = MathUtils.Clamp01((DummyConfig.SignRangeBlocks - distance) / DummyConfig.SignFadeBlocks);
            _texts.AddFlat(DamageMeter.Format(dummy.Meter.Dps), center + up * DummyConfig.NumberRise, normal, up,
                DummyConfig.NumberCapHeight, DummyConfig.SignTextWidth, side: 0f, Ink, alpha);
            _texts.AddFlat(Caption, center - up * DummyConfig.CaptionDrop, normal, up,
                DummyConfig.CaptionCapHeight, DummyConfig.SignTextWidth, side: 0f, Ink, alpha);
        }
        _texts.Draw(viewProj, cameraPos, fogColor, fogNear, fogFar);
    }

    public void Dispose() => _texts.Dispose();
}
