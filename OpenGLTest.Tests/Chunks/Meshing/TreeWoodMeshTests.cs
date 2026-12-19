using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Shapes;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// The thin tree-wood mesh's wall merge: a full-width tube's walls continue the node's side faces in their planes, so
/// a straight limb draws one quad per side, covering exactly the area the separate node and tube walls did; and the
/// merge's light gate, <see cref="FaceLight.IsLinear"/>, holds exactly when the face's light is linear over its plane.
/// </summary>
public sealed class TreeWoodMeshTests
{
    public TreeWoodMeshTests() => TestContent.EnsureLoaded();

    private const int Thickness = 5;

    [Fact]
    public void AStraightLimbDrawsOneQuadPerSide()
    {
        var quads = MiddleCellSideQuads(bent: false);
        for (var face = 0; face < 4; face++)
        {
            var onFace = quads.FindAll(q => q.Face == face);
            var quad = Assert.Single(onFace);
            Assert.Equal(8f, quad.Min.Y);
            Assert.Equal(9f, quad.Max.Y);
        }
    }

    [Fact]
    public void TheMergedWallsCoverTheSameAreaAsTheBoxes()
    {
        // A limb that comes up from below and leaves sideways: the node, a full-width tube down and one along +X
        var width = TreeWoodShape.HalfWidth(Thickness) * 2;
        var tubeLength = 0.5f - width / 2;
        var quads = MiddleCellSideQuads(bent: true);
        for (var face = 0; face < 4; face++)
        {
            var area = 0f;
            foreach (var q in quads)
                if (q.Face == face) area += Area(q);
            // Every side shows the node's wall and the down tube's; a Z side also shows the +X tube's, while the +X
            // tube's mouth replaces the node's +X face and the -X side sees only the node and the down tube
            var expected = face switch
            {
                0 or 1 => width * width + width * tubeLength + width * tubeLength,
                3 => width * tubeLength,
                _ => width * width + width * tubeLength,
            };
            Assert.Equal(expected, area, 4);
        }
    }

    [Fact]
    public void ALightIsLinearExactlyWhenItsCornerDiagonalsBalance()
    {
        var random = new Random(7);
        for (var trial = 0; trial < 400; trial++)
        {
            var face = random.Next(6);
            var corners = new int[4];
            var tint = random.Next(4) == 0 ? 1 : 0;
            for (var j = 0; j < 4; j++)
            {
                // Few levels, so balanced diagonals come up often
                corners[j] = 4 * random.Next(3) | 4 * random.Next(2) << 6;
                if (j == 3) corners[j] |= tint << 12;
            }
            if (random.Next(3) == 0) corners[1] = corners[2] = corners[3] = corners[0];
            var light = FaceLight.FromCorners(face, corners[0], corners[1], corners[2], corners[3]);

            var f00 = SampleAt(light, face, 0, 0);
            var f11 = SampleAt(light, face, 1, 1);
            var f10 = SampleAt(light, face, 1, 0);
            var f01 = SampleAt(light, face, 0, 1);
            var balanced = MathF.Abs(f00.Sun + f11.Sun - f10.Sun - f01.Sun) < 1e-5f &&
                           MathF.Abs(f00.Block + f11.Block - f10.Block - f01.Block) < 1e-5f;
            var oneTint = (corners[0] >> 12) == (corners[3] >> 12);
            Assert.Equal(balanced && oneTint, light.IsLinear());
        }
    }

    private readonly record struct Quad(int Face, Vector3 Min, Vector3 Max);

    private static float Area(Quad q)
    {
        var size = q.Max - q.Min;
        return q.Face < 2 ? size.X * size.Y : size.Z * size.Y;
    }

    private static (float Sun, float Block) SampleAt(FaceLight light, int face, int a, int b)
    {
        var local = face switch
        {
            0 or 1 => new Vector3(a, b, 0.5f),
            2 or 3 => new Vector3(0.5f, b, a),
            _ => new Vector3(a, 0.5f, b),
        };
        light.Sample(local, out var sun, out var block);
        return (sun, block);
    }

    // Three thin oak cells stacked at (8, 7..9, 8) high above the terrain, so the light is uniform; bent, the top cell
    // moves to (9, 8, 8) beside the middle one. Returns the middle cell's side quads (faces 0-3) of the camera range.
    private static List<Quad> MiddleCellSideQuads(bool bent)
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        var log = ContentRegistry.RequireBlock("oak_log").Id;
        center.SetBlockRaw(8, 7, 8, log, WoodState.Encode(Thickness, WoodState.ParentRoot, false));
        center.SetBlockRaw(8, 8, 8, log, WoodState.Encode(Thickness, TreeDirections.Down, false));
        if (bent)
            center.SetBlockRaw(9, 8, 8, log, WoodState.Encode(Thickness, 2 /* -X */, false));
        else
            center.SetBlockRaw(8, 9, 8, log, WoodState.Encode(Thickness, TreeDirections.Down, false));

        var mesh = center.GenerateMeshData(manager);
        Assert.NotNull(mesh);
        var quads = new List<Quad>();
        var camera = mesh.Indices.Count - mesh.CasterIndexCount;
        for (var i = 0; i + 5 < camera; i += 6)
        {
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            foreach (var k in new[] { 0, 1, 2, 5 })
            {
                var p = mesh.Vertices[(int)mesh.Indices[i + k]].Position;
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            var face = mesh.Vertices[(int)mesh.Indices[i]].Normal & 7;
            if (face > 3) continue;
            // Inside the middle cell's box
            if (min.X < 8f || max.X > 9f || min.Y < 8f || max.Y > 9f || min.Z < 8f || max.Z > 9f) continue;
            quads.Add(new Quad(face, min, max));
        }
        return quads;
    }
}
