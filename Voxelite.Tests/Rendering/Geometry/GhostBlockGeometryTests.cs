using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.Rendering.Geometry;

/// <summary>
/// The ghost blocks of a shown structure are one body: only its outside has faces, each once, also where it crosses
/// chunk borders, and a block that is taken out of it opens the faces behind it. A top may carry more than its own face:
/// what the blocks beside it spread onto it (<see cref="TopSpread"/>), as on the placed blocks.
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

    // The quarter of a cell's face at Middle, in half cells, facing Normal
    private readonly record struct Quarter(Vector3 Middle, Vector3 Normal);

    // The quarters the outside of the cells is made of, from the cells alone
    private static HashSet<Quarter> OutsideOf(List<TreeCell> cells)
    {
        var filled = cells.Select(c => new Vector3(c.X, c.Y, c.Z) - Corner).ToHashSet();
        var outside = new HashSet<Quarter>();
        foreach (var cell in filled)
        foreach (var normal in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ })
        {
            if (filled.Contains(cell + normal)) continue;
            var across = normal.X != 0f ? Vector3.UnitY : Vector3.UnitX;
            var along = Vector3.Abs(Vector3.Cross(normal, across));
            foreach (var u in new[] { -0.5f, 0.5f })
            foreach (var v in new[] { -0.5f, 0.5f })
                outside.Add(new Quarter(cell * 2f + Vector3.One + normal + across * u + along * v, normal));
        }
        return outside;
    }

    // Builds the cells and cuts their faces, two triangles to a rectangle, into quarters
    private static List<Quarter> FacesOf(List<TreeCell> cells)
    {
        var (vertices, indices) = GhostBlockGeometry.Build(cells, Corner, WorldgenColumnSource.Instance);
        var faces = new List<Quarter>();
        for (var i = 0; i < indices.Count; i += 6)
        {
            var corners = Enumerable.Range(i, 6).Select(n => vertices[(int)indices[n]].Position * 2f).ToList();
            var normal = Vector3.Normalize(Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]));
            var min = corners.Aggregate(Vector3.Min);
            var size = corners.Aggregate(Vector3.Max) - min;
            for (var x = 0; x < Math.Max(size.X, 1f); x++)
            for (var y = 0; y < Math.Max(size.Y, 1f); y++)
            for (var z = 0; z < Math.Max(size.Z, 1f); z++)
                faces.Add(new Quarter(min + new Vector3(x, y, z) + (Vector3.One - Vector3.Abs(normal)) * 0.5f, normal));
        }
        return faces;
    }

    private static void AssertOnlyTheOutside(List<TreeCell> cells)
    {
        var faces = FacesOf(cells);
        Assert.Equal(OutsideOf(cells), faces.ToHashSet());
        var others = faces.Where(face => face.Normal != Vector3.UnitY).ToList();
        Assert.Equal(others.Count, others.Distinct().Count());
    }

    [Fact]
    public void OnlyTheOutsideOfTheGhostHasFaces()
    {
        var patterns = BlockType.ById.Select(type => type?.Multiblock).OfType<MultiblockPattern>().ToList();
        Assert.NotEmpty(patterns);
        foreach (var pattern in patterns.Where(p => p.Steps().All(o => p.CellAt(o.Right, o.Up, o.Back).IsPart)))
        {
            var cells = CellsOf(pattern);
            AssertOnlyTheOutside(cells);
            cells.RemoveAt(0);
            AssertOnlyTheOutside(cells);
        }
    }
}
