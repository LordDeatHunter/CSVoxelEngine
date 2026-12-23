using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using static VoxelEngine.Content.Models.BbmodelLoader;

namespace VoxelEngine.Content.Models;

/// <summary>Bakes Blockbench rest transforms once, keeping bounds and draw geometry in the same joint frame.</summary>
internal static class BbmodelGeometry
{
    internal readonly record struct Face(Vector3[] Positions, Vector2[] Uvs, int Side = -1);

    internal static Matrix4x4 Rotation(JsonElement node, string path, ref Vector3 origin)
    {
        if (!node.TryGetProperty("rotation", out var rotation)) return Matrix4x4.Identity;
        var context = $"rotation of '{NameOf(node)}'";
        Vector3 degrees;
        if (rotation.ValueKind == JsonValueKind.Object)
        {
            var angle = Num(Req(rotation, "angle", path, context), path, context);
            if (angle == 0) return Matrix4x4.Identity;
            if (rotation.TryGetProperty("origin", out var pivot))
                origin = ReadVec3(pivot, path, context) / UnitsPerBlock;
            degrees = angle * (Req(rotation, "axis", path, context).GetString() switch
            {
                "x" => Vector3.UnitX,
                "y" => Vector3.UnitY,
                "z" => Vector3.UnitZ,
                _ => throw new InvalidOperationException($"Model '{path}' has an invalid axis for {context}."),
            });
        }
        else degrees = ReadVec3(rotation, path, context);
        return Matrix4x4.CreateFromQuaternion(AnimationClip.RotationFromDegrees(degrees));
    }

    /// <summary>Whether <paramref name="el"/> is a locator: a named point, no geometry.</summary>
    internal static bool IsLocator(JsonElement el) =>
        el.TryGetProperty("type", out var kind) && kind.GetString() == "locator";

    /// <summary>Where the locator <paramref name="el"/> sits in model space (blocks), inside a group whose rest
    /// transform is <paramref name="group"/>.</summary>
    internal static Vector3 LocatorPoint(JsonElement el, string path, Matrix4x4 group)
    {
        var name = NameOf(el);
        return Vector3.Transform(ReadVec3(Req(el, "position", path, name), path, name) / UnitsPerBlock, group);
    }

    internal static BbmodelCube Read(JsonElement el, string path, BbmodelData data, Matrix4x4 group, Vector3 pivot)
    {
        var name = NameOf(el);
        var origin = el.TryGetProperty("origin", out var o) ? ReadVec3(o, path, name) / UnitsPerBlock : Vector3.Zero;
        var turn = Rotation(el, path, ref origin);
        var local = turn * Matrix4x4.CreateTranslation(origin) * group * Matrix4x4.CreateTranslation(-pivot);
        var type = el.TryGetProperty("type", out var kind) ? kind.GetString() : "cube";
        if (type == "mesh")
            return ReadMesh(el, path, name, local, new Vector2(data.ResolutionWidth, data.ResolutionHeight));
        if (type != "cube")
            throw new InvalidOperationException($"Model '{path}' element '{name}' has unsupported type '{type}'.");

        var grow = el.TryGetProperty("inflate", out var inflate) ? Num(inflate, path, name) / UnitsPerBlock : 0;
        var min = ReadVec3(Req(el, "from", path, name), path, name) / UnitsPerBlock - new Vector3(grow);
        var max = ReadVec3(Req(el, "to", path, name), path, name) / UnitsPerBlock + new Vector3(grow);
        var faces = ReadFaces(el, path, name, data.ResolutionWidth, data.ResolutionHeight);
        if (turn.IsIdentity && group.IsIdentity)
            return new BbmodelCube { Min = min - pivot, Max = max - pivot, Faces = faces };

        // Cubes store absolute corners, while mesh vertices are already relative to origin.
        var result = Empty();
        var polygons = new List<Face>();
        for (var side = 0; side < 6; side++)
        {
            var points = new Vector3[4];
            for (var i = 0; i < 4; i++)
            {
                var corner = min + Chunk.CubeFaces[side].face[i] * (max - min);
                points[i] = Vector3.Transform(corner - origin, local);
                Include(result, points[i]);
            }
            if (faces[side] is not { } rect) continue;
            var uv = new Vector2[4];
            rect.CornersTo(uv);
            polygons.Add(new Face(points, uv, side));
        }
        result.Polygons = polygons.ToArray();
        return result;
    }

    private static BbmodelCube Empty() => new() { Min = new(float.PositiveInfinity), Max = new(float.NegativeInfinity) };

    private static void Include(BbmodelCube bounds, Vector3 point)
    {
        bounds.Min = Vector3.Min(bounds.Min, point);
        bounds.Max = Vector3.Max(bounds.Max, point);
    }

    private static BbmodelCube ReadMesh(JsonElement mesh, string path, string name, Matrix4x4 local, Vector2 resolution)
    {
        var vertices = Req(mesh, "vertices", path, name);
        var faces = Req(mesh, "faces", path, name);
        if (vertices.ValueKind != JsonValueKind.Object || faces.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException($"Model '{path}' mesh '{name}' needs vertex and face maps.");
        var points = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        foreach (var vertex in vertices.EnumerateObject())
            points.Add(vertex.Name, Vector3.Transform(ReadVec3(vertex.Value, path, name) / UnitsPerBlock, local));

        var result = Empty();
        var polygons = new List<Face>();
        foreach (var property in faces.EnumerateObject())
        {
            var face = property.Value;
            var context = $"mesh '{name}' face '{property.Name}'";
            var ids = Req(face, "vertices", path, context);
            if (face.TryGetProperty("texture", out var tex) && tex.ValueKind == JsonValueKind.Null ||
                face.TryGetProperty("enabled", out var enabled) && !enabled.GetBoolean()) continue;
            if (ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() is < 2 or > 4)
                throw new InvalidOperationException($"Model '{path}' {context} needs a triangle or quad.");
            if (ids.GetArrayLength() == 2) continue; // Blockbench also serializes loose edges.
            var uv = Req(face, "uv", path, context);
            var p = new Vector3[ids.GetArrayLength()];
            var t = new Vector2[p.Length];
            for (var i = 0; i < p.Length; i++)
            {
                if (ids[i].ValueKind != JsonValueKind.String || !points.TryGetValue(ids[i].GetString()!, out p[i]))
                    throw new InvalidOperationException($"Model '{path}' {context} references unknown vertex '{ids[i]}'.");
                var pair = Req(uv, ids[i].GetString()!, path, context);
                if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() != 2)
                    throw new InvalidOperationException($"Model '{path}' {context} needs two UV coordinates per vertex.");
                t[i] = new Vector2(Num(pair[0], path, context), Num(pair[1], path, context)) / resolution;
                Include(result, p[i]);
            }
            if (p.Length == 4) SortQuad(p, t);
            for (var i = 2; i < p.Length; i++)
                if (Vector3.Cross(p[i - 1] - p[0], p[i] - p[0]).LengthSquared() == 0)
                    throw new InvalidOperationException($"Model '{path}' {context} is degenerate.");
            polygons.Add(new Face(p, t));
        }
        if (polygons.Count == 0)
            throw new InvalidOperationException($"Model '{path}' mesh '{name}' has no drawable faces.");
        result.Polygons = polygons.ToArray();
        return result;
    }

    // Blockbench MeshFace.getSortedVertices chooses the diagonal that separates the other two points.
    private static void SortQuad(Vector3[] p, Vector2[] t)
    {
        bool Opposite(int a, int b, int c)
        {
            var edge = p[b] - p[a];
            return Vector3.Dot(Vector3.Cross(edge, p[c] - p[a]), Vector3.Cross(edge, p[3] - p[a])) < 0;
        }

        if (Opposite(1, 2, 0))
        {
            (p[0], p[1], p[2]) = (p[2], p[0], p[1]);
            (t[0], t[1], t[2]) = (t[2], t[0], t[1]);
        }
        else if (Opposite(0, 1, 2))
        {
            (p[1], p[2]) = (p[2], p[1]);
            (t[1], t[2]) = (t[2], t[1]);
        }
    }
}
