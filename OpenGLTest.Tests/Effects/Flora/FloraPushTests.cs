using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Data;
using VoxelEngine.Effects.Flora;
using VoxelEngine.Rendering;
using Xunit;

namespace VoxelEngine.Tests.Effects.Flora;

/// <summary>How a body near a plant bends it (<see cref="FloraPush"/>): away from the body, whole, from a root that stays
/// put; and which vertices of the chunk mesh do it (<see cref="Vertex.IsRooted"/>).</summary>
public sealed class FloraPushTests
{
    private const float Radius = 0.3f, Height = 1.8f;

    public FloraPushTests() => TestContent.EnsureLoaded();

    // Where the first cell's plant stands
    private static readonly Vector3 Root = new(0.5f, 0f, 0.5f);

    // How far the tip of a one-block plant moves for a body with its feet at feet from the plant's root
    private static Vector3 Tip(Vector3 feet, float weight = 1f) => FloraPush.Offset(Root with { Y = MathF.Sqrt(weight) },
        Vector3.Zero, weight, StemCode.Encode(Vector2.Zero, 1f), [new Vector4(Root + feet, Radius)], [new Vector4(Height, 1f, 0f, 0f)]);

    private static List<Vertex> Mesh(params (int X, int Y, int Z, BlockType Block)[] cells)
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        foreach (var (x, y, z, block) in cells) center.SetBlockRaw(x, y, z, block.Id, 0);
        var mesh = center.GenerateMeshData(manager, greedy: true);
        return mesh!.Vertices.Concat(mesh.TranslucentVertices).ToList();
    }

    private static List<Vertex> Mesh(params BlockType[] bottomUp) =>
        Mesh(bottomUp.Select((block, i) => (8, 8 + i, 8, block)).ToArray());

    private static IEnumerable<BlockType> Plants => BlockType.Types.Values.Where(t => t.SwaysFromRoot);

    [Fact]
    public void APlantLeansStraightAwayFromABodyAndMoreTheCloserItIs()
    {
        for (var angle = 0f; angle < MathF.Tau; angle += 0.5f)
        {
            var side = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
            var previous = float.MaxValue;
            for (var share = 0f; share < 0.95f; share += 0.05f)
            {
                var distance = Radius + FloraPushConfig.ReachBlocks * share;
                var moved = Tip(-side * distance);
                var sideways = moved with { Y = 0f };
                Assert.True(sideways.Length() > 0f, $"no lean at {distance}");
                Assert.True(Vector3.Dot(Vector3.Normalize(sideways), side) > 0.999f, $"leans along {sideways}, not {side}");
                Assert.True(sideways.Length() < previous, $"leans no less at {distance}");
                Assert.True(moved.Y <= 0f);
                previous = sideways.Length();
            }
        }
    }

    [Fact]
    public void TheRootStaysAndNothingOutOfReachMoves()
    {
        var beside = new Vector3(0.4f, 0f, 0f);
        Assert.Equal(Vector3.Zero, Tip(beside, weight: 0f));
        Assert.True(Tip(beside, weight: 0.25f).Length() < Tip(beside).Length());

        Assert.Equal(Vector3.Zero, Tip(new Vector3(Radius + FloraPushConfig.ReachBlocks, 0f, 0f)));
        // Well over the tip, and with its head well under the root
        Assert.Equal(Vector3.Zero, Tip(beside with { Y = 1f + FloraPushConfig.GapFadeBlocks }));
        Assert.Equal(Vector3.Zero, Tip(beside with { Y = -Height - FloraPushConfig.GapFadeBlocks }));
    }

    [Fact]
    public void ABodyDeadCenterTreadsThePlantDownWithoutAFlicker()
    {
        var center = Tip(Vector3.Zero);
        Assert.Equal(Vector2.Zero, new Vector2(center.X, center.Z));
        Assert.True(center.Y < 0f);

        // Shuffling about the middle, or walking right over it, never makes the tip jump
        var previous = Tip(new Vector3(-0.5f, 0f, 1e-6f));
        for (var x = -0.5f; x <= 0.5f; x += 0.001f)
        {
            var moved = Tip(new Vector3(x, 0f, 1e-6f));
            Assert.True(float.IsFinite(moved.X + moved.Y + moved.Z));
            Assert.True(Vector3.Distance(moved, previous) < 0.01f, $"jumps by {Vector3.Distance(moved, previous)} at {x}");
            previous = moved;
        }
    }

    [Fact]
    public void BodiesOnEverySideNeverBendAPlantPastItsReach()
    {
        var rng = new Random(5);
        for (var trial = 0; trial < 2000; trial++)
        {
            var at = new Vector4[rng.Next(1, 6)];
            var bodies = new Vector4[at.Length];
            for (var i = 0; i < at.Length; i++)
            {
                at[i] = new Vector4(rng.NextSingle(), 0f, rng.NextSingle(), Radius);
                bodies[i] = new Vector4(Height, 1f, 0f, 0f);
            }

            var vertex = new Vertex(Root with { Y = StemCode.MaxHeight }, 255, 255, 255, 255, default, 0, sway: 1f,
                waterSurface: StemCode.Encode(Vector2.Zero, StemCode.MaxHeight));
            var moved = FloraPush.Offset(vertex.Position, Vector3.Zero, vertex.SwayWeight, vertex.WaterSurface, at, bodies);
            var (low, high) = FloraPush.ReachOf(vertex);
            const float slack = 1e-4f;
            Assert.True(Vector3.Clamp(moved, low, high) is var held && Vector3.Distance(held, moved) < slack, $"{moved}");
            Assert.True(new Vector2(moved.X, moved.Z).Length() <= FloraPush.MaxLeanBlocks + slack);
        }
    }

    [Fact]
    public void EveryVertexOfAPlantBendsByOneStemSoATwoCellPlantStaysWhole()
    {
        var pairs = Plants.Where(t => t.SupportBlockId != 0 && BlockType.ById[t.SupportBlockId] is { SwaysFromRoot: true })
            .Select(t => new[] { BlockType.ById[t.SupportBlockId]!, t }).ToList();
        Assert.NotEmpty(pairs);
        foreach (var pair in pairs)
        {
            var vertices = Mesh(pair);
            Assert.All(vertices, v => Assert.True(v.IsRooted, $"{pair[1].Name}: a vertex at {v.Position} does not bend"));
            Vector4[] at = [new Vector4(8.1f, 8f, 8.9f, Radius)];
            Vector4[] bodies = [new Vector4(Height, 1f, 0f, 0f)];
            // All that lie at one height move the same way, across the quads and across the two cells
            foreach (var level in vertices.GroupBy(v => v.Position.Y))
            {
                var moves = level.Select(v => FloraPush.Offset(v.Position, Vector3.Zero, v.SwayWeight, v.WaterSurface, at, bodies)).ToList();
                Assert.All(moves, m => Assert.True(Vector3.Distance(m, moves[0]) < 1e-3f, $"{pair[1].Name} tears at {level.Key}: {m} and {moves[0]}"));
            }

            Assert.Contains(vertices, v => FloraPush.Offset(v.Position, Vector3.Zero, v.SwayWeight, v.WaterSurface, at, bodies).Length() > 0.1f);
        }
    }

    [Fact]
    public void OnlyPlantsThatStandInTheGroundBend()
    {
        var stone = ContentRegistry.RequireBlock("stone");
        foreach (var block in BlockType.Types.Values.Where(t => t.Sway))
        {
            var stands = block is { SwaysFromRoot: true, SupportAbove: false };
            Assert.All(Mesh(block), v => Assert.True(v.IsRooted == stands, $"{block.Name}: bends {v.IsRooted}, stands {stands}"));
        }

        // A stalk of cells of its own kind would tear, each cell leaning by itself
        var kelp = ContentRegistry.RequireBlock("kelp");
        Assert.DoesNotContain(Mesh(kelp, kelp, kelp), v => v.IsRooted);

        // Leaves under water carry the water's surface, which is no stem
        var leaves = ContentRegistry.RequireBlock("oak_leaves");
        var wet = Mesh((8, 8, 8, leaves), (8, 9, 8, ContentRegistry.RequireBlock("water")), (8, 7, 8, stone));
        Assert.Contains(wet, v => v is { IsSwaying: true, IsSubmerged: true });
        Assert.DoesNotContain(wet, v => v.IsRooted);
    }

    [Fact]
    public void APushedPlantStaysWithinTheOverhangEveryChunkCullAllows()
    {
        Assert.All(Plants.Where(p => !p.SupportAbove), plant =>
        {
            foreach (var corner in plant.BakedModel!.Quads.SelectMany(q => q.Positions))
            {
                var past = MathF.Max(MathF.Max(-corner.X, corner.X - 1f), MathF.Max(-corner.Z, corner.Z - 1f));
                Assert.True(MathF.Max(past, 0f) + FloraPush.MaxLeanBlocks <= ReflectionCull.MeshOverhangBlocks, plant.Name);
            }
        });
    }

    [Fact]
    public void AStemCodeFindsThePlantsCellFromAnyOfItsVerticesAndKeepsItsHeight()
    {
        // Leaves reach out of the cell on every side
        for (var x = -0.45f; x <= 1.45f; x += 0.07f)
        for (var height = 0.1f; height <= StemCode.MaxHeight; height += 0.13f)
        {
            var corner = new Vector2(x, 1f - x);
            var code = StemCode.Encode(new Vector2(0.5f) - corner, height);
            var cell = new Vector2(5f, -3f);
            Assert.Equal(cell + new Vector2(0.5f), StemCode.StemOf(cell + corner, code));
            Assert.InRange(StemCode.Decode(code).Height, height - 1e-4f, height + 0.126f);
        }
    }

    [Fact]
    public void BothVertexShadersHoldTheSamePushAndTheConfiguredCount()
    {
        string[] blocks = ["world", "shadow"];
        for (var i = 0; i < blocks.Length; i++)
        {
            var source = File.ReadAllText(Path.Combine(TestContent.FindAssetsRoot(), "shaders",
                i == 0 ? "test-vertex.glsl" : "shadow-vertex.glsl")).Replace("\r\n", "\n");
            var function = Regex.Match(source, @"const int MaxFloraPushes = (\d+);.*?\n}\n", RegexOptions.Singleline);
            var call = Regex.Match(source, @"    if \(uFloraPushCount > 0.*?\n    }\n", RegexOptions.Singleline);
            Assert.True(function.Success && call.Success);
            Assert.Equal(FloraPushConfig.MaxBodies, int.Parse(function.Groups[1].Value));
            blocks[i] = function.Value + call.Value;
        }

        Assert.Equal(blocks[0], blocks[1]);
    }
}
