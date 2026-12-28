using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Models;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Graphics;

/// <summary>
/// The standalone shape every icon, drop, held item and look-at label draws (<see cref="BlockCubeCache.WholeModel"/>):
/// a block that fills several cells is shown whole, fitted to one cell, and a shape spun in place turns about the
/// middle of what is drawn.
/// </summary>
public sealed class WholeModelTests
{
    public WholeModelTests() => TestContent.EnsureLoaded();

    [Fact]
    public void MachineAndStationFacesKeepTheBlockTextureScale()
    {
        var stations = Baked().Where(t => t.Power != null || t.Multiblock != null || t.IsBellows ||
            t.HandStation != null || t.WorkStation != null || t.Tanning != null || t.IsFaucet ||
            t.SpellBuilder || t.SideHalfId != 0);
        Assert.NotEmpty(stations);
        foreach (var station in stations)
        foreach (var quad in BlockCubeCache.WholeModel(station).Quads)
        {
            // Both spaces measure one block as one unit. Compare actual lengths so a rotated
            // sail, a small square dial and a wall spanning several tiles obey the same rule.
            for (var i = 0; i < quad.Positions.Length; i++)
            {
                var next = (i + 1) % quad.Positions.Length;
                var length = Vector3.Distance(quad.Positions[i], quad.Positions[next]);
                var span = Vector2.Distance(quad.Uvs[i], quad.Uvs[next]);
                Assert.True(System.MathF.Abs(length - span) < 1e-5f,
                    $"{station.Name} at {quad.Positions[i]} maps {length} blocks onto {span} tiles");
            }
        }
    }

    [Fact]
    public void OnlyANamedPartLeavesTheHousingAndOversizedRotorsFitTheirIcons()
    {
        var model = ModelBaker.Bake(new BlockModel("test rotor", new Dictionary<string, string>(),
        [
            new ModelDefinition.ElementDefinition
            {
                From = [0, 0, 0], To = [16, 16, 0],
                Faces = new() { ["north"] = new() { Texture = "oak_planks" } },
            },
            new ModelDefinition.ElementDefinition
            {
                From = [6, -24, 8], To = [10, 40, 9], Part = "rotor",
                Faces = new() { ["south"] = new() { Texture = "oak_planks" } },
            },
        ])
        {
            Parts = new Dictionary<string, ModelDefinition.PartDefinition> { ["rotor"] = new() },
        });
        // Both windings of the flat housing stay in the chunk. The rotor keeps its full span in world space.
        Assert.All(model.Quads.Where(q => q.Positions[0].Z == 0), q => Assert.Equal(-1, q.Part));
        var rotor = Assert.Single(model.Quads, q => q.Part >= 0);
        Assert.Equal("rotor", model.Parts[rotor.Part].Name);
        var span = rotor.Positions.Max(p => p.Y) - rotor.Positions.Min(p => p.Y);
        Assert.True(span > 1f);
        Assert.Equal(1f, span * BlockCubeCache.PowerDisplayScale(model.Quads), 5);
    }

    private static (Vector3 Min, Vector3 Max) Bounds(IReadOnlyList<BakedQuad> quads) =>
        (quads.SelectMany(q => q.Positions).Aggregate(Vector3.Min), quads.SelectMany(q => q.Positions).Aggregate(Vector3.Max));

    private static IEnumerable<BlockType> Baked() => BlockType.Types.Values.Where(t => t.BakedModel is { Quads.Length: > 0 });

    [Fact]
    public void NoBlockModelBakesTwoQuadsInOnePlaceFacingTheSameWay()
    {
        foreach (var type in Baked())
        {
            var seen = new HashSet<string>();
            foreach (var quad in type.BakedModel!.Quads)
            {
                var corners = quad.Positions.Select(p => $"{p.X:F4},{p.Y:F4},{p.Z:F4}").Order();
                var key = $"{quad.Part}|{quad.Normal.X:F2},{quad.Normal.Y:F2},{quad.Normal.Z:F2}|{string.Join(';', corners)}";
                Assert.True(seen.Add(key), $"{type.Name} z-fights with itself at {quad.Positions[0]}");
            }
        }
    }

    [Fact]
    public void ATwoCellBlockIsDrawnWithBothHalvesAboutItsOwnMiddle()
    {
        var lowers = Baked().Where(t => t.UpperHalfId != 0).ToArray();
        Assert.NotEmpty(lowers);
        foreach (var lower in lowers)
        {
            var whole = BlockCubeCache.WholeModel(lower);
            var upper = BlockType.ById[lower.UpperHalfId]!.BakedModel!;
            Assert.Equal(lower.BakedModel!.Quads.Length + upper.Quads.Length, whole.Quads.Count);

            // Both cells are there, and the pivot is the middle of what is drawn on every axis it spins about
            var (min, max) = Bounds(whole.Quads);
            Assert.True(max.Y - min.Y > 1f, $"{lower.Name} shows one cell of two");
            Assert.Equal((min.X + max.X) * 0.5f, whole.Center.X, 4);
            Assert.Equal((min.Z + max.Z) * 0.5f, whole.Center.Z, 4);
            AssertFitsOneCell(lower, whole.Quads, whole.Size, whole.Center);
        }
    }

    [Fact]
    public void AHeldTwoCellBlockIsDrawnAtItsActualSizeBesideAHeldCube()
    {
        // The hand undoes the one-cell fit: the drawn scale of every non-multiblock is the same per world block
        var held = Baked().Where(t => t.Renderer != BlockRenderer.Multiblock).ToArray();
        Assert.Contains(held, t => t.UpperHalfId != 0);
        foreach (var type in held)
            Assert.Equal(1f, BlockCubeCache.WholeModel(type).Size * HeldItemPose.BlockSizeFactor(type), 4);
    }

    [Fact]
    public void AMultiblockIsDrawnWholeInsideOneCell()
    {
        var anchors = Baked().Where(t => t.Multiblock != null).ToArray();
        Assert.NotEmpty(anchors);
        foreach (var anchor in anchors)
        {
            var whole = BlockCubeCache.WholeModel(anchor);
            Assert.Equal(anchor.BakedModel!.Quads.Length, whole.Quads.Count);
            AssertFitsOneCell(anchor, whole.Quads, whole.Size, whole.Center);
        }
    }

    [Fact]
    public void AShapeSpunInPlaceTurnsAboutTheMiddleOfWhatIsDrawn()
    {
        foreach (var type in Baked().Where(t => t.Multiblock == null))
        {
            var whole = BlockCubeCache.WholeModel(type, visualCenter: true);
            var (min, max) = Bounds(whole.Quads);
            Assert.Equal((min.X + max.X) * 0.5f, whole.Center.X, 4);
            Assert.Equal((min.Z + max.Z) * 0.5f, whole.Center.Z, 4);
        }
    }

    private static void AssertFitsOneCell(BlockType type, IReadOnlyList<BakedQuad> quads, float size, Vector3 center)
    {
        var (min, max) = Bounds(quads);
        var low = (min - center) * size;
        var high = (max - center) * size;
        foreach (var edge in new[] { low.X, low.Y, low.Z, high.X, high.Y, high.Z })
            Assert.True(edge is >= -0.5001f and <= 0.5001f, $"{type.Name} reaches {edge} past its one-cell footprint");
    }
}
