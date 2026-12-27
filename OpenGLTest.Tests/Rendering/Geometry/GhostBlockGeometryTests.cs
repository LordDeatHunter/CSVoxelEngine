using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.Rendering.Geometry;

/// <summary>
/// The ghost blocks of a shown structure are one body: only its outside has faces, each once, also where it crosses
/// chunk borders, and a block that is taken out of it opens the faces behind it.
/// </summary>
public sealed class GhostBlockGeometryTests
{
    public GhostBlockGeometryTests() => TestContent.EnsureLoaded();

    // Over the corner of eight chunks
    private static readonly Vector3 Corner = new(-1f, 15f, -1f);

    private static List<TreeCell> CellsOf(MultiblockPattern pattern) => pattern.Steps()
        .Where(o => pattern.CellAt(o.Right, o.Up, o.Back).IsPart)
        .Select(o => new TreeCell((int)Corner.X + o.Right, (int)Corner.Y + o.Up, (int)Corner.Z + o.Back,
            pattern.CellAt(o.Right, o.Up, o.Back).Id, 0)).ToList();

    // Builds the cells and measures their faces, all of which must lie on the build
    private static float AreaOf(List<TreeCell> cells, Vector3 extent)
    {
        var (vertices, indices) = GhostBlockGeometry.Build(cells, Corner, WorldgenColumnSource.Instance);
        Assert.All(vertices, v => Assert.True(
            Vector3.Clamp(v.Position, new Vector3(-0.001f), extent + new Vector3(0.001f)) == v.Position, $"{v.Position}"));
        var area = 0f;
        for (var i = 0; i < indices.Count; i += 3)
        {
            var a = vertices[(int)indices[i]].Position;
            area += Vector3.Cross(vertices[(int)indices[i + 1]].Position - a, vertices[(int)indices[i + 2]].Position - a).Length() * 0.5f;
        }
        return area;
    }

    [Fact]
    public void OnlyTheOutsideOfTheGhostHasFaces()
    {
        var patterns = BlockType.ById.Select(type => type?.Multiblock).OfType<MultiblockPattern>().ToList();
        Assert.NotEmpty(patterns);
        // A whole box: its area is its three pairs of sides
        foreach (var pattern in patterns.Where(p => p.Steps().All(o => p.CellAt(o.Right, o.Up, o.Back).IsPart)))
        {
            var size = pattern.Size;
            var area = 2f * (size.X * size.Y + size.Y * size.Z + size.Z * size.X);
            var cells = CellsOf(pattern);
            Assert.Equal(area, AreaOf(cells, size.Extent), 2);
            // A corner block hides as many faces as it shows
            cells.RemoveAt(0);
            Assert.Equal(area, AreaOf(cells, size.Extent), 2);
        }
    }
}
