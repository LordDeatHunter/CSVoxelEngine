using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using Xunit;

namespace VoxelEngine.Tests.Graphics;

/// <summary>
/// The standalone cube copies of a block (debris chips, the color chip): a unit cube that wears one tile per face over
/// the whole face, in chunk winding, shaded per face like the chunk mesh but never occluded, swayed or lit per vertex.
/// </summary>
public sealed class BlockCubeEmitterTests
{
    private static readonly ushort[] Tiles = [10, 11, 12, 13, 14, 15];

    private static (List<Vertex> Verts, List<ushort> Indices) Emit(Vector3 origin)
    {
        var verts = new List<Vertex>();
        var indices = new List<ushort>();
        ushort offset = 0;
        BlockCubeEmitter.EmitCube(verts, indices, ref offset, origin, Tiles);
        return (verts, indices);
    }

    [Fact]
    public void ACubeEmitsSixQuadsWithChunkWinding()
    {
        var (verts, indices) = Emit(Vector3.Zero);
        Assert.Equal(6 * 4, verts.Count);
        for (var q = 0; q < 6; q++)
        {
            var b = (ushort)(q * 4);
            Assert.Equal(new ushort[] { b, (ushort)(b + 1), (ushort)(b + 2), b, (ushort)(b + 2), (ushort)(b + 3) },
                indices.GetRange(q * 6, 6));
        }
    }

    [Fact]
    public void EachFaceWearsItsOwnWholeTile()
    {
        var (verts, _) = Emit(Vector3.Zero);
        for (var face = 0; face < 6; face++)
        {
            var quad = verts.GetRange(face * 4, 4);
            Assert.All(quad, v => Assert.Equal(Tiles[face], v.Layer));
            Assert.All(quad, v => Assert.Equal(face, v.Normal & 7));
            Assert.Equal(0f, quad.Min(v => v.Uv.X), 5);
            Assert.Equal(1f, quad.Max(v => v.Uv.X), 5);
            Assert.Equal(0f, quad.Min(v => v.Uv.Y), 5);
            Assert.Equal(1f, quad.Max(v => v.Uv.Y), 5);
        }
    }

    [Fact]
    public void TheCubeSpansOneCellFromItsOrigin()
    {
        var origin = new Vector3(-0.5f, 3f, 7f);
        var (verts, _) = Emit(origin);
        Assert.Equal(origin, verts.Aggregate(new Vector3(float.MaxValue), (m, v) => Vector3.Min(m, v.Position)));
        Assert.Equal(origin + Vector3.One, verts.Aggregate(new Vector3(float.MinValue), (m, v) => Vector3.Max(m, v.Position)));
    }

    [Fact]
    public void FacesAreShadedByDirectionButNeverOccludedSwayedOrLit()
    {
        var (verts, _) = Emit(Vector3.Zero);
        byte Shade(Vertex v) => (byte)(v.PackedColor & 0xFFu);
        foreach (var v in verts)
        {
            Assert.Equal(255, v.Sun);
            Assert.Equal(0, v.Block);
            Assert.False(v.IsSwaying);
            Assert.Equal(Shade(v), (byte)((v.PackedColor >> 8) & 0xFFu));
            Assert.Equal(Shade(v), (byte)((v.PackedColor >> 16) & 0xFFu));
        }

        // Each face is one flat shade, and the top reads brighter than a side
        for (var face = 0; face < 6; face++)
            Assert.Single(verts.GetRange(face * 4, 4).Select(Shade).Distinct());
        Assert.True(Shade(verts[4 * 4]) > Shade(verts[0]));
    }

    [Fact]
    public void ASecondCubeContinuesTheIndexRun()
    {
        var verts = new List<Vertex>();
        var indices = new List<ushort>();
        ushort offset = 0;
        BlockCubeEmitter.EmitCube(verts, indices, ref offset, Vector3.Zero, Tiles);
        BlockCubeEmitter.EmitCube(verts, indices, ref offset, Vector3.One, Tiles);
        Assert.Equal((ushort)24, indices[36]);
        Assert.Equal(verts[0].Position + Vector3.One, verts[24].Position);
    }

    /// <summary>A model copy keeps the model's own tiles, and a <c>shade: false</c> quad (a crossed plant) stays at
    /// full brightness as the chunk mesh draws it.</summary>
    [Fact]
    public void AModelCopyKeepsItsTilesAndUnshadedQuadsStayBright()
    {
        TestContent.EnsureLoaded();
        var plant = ContentRegistry.RequireBlock("tall_grass").BakedModel!;
        var verts = new List<Vertex>();
        var indices = new List<ushort>();
        ushort offset = 0;
        BlockCubeEmitter.EmitModel(verts, indices, ref offset, plant, Vector3.Zero, tinted: false);
        Assert.Equal(plant.Quads.Length * 4, verts.Count);
        for (var q = 0; q < plant.Quads.Length; q++)
        {
            var quad = plant.Quads[q];
            Assert.All(verts.GetRange(q * 4, 4), v => Assert.Equal(quad.Tile, v.Layer));
            if (!quad.Shade)
                Assert.All(verts.GetRange(q * 4, 4), v => Assert.Equal(255, (byte)(v.PackedColor & 0xFFu)));
        }
    }
}
