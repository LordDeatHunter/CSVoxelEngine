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

    private static List<TreeCell> CellsOf(MultiblockPattern pattern) => pattern.Offsets()
        .Select(o => new TreeCell((int)Corner.X + o.Right, (int)Corner.Y + o.Up, (int)Corner.Z + o.Back,
            pattern.CellAt(o.Right, o.Up, o.Back).Id, 0)).ToList();

    // Builds the cells and measures their faces, all of which must lie on the build
    private static float AreaOf(List<TreeCell> cells, int size)
    {
        var (vertices, indices) = GhostBlockGeometry.Build(cells, Corner, WorldgenColumnSource.Instance);
        Assert.All(vertices, v => Assert.True(
            Vector3.Clamp(v.Position, new Vector3(-0.001f), new Vector3(size + 0.001f)) == v.Position, $"{v.Position}"));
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
        var patterns = BlockType.ById.Select(MultiblockPattern.Of).OfType<MultiblockPattern>().ToList();
        Assert.NotEmpty(patterns);
        foreach (var pattern in patterns)
        {
            var cells = CellsOf(pattern);
            Assert.Equal(6f * pattern.Size * pattern.Size, AreaOf(cells, pattern.Size), 2);
            // A corner block hides as many faces as it shows
            cells.RemoveAt(0);
            Assert.Equal(6f * pattern.Size * pattern.Size, AreaOf(cells, pattern.Size), 2);
        }
    }
}
