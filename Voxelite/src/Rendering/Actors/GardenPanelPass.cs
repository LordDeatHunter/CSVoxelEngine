using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Silk.NET.OpenGL;
using StbImageSharp;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The pictures on the Lost Gardens' stones (<see cref="GardenPanel"/>): the murals' rows and grids of icons, the things over
/// the counting dials and the numbers on them. They are not in the block textures: each is laid out from the garden's own
/// furniture (<see cref="GardenPanel.LayOut"/>) and drawn as flat quads a hair off the stone, in the entity pass, so the
/// curtain hanging before a hidden mural covers it by depth. A panel whose stone was mined shows nothing. Owns the icon
/// sheet's array texture and its quads (a <see cref="SpriteQuadBatch"/>, unlit, so the light at the stone is their tint).
/// Render thread only.
/// </summary>
internal sealed class GardenPanelPass : IDisposable
{
    private const string SheetPath = "assets/textures/garden/puzzle_icons.png";
    private const float Lift = 0.01f;

    private static readonly (int X, int Z)[] AllSides = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    private readonly GL _gl;
    private readonly RenderManager _owner;
    private readonly SpriteQuadBatch _batch;
    private readonly uint _texture;
    private readonly GardenGlyph[] _face = new GardenGlyph[1];

    internal GardenPanelPass(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        _batch = new SpriteQuadBatch(gl, owner);
        _texture = LoadSheet(gl);
    }

    // One layer an icon, in the enum's order
    private static uint LoadSheet(GL gl)
    {
        using var stream = File.OpenRead(SheetPath);
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        var frames = Enum.GetValues<GardenIcon>().Length;
        if (image.Width != image.Height * frames)
            throw new InvalidOperationException(
                $"'{SheetPath}' is {image.Width}x{image.Height}; expected one row of {frames} square icons.");
        var layers = new List<byte[]>(frames);
        for (var f = 0; f < frames; f++)
            layers.Add(TextureLoader.CropFrame(image.Data, image.Width, image.Height, frames, 1, f));
        return TextureLoader.UploadArray(gl, layers, image.Height, image.Height, srgb: true);
    }

    /// <summary>Draws the panels near the camera whose stones still stand.</summary>
    internal void Render(Camera camera, GardenManager gardens, GardenPuzzles puzzles, ChunkManager chunks)
    {
        if (gardens.Records.Count == 0) return;
        var eye = camera.RenderEye;
        var viewProj = camera.GetViewProjection();
        var frustum = new Frustum(viewProj);
        foreach (var record in gardens.Records)
        {
            var (x, y, z) = eye.BlockCell();
            if (!record.Site.Holds(x, y, z)) continue;
            foreach (var hint in record.Site.Furniture.Hints) Add(record.Site, hint.Panel, hint.Panel.Glyphs, frustum, eye, chunks);
            foreach (var room in record.Site.Furniture.Puzzles)
            foreach (var panel in room.Panels)
            {
                if (panel.Piece >= 0) _face[0] = new GardenGlyph(puzzles.Of(record, room).FaceOf(panel.Piece));
                Add(record.Site, panel, panel.Piece >= 0 ? _face : panel.Glyphs, frustum, eye, chunks);
            }
        }
        _batch.Flush(viewProj, eye, _texture);
    }

    private void Add(GardenSite site, GardenPanel panel, GardenGlyph[] glyphs, in Frustum frustum, Vector3 eye, ChunkManager chunks)
    {
        var (x, z) = site.ToWorld(panel.Cell.U, panel.Cell.V);
        var middle = new Vector3(x + 0.5f, panel.Cell.Y + 0.5f, z + 0.5f);
        if (Vector3.DistanceSquared(middle, eye) > GardenConfig.PanelDrawBlocks * GardenConfig.PanelDrawBlocks) return;
        if (!StationPasses.InView(frustum, new Vector3(x, panel.Cell.Y, z), GardenPanel.MostBlocks)
            || !Stands(site, panel, chunks))
            return;
        if (panel.Wall is { } wall)
        {
            var (dx, dz) = site.DirectionToWorld(wall.Outward.DU, wall.Outward.DV);
            AddFace(panel, glyphs, middle, dx, dz);
            return;
        }
        foreach (var (dx, dz) in AllSides) AddFace(panel, glyphs, middle, dx, dz);
    }

    private static bool Stands(GardenSite site, GardenPanel panel, ChunkManager chunks)
    {
        foreach (var cell in panel.Cells)
        {
            var (x, z) = site.ToWorld(cell.U, cell.V);
            if (!site.Furniture.TryGetCell(cell.U, cell.Y, cell.V, out var laid)
                || !chunks.TryGetCell(x, cell.Y, z, out var id, out _) || id != StructureCell.BlockOf(laid))
                return false;
        }
        return true;
    }

    // The picture on the side of the stone seen by somebody looking along world (dx, dz)
    private void AddFace(GardenPanel panel, GardenGlyph[] glyphs, Vector3 middle, int dx, int dz)
    {
        var (rx, rz) = GardenPanel.RightOf(dx, dz);
        var right = new Vector3(rx, 0f, rz);
        var front = middle - new Vector3(dx, 0f, dz) * (0.5f + Lift);
        var corner = front - right * 0.5f - new Vector3(0f, 0.5f, 0f);
        // The light before the stone, not in it
        var light = _owner.LightAt(front - new Vector3(dx, 0f, dz) * 0.5f);
        var shade = Math.Clamp(MathF.Max(light.Block, light.Sun * (0.22f + 0.78f * _owner.Lighting.Dayness)), 0.25f, 1f);
        var color = Rgba.FromFloat(shade, shade, shade);
        var marks = panel.Columns > 0
            ? GardenPanel.LayOutGrid(glyphs, panel.Width, panel.Columns)
            : GardenPanel.LayOut(glyphs, panel.Width);
        foreach (var mark in marks)
        {
            var low = corner + right * (mark.X - mark.Size * 0.5f) + new Vector3(0f, mark.Y - mark.Size * 0.5f, 0f);
            var up = new Vector3(0f, mark.Size, 0f);
            var across = right * mark.Size;
            _batch.Quad(Matrix4x4.Identity, low, low + up, low + up + across, low + across,
                new Vector2(0f, 1f), Vector2.Zero, new Vector2(1f, 0f), Vector2.One, color, (ushort)mark.Icon);
        }
    }

    public void Dispose()
    {
        _batch.Dispose();
        _gl.DeleteTexture(_texture);
    }
}
