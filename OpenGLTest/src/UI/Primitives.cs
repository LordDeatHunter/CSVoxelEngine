using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Stations;
using VoxelEngine.Data;
using VoxelEngine.Graphics;

namespace VoxelEngine.UI;

/// <summary>
/// Mesh factories for simple shapes, built in the same <see cref="Vertex"/> layout the world
/// meshes use so any of the existing shaders can draw them. Every shape is centered on the
/// origin and sized in local units, leaving placement to the caller's model matrix — a single
/// unit shape can therefore be built once and reused at any size.
///
/// Shapes carry a vertex color with alpha. A solid-color shape is just an untextured draw
/// (see uUseTexture in ui-fragment.glsl); a textured one takes a <see cref="UvRect"/>, either
/// the full image (layer 0 of a single-slice texture) or one tile of the block atlas.
/// </summary>
public static class Primitives
{
    private const int FaceCount = 6;
    private const int CornersPerFace = 4;

    /// <summary>
    /// A square in the XY plane at z = 0, centered on the origin. Y grows upwards in the
    /// shape's own space; a UI projection with a flipped Y axis renders it upright.
    /// </summary>
    public static Mesh CreateSquare(GL gl, float size = 1f, Rgba? color = null, UvRect? uv = null)
        => CreateRectangle(gl, size, size, color, uv);

    /// <summary>A rectangle in the XY plane at z = 0, centered on the origin.</summary>
    public static Mesh CreateRectangle(GL gl, float width, float height, Rgba? color = null, UvRect? uv = null)
    {
        var tint = color ?? Rgba.White;
        var halfWidth = width * 0.5f;
        var halfHeight = height * 0.5f;

        var rect = uv ?? UvRect.Full;
        Span<Vector2> corners = stackalloc Vector2[CornersPerFace];
        rect.CornersTo(corners);

        Span<Vertex> vertices =
        [
            Vert(new Vector3(-halfWidth, -halfHeight, 0f), tint, corners[0], rect.Layer),
            Vert(new Vector3(-halfWidth, halfHeight, 0f), tint, corners[1], rect.Layer),
            Vert(new Vector3(halfWidth, halfHeight, 0f), tint, corners[2], rect.Layer),
            Vert(new Vector3(halfWidth, -halfHeight, 0f), tint, corners[3], rect.Layer)
        ];

        Span<ushort> indices = [0, 1, 2, 0, 2, 3];
        return new Mesh(gl, vertices, indices);
    }

    /// <summary>A cube centered on the origin, with the same <see cref="UvRect"/> on all faces.</summary>
    public static Mesh CreateCube(GL gl, float size = 1f, Rgba? color = null, UvRect? uv = null)
    {
        Span<UvRect> faceUvs = stackalloc UvRect[FaceCount];
        faceUvs.Fill(uv ?? UvRect.Full);
        return CreateCube(gl, size, color, faceUvs);
    }

    /// <summary>
    /// A cube centered on the origin with a per-face texture region, indexed in
    /// <see cref="Chunk.CubeFaces"/> order: -Z, +Z, -X, +X, +Y, -Y.
    /// </summary>
    /// <param name="gl">The GL context the mesh is created on.</param>
    /// <param name="size">Edge length of the cube.</param>
    /// <param name="color">Vertex color; white when null.</param>
    /// <param name="faceUvs">Per-face texture region, in <see cref="Chunk.CubeFaces"/> order.</param>
    /// <param name="faceShades">
    /// Optional per-face brightness multiplier, so a cube reads as lit without normals in the
    /// vertex format. Defaults to flat, unshaded faces.
    /// </param>
    public static Mesh CreateCube(GL gl, float size, Rgba? color, ReadOnlySpan<UvRect> faceUvs,
        ReadOnlySpan<float> faceShades = default)
    {
        if (faceUvs.Length < FaceCount)
            throw new ArgumentException($"Expected {FaceCount} face UVs, got {faceUvs.Length}", nameof(faceUvs));

        var tint = color ?? Rgba.White;
        var vertices = new Vertex[FaceCount * CornersPerFace];
        var indices = new ushort[FaceCount * 6];
        Span<Vector2> corners = stackalloc Vector2[CornersPerFace];

        for (var face = 0; face < FaceCount; face++)
        {
            faceUvs[face].CornersTo(corners);

            var shaded = faceShades.IsEmpty ? tint : Shade(tint, faceShades[face]);
            // CubeFaces positions span the 0..1 unit cube, so recenter before scaling
            var positions = Chunk.CubeFaces[face].face;
            var normal = Chunk.CubeFaces[face].normal;

            for (var corner = 0; corner < CornersPerFace; corner++)
            {
                var position = (positions[corner] - new Vector3(0.5f)) * size;
                vertices[face * CornersPerFace + corner] =
                    Vert(position, shaded, corners[corner], faceUvs[face].Layer, normal);
            }

            var offset = (ushort)(face * CornersPerFace);
            indices[face * 6 + 0] = offset;
            indices[face * 6 + 1] = (ushort)(offset + 1);
            indices[face * 6 + 2] = (ushort)(offset + 2);
            indices[face * 6 + 3] = offset;
            indices[face * 6 + 4] = (ushort)(offset + 2);
            indices[face * 6 + 5] = (ushort)(offset + 3);
        }

        return new Mesh(gl, vertices, indices);
    }

    /// <summary>
    /// A unit square lying flat in the XZ plane at y = 0, facing +Y and centered on the origin —
    /// the surface of a liquid in a vessel, scaled and lifted by the caller's model matrix.
    /// Tinted by <paramref name="color"/> and lit as fully sun- and block-lit, so a molten pool
    /// reads as self-lit at night instead of going black inside a kiln.
    /// </summary>
    public static Mesh CreateFlatQuad(GL gl, Rgba color, UvRect uv)
    {
        Span<Vector2> corners = stackalloc Vector2[CornersPerFace];
        uv.CornersTo(corners);

        // The +Y face of the unit cube, recentered on the origin and flattened onto y = 0
        var positions = Chunk.CubeFaces[4].face;
        var vertices = new Vertex[CornersPerFace];
        for (var corner = 0; corner < CornersPerFace; corner++)
        {
            var p = positions[corner];
            vertices[corner] = new Vertex(new Vector3(p.X - 0.5f, 0f, p.Z - 0.5f), color,
                corners[corner], uv.Layer, sun: 1f, block: 1f, normal: Vector3.UnitY);
        }

        Span<ushort> indices = [0, 1, 2, 0, 2, 3];
        return new Mesh(gl, vertices, indices);
    }

    /// <summary>
    /// A flat eight-sided surface in the XZ plane at y = 0, <paramref name="width"/> from side to side with two sides facing
    /// each axis, facing +Y and centered on the origin: what fills a round vessel. The tile lies on it at a block's scale.
    /// </summary>
    public static Mesh CreateFlatOctagon(GL gl, float width, Rgba color, ushort tile)
    {
        const int corners = 8;
        var reach = width * 0.5f / MathF.Cos(MathF.PI / corners);
        var vertices = new Vertex[corners];
        for (var corner = 0; corner < corners; corner++)
        {
            // Counterclockwise seen from above, like the quad's
            var angle = -MathF.Tau * (corner + 0.5f) / corners;
            var (x, z) = (MathF.Cos(angle) * reach, MathF.Sin(angle) * reach);
            vertices[corner] = new Vertex(new Vector3(x, 0f, z), color, new Vector2(x + 0.5f, z + 0.5f), tile, sun: 1f, block: 1f,
                normal: Vector3.UnitY);
        }
        Span<ushort> indices = stackalloc ushort[(corners - 2) * 3];
        for (var i = 0; i < corners - 2; i++)
        {
            indices[i * 3] = 0;
            indices[i * 3 + 1] = (ushort)(i + 1);
            indices[i * 3 + 2] = (ushort)(i + 2);
        }
        return new Mesh(gl, vertices, indices);
    }

    /// <summary>
    /// A block's baked model as a standalone mesh, centered on the origin, so drops,
    /// primed blocks and inventory icons all show the same shape the world does. Faces are
    /// shaded as fully unoccluded (AO 3) — nothing stands beside a floating copy of a block.
    /// </summary>
    public static Mesh CreateBlockModel(GL gl, BakedModel model, float size = 1f) =>
        CreateBlockModel(gl, model.Quads, size);

    /// <summary>
    /// A subset of a baked model's quads as a standalone mesh, centered on the origin like the
    /// full-model variant above. The quern's spinning top is built this way: the plate and
    /// handle quads above its model's air gap, rotating about the cell center.
    /// </summary>
    public static Mesh CreateBlockModel(GL gl, IReadOnlyList<BakedQuad> quads, float size = 1f,
        Vector3? center = null)
    {
        var origin = center ?? new Vector3(0.5f);
        var vertices = new Vertex[quads.Count * CornersPerFace];
        var indices = new ushort[quads.Count * 6];

        for (var q = 0; q < quads.Count; q++)
        {
            var quad = quads[q];
            // ShadeLut already folds face brightness and AO into a 0..255 byte; an element
            // with shade off keeps full brightness, exactly like the chunk mesher
            var shade = quad.Shade ? ChunkFaceTables.ShadeLut[(quad.Face << 2) | 3] / 255f : 1f;
            var tint = Shade(Rgba.White, shade);

            for (var corner = 0; corner < CornersPerFace; corner++)
            {
                // Baked positions span the 0..1 cell (a multiblock's 0..2 volume, centered on
                // `center`), so recenter before scaling
                var position = (quad.Positions[corner] - origin) * size;
                vertices[q * CornersPerFace + corner] =
                    Vert(position, tint, quad.Uvs[corner], quad.Tile, quad.Normal);
            }

            var offset = (ushort)(q * CornersPerFace);
            indices[q * 6 + 0] = offset;
            indices[q * 6 + 1] = (ushort)(offset + 1);
            indices[q * 6 + 2] = (ushort)(offset + 2);
            indices[q * 6 + 3] = offset;
            indices[q * 6 + 4] = (ushort)(offset + 2);
            indices[q * 6 + 5] = (ushort)(offset + 3);
        }

        return new Mesh(gl, vertices, indices);
    }

    /// <summary>
    /// A 2D sprite extruded by two texels: full-texture front and back faces plus side walls
    /// around every opaque pixel's exposed edges, so the sprite reads as a thin slab with the
    /// texture's own silhouette. Transparent fragments are cut out by the world shader's
    /// alpha discard, exactly like leaf holes. <paramref name="rgba"/> holds top-first rows
    /// (StbImageSharp order); a pixel is solid when its alpha is at least 128.
    /// </summary>
    public static Mesh CreateExtrudedSprite(GL gl, byte[] rgba, int width, int height, float size = 1f)
    {
        var half = size * 0.5f;
        var depth = 2f * SpritePose.HalfThickness(size, width);
        var zFront = depth * 0.5f;
        var zBack = -zFront;

        bool Solid(int x, int y)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return false;
            return rgba[(y * width + x) * 4 + 3] >= 128;
        }

        var vertices = new List<Vertex>(64);
        var indices = new List<ushort>(96);

        // Front (+Z) and back (-Z) faces: the whole sprite, upright (image top maps to +Y).
        // UV v = 0 is the image's top row: TextureLoader uploads rows top-first with no flip,
        // so the first memory row lands on v = 0.
        Span<Vector2> corners = stackalloc Vector2[CornersPerFace];
        UvRect.Full.CornersTo(corners);
        Span<Vector3> facePositions =
        [
            new Vector3(-half, -half, zFront),
            new Vector3(-half, half, zFront),
            new Vector3(half, half, zFront),
            new Vector3(half, -half, zFront),
        ];
        for (var i = 0; i < CornersPerFace; i++)
            vertices.Add(Vert(facePositions[i], Rgba.White, corners[i], Vector3.UnitZ));
        indices.AddRange([0, 1, 2, 0, 2, 3]);

        var backBase = (ushort)vertices.Count;
        for (var i = 0; i < CornersPerFace; i++)
            vertices.Add(Vert(facePositions[i] with { Z = zBack }, Rgba.White, corners[i], -Vector3.UnitZ));
        indices.AddRange([(ushort)(backBase + 0), (ushort)(backBase + 2), (ushort)(backBase + 1),
            (ushort)(backBase + 0), (ushort)(backBase + 3), (ushort)(backBase + 2)]);

        // Side walls, one quad per exposed pixel edge, UV'd to the edge texel's center so
        // nearest filtering paints the wall the texel's own color.
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            if (!Solid(x, y)) continue;

            var x0 = x / (float)width * size - half;
            var x1 = (x + 1) / (float)width * size - half;
            var y1 = half - y / (float)height * size;
            var y0 = half - (y + 1) / (float)height * size;
            var uv = new Vector2((x + 0.5f) / width, (y + 0.5f) / height);

            if (!Solid(x, y - 1)) AddWall(new Vector3(x0, y1, zFront), new Vector3(x1, y1, zFront),
                new Vector3(x1, y1, zBack), new Vector3(x0, y1, zBack), Vector3.UnitY, uv);
            if (!Solid(x, y + 1)) AddWall(new Vector3(x0, y0, zFront), new Vector3(x0, y0, zBack),
                new Vector3(x1, y0, zBack), new Vector3(x1, y0, zFront), -Vector3.UnitY, uv);
            if (!Solid(x - 1, y)) AddWall(new Vector3(x0, y0, zFront), new Vector3(x0, y1, zFront),
                new Vector3(x0, y1, zBack), new Vector3(x0, y0, zBack), -Vector3.UnitX, uv);
            if (!Solid(x + 1, y)) AddWall(new Vector3(x1, y0, zFront), new Vector3(x1, y0, zBack),
                new Vector3(x1, y1, zBack), new Vector3(x1, y1, zFront), Vector3.UnitX, uv);
        }

        void AddWall(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector2 wallUv)
        {
            var quadBase = (ushort)vertices.Count;
            vertices.Add(Vert(a, Rgba.White, wallUv, normal));
            vertices.Add(Vert(b, Rgba.White, wallUv, normal));
            vertices.Add(Vert(c, Rgba.White, wallUv, normal));
            vertices.Add(Vert(d, Rgba.White, wallUv, normal));
            indices.AddRange([(ushort)(quadBase + 0), (ushort)(quadBase + 1), (ushort)(quadBase + 2),
                (ushort)(quadBase + 0), (ushort)(quadBase + 2), (ushort)(quadBase + 3)]);
        }

        return new Mesh(gl,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vertices),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(indices));

    }

    private static Vertex Vert(Vector3 position, Rgba color, Vector2 uv, ushort layer, Vector3? normal = null) =>
        new(position, color.R, color.G, color.B, color.A, uv, layer, 1f, 0f, normal);

    // Single-slice textures (sprites): plain 0..1 UVs on layer 0
    private static Vertex Vert(Vector3 position, Rgba color, Vector2 uv, Vector3? normal = null) =>
        Vert(position, color, uv, 0, normal);

    private static Rgba Shade(Rgba color, float factor) =>
        Rgba.FromFloat(color.R / 255f * factor, color.G / 255f * factor, color.B / 255f * factor,
            color.A / 255f);
}
