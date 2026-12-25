using System;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>The faces a spitter bloom grows from: a model stands along the face's normal, a cell offers only a face with a
/// block behind it, and a root holds only while that block stands.</summary>
public sealed class GardenFacesTests
{
    public GardenFacesTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    [Fact]
    public void EveryFaceTurnsAModelsUpToItsNormalAndRootsItOnThatSideOfTheCell()
    {
        var cell = new Vector3(4.3f, 7.8f, 2.1f);
        var middle = new Vector3(4.5f, 7.5f, 2.5f);
        foreach (var face in Enum.GetValues<GardenFace>())
        {
            var normal = GardenFaces.Normal(face);
            Assert.True(Vector3.Distance(normal, Vector3.TransformNormal(Vector3.UnitY, GardenFaces.Turn(face))) < 1e-4f,
                $"{face} does not turn up to its normal");
            Assert.True(Vector3.Distance(middle, GardenFaces.AnchorIn(cell, face) + normal * 0.5f) < 1e-4f);
            Assert.Equal(face, GardenFaces.FromNumber((int)face));
        }
        Assert.Equal(GardenFace.Floor, GardenFaces.FromNumber(-1));
        Assert.Equal(GardenFace.Floor, GardenFaces.FromNumber(99));
    }

    [Fact]
    public void ACellOffersOnlyAFaceWithABlockBehindItAndTheRootHoldsWhileItStands()
    {
        var chunks = MobTestWorld.Floor(Stone);
        var chunk = chunks.Chunks[Vector3.Zero];
        var point = new Vector3(8.5f, 6.5f, 8.5f);
        Assert.Null(GardenFaces.FindIn(chunks, point));

        foreach (var face in Enum.GetValues<GardenFace>())
        {
            var (x, y, z) = (point - GardenFaces.Normal(face)).BlockCell();
            chunk.SetBlockRaw(x, y, z, Stone, 0);
            Assert.Equal(face, GardenFaces.FindIn(chunks, point));
            var anchor = GardenFaces.AnchorIn(point, face);
            Assert.True(GardenFaces.Holds(chunks, anchor, face));
            chunk.SetBlockRaw(x, y, z, 0, 0);
            Assert.False(GardenFaces.Holds(chunks, anchor, face));
        }
    }
}
