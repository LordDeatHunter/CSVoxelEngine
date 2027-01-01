using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.Simulation.Museum;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>Engraves the brass plates of the museum pedestals near the eye (<see cref="WorldTextBatch"/>): the dinosaur's name
/// over how many of its bones are missing. Main thread only.</summary>
internal sealed class PedestalPlateRenderer(GL gl, BitmapFont font) : IDisposable
{
    private const int Lines = 2;
    private const int MaxLineLength = 24;
    // Of the plate's height: how tall the two lines' capitals are, and how far each stands from its middle
    private const float NameShare = 0.34f;
    private const float CountShare = 0.24f;
    private const float NameRise = 0.2f;
    private const float CountFall = 0.25f;
    // Of its width, how much a line may take
    private const float WidthShare = 0.88f;
    // How far the writing stands off the brass, in blocks
    private const float Lift = 0.008f;

    private static readonly Rgba Ink = WorldTextBatch.Face(new Vector3(0.16f, 0.09f, 0.03f));

    private readonly WorldTextBatch _texts = new(gl, font, MuseumConfig.DrawnPlates * Lines, MaxLineLength);
    private readonly List<(float Distance, Vector3 Center, Vector3 Normal, Pedestal Pedestal)> _shown = [];

    internal void Render(IReadOnlyList<Pedestal> pedestals, Matrix4x4 viewProj, Vector3 cameraPos, Vector3 fogColor, float fogNear, float fogFar)
    {
        _shown.Clear();
        foreach (var pedestal in pedestals)
        {
            var normal = MultiblockShape.FrontNormal(pedestal.Facing);
            var center = pedestal.Type.Multiblock!.ToWorld(pedestal.Anchor, pedestal.Facing, pedestal.Profile.Plate) + normal * Lift;
            var distance = Vector3.Distance(center, cameraPos);
            if (distance < MuseumConfig.PlateRangeBlocks && Vector3.Dot(cameraPos - center, normal) > 0f)
                _shown.Add((distance, center, normal, pedestal));
        }
        if (_shown.Count == 0) return;
        _shown.Sort(static (a, b) => b.Distance.CompareTo(a.Distance));
        if (_shown.Count > MuseumConfig.DrawnPlates) _shown.RemoveRange(0, _shown.Count - MuseumConfig.DrawnPlates);

        _texts.Begin();
        foreach (var (distance, center, normal, pedestal) in _shown)
        {
            var alpha = MathUtils.Clamp01((MuseumConfig.PlateRangeBlocks - distance) / MuseumConfig.PlateFadeBlocks);
            var size = pedestal.Profile.PlateSize;
            var (name, count) = TextOf(pedestal);
            Line(name, NameRise, NameShare);
            Line(count, -CountFall, CountShare);

            void Line(string text, float rise, float share) =>
                _texts.AddFlat(text, center + Vector3.UnitY * (rise * size.Y), normal, Vector3.UnitY, share * size.Y,
                    size.X * WidthShare, 0f, Ink, alpha);
        }
        _texts.Draw(viewProj, cameraPos, fogColor, fogNear, fogFar);
    }

    private static (string Name, string Count) TextOf(Pedestal pedestal)
    {
        if (pedestal.Skeleton is not { } skeleton) return ("Empty", "Bring it a fossil");
        return (skeleton.Name, skeleton.MissingFrom(pedestal.Bones) switch
        {
            0 => "Complete",
            1 => "1 bone missing",
            var missing => $"{missing} bones missing",
        });
    }

    public void Dispose() => _texts.Dispose();
}
