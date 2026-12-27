using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The construction pieces (slabs and the other partial building blocks) asserted through the
/// baked tables: a block the body collides with by its boxes is drawn exactly as far as those
/// boxes reach, on every facing it can take, so what the player stands on is what they see, and a
/// floor slab is stood on at its top rather than walling its cell off.
/// </summary>
public sealed class BuildingBlockTests
{
    public BuildingBlockTests() => TestContent.EnsureLoaded();

    private static (Vector3 Min, Vector3 Max) Bounds(BakedModel model)
    {
        var positions = model.Quads.SelectMany(q => q.Positions).ToArray();
        return (positions.Aggregate(Vector3.Min), positions.Aggregate(Vector3.Max));
    }

    private static (Vector3 Min, Vector3 Max) Bounds(BlockHitbox[] boxes) =>
        (boxes.Select(b => b.Min).Aggregate(Vector3.Min), boxes.Select(b => b.Max).Aggregate(Vector3.Max));

    /// <summary>The block's models that have a hitbox set: its facing and open shapes. A station's upgrade looks come after
    /// them (the hitbox set repeats for every upgrade combination) and draw extras on the bench, so they are not compared.</summary>
    private static BakedModel[] Shapes(BlockType type, int hitboxSets)
    {
        var models = type.RotatedModels ?? [type.BakedModel!];
        Assert.True(models.Length >= hitboxSets && models.Length % hitboxSets == 0,
            $"{type.Name}: {models.Length} models for {hitboxSets} hitbox sets");
        return models[..hitboxSets];
    }

    // A garden statue's boxes hold the figure the statue pass draws, not the block's own model
    private static bool IsStatue(BlockType type) => GardenPalette.IsStatue(type.Id) || type.Id == GardenPalette.StatueUpper;

    // A water wheel is drawn whole by its hub, over cells whose boxes are cut per cell (WheelShape)
    private static bool IsDrawnPastItsCell(BlockType type) => type.WheelRimId != 0;

    [Fact]
    public void EveryShapeCollidingModelIsDrawnExactlyToItsBoxes()
    {
        var checkedAny = false;
        foreach (var type in BlockType.Types.Values)
        {
            if (!type.CollidesByHitbox || type.Renderer != BlockRenderer.Model || IsStatue(type) || IsDrawnPastItsCell(type)) continue;
            checkedAny = true;
            var boxes = type.RotatedHitboxes ?? [type.Hitboxes];
            var models = Shapes(type, boxes.Length);
            for (var facing = 0; facing < models.Length; facing++)
            {
                var (drawnMin, drawnMax) = Bounds(models[facing]);
                var (boxMin, boxMax) = Bounds(boxes[facing]);
                // Decoration may rise above the boxes (a flower on a lily pad's walkable leaf), never beside or under them
                var matches = Vector3.Distance(drawnMin, boxMin) < 1e-4f
                              && Vector3.Distance(new Vector3(drawnMax.X, 0f, drawnMax.Z), new Vector3(boxMax.X, 0f, boxMax.Z)) < 1e-4f
                              && drawnMax.Y >= boxMax.Y - 1e-4f;
                Assert.True(matches,
                    $"{type.Name} facing {facing}: drawn {drawnMin}..{drawnMax}, collides with {boxMin}..{boxMax}");
            }
        }
        Assert.True(checkedAny);
    }

    /// <summary>A quad wholly above every box it overlaps in plan, i.e. decoration standing on the block's floor.</summary>
    private static bool AboveFloor(BakedQuad quad, BlockHitbox[] boxes) =>
        quad.Positions.All(p => p.Y >= boxes.Max(b => b.Max.Y) - 1e-4f
                                && boxes.Any(b => p.X >= b.Min.X - 1e-4f && p.X <= b.Max.X + 1e-4f && p.Z >= b.Min.Z - 1e-4f && p.Z <= b.Max.Z + 1e-4f));

    private static bool Inside(BakedQuad quad, BlockHitbox box) =>
        quad.Positions.All(p => p.X >= box.Min.X - 1e-4f && p.Y >= box.Min.Y - 1e-4f && p.Z >= box.Min.Z - 1e-4f
                                && p.X <= box.Max.X + 1e-4f && p.Y <= box.Max.Y + 1e-4f && p.Z <= box.Max.Z + 1e-4f);

    [Fact]
    public void EveryShapeCollidingModelsBoxesHugItsParts()
    {
        // Beyond the overall bounds: every drawn quad lies inside one of the boxes (nothing drawn sticks out of what
        // the raycast, the outline and the body hit), and every box is filled to its edges by the quads inside it (no
        // box reaches into air the model leaves empty), on every facing
        foreach (var type in BlockType.Types.Values)
        {
            if (!type.CollidesByHitbox || type.Renderer != BlockRenderer.Model || IsStatue(type) || IsDrawnPastItsCell(type)) continue;
            var boxes = type.RotatedHitboxes ?? [type.Hitboxes];
            var models = Shapes(type, boxes.Length);
            for (var facing = 0; facing < models.Length; facing++)
            {
                foreach (var quad in models[facing].Quads)
                    Assert.True(boxes[facing].Any(box => Inside(quad, box)) || AboveFloor(quad, boxes[facing]),
                        $"{type.Name} facing {facing}: a quad at {quad.Positions[0]} lies outside every box");
                foreach (var box in boxes[facing])
                {
                    var inside = models[facing].Quads.Where(q => Inside(q, box)).ToArray();
                    Assert.True(inside.Length > 0, $"{type.Name} facing {facing}: box {box.Min}..{box.Max} holds nothing drawn");
                    var positions = inside.SelectMany(q => q.Positions).ToArray();
                    var (min, max) = (positions.Aggregate(Vector3.Min), positions.Aggregate(Vector3.Max));
                    Assert.True(Vector3.Distance(min, box.Min) < 1e-4f && Vector3.Distance(max, box.Max) < 1e-4f,
                        $"{type.Name} facing {facing}: box {box.Min}..{box.Max} reaches past its parts {min}..{max}");
                }
            }
        }
    }

    [Fact]
    public void AFloorSlabIsStoodOnAtItsTopNotWalledOff()
    {
        // Every block whose one box is a floor-standing slab spanning its cell (a slab, a mold)
        var slabs = BlockType.Types.Values
            .Where(t => t.Renderer == BlockRenderer.Model && t.CollidesByHitbox && t.Hitboxes.Length == 1
                        && t.Hitboxes[0].Min == Vector3.Zero && t.Hitboxes[0].Max is { X: 1f, Z: 1f, Y: < 1f })
            .ToArray();
        Assert.NotEmpty(slabs);

        foreach (var slab in slabs)
        {
            var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
            var origin = center.Position * Chunk.Size;
            center.SetBlockRaw(8, 4, 8, slab.Id, 0);
            var top = origin.Y + 4 + slab.Hitboxes[0].Max.Y;
            var column = new Vector3(origin.X + 8.5f, 0f, origin.Z + 8.5f);

            // Standing on the slab's top is clear, sinking into it is not
            Assert.False(BodyCollision.BodyCollides(column + new Vector3(0f, top + 0.01f + Camera.EyeHeight, 0f), manager),
                $"a body standing on {slab.Name} collides with it");
            Assert.True(BodyCollision.BodyCollides(column + new Vector3(0f, top - 0.1f + Camera.EyeHeight, 0f), manager),
                $"a body sunk into {slab.Name} does not collide with it");
        }
    }
}
