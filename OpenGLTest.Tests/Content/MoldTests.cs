using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Saves;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The cast-mold pipeline end to end, asserted through the baked tables rather than the JSON:
/// the fourteen slab blocks bake to non-occluding quarter-height shapes inside their declared
/// hitbox, their tops carry a rim and a sunken pocket, their only cullfaces sit on the cell
/// boundary (so the pocket walls always draw), each raw mold is shaped on the potter's table's mudball pool and never
/// made in the grid, a raw mold fires into its cooked twin on a lit campfire, and the crucible is fired from a raw one
/// shaped the same way.
/// </summary>
public sealed class MoldTests
{
    public MoldTests() => TestContent.EnsureLoaded();

    private static readonly string[] All =
    [
        "mold_pickaxe", "mold_axe", "mold_ingot", "mold_sword", "mold_ring", "mold_dagger", "mold_hammer", "mold_saw", "mold_hoe", "mold_gear", "mold_scythe",
        "fired_mold_pickaxe", "fired_mold_axe", "fired_mold_ingot", "fired_mold_sword",
        "fired_mold_ring", "fired_mold_dagger", "fired_mold_hammer", "fired_mold_saw", "fired_mold_hoe", "fired_mold_gear", "fired_mold_scythe",
    ];

    private static readonly (string Raw, string Fired)[] Pairs =
    [
        ("mold_pickaxe", "fired_mold_pickaxe"),
        ("mold_axe", "fired_mold_axe"),
        ("mold_ingot", "fired_mold_ingot"),
        ("mold_sword", "fired_mold_sword"),
        ("mold_ring", "fired_mold_ring"),
        ("mold_dagger", "fired_mold_dagger"),
        ("mold_hammer", "fired_mold_hammer"),
        ("mold_saw", "fired_mold_saw"),
        ("mold_hoe", "fired_mold_hoe"),
        ("mold_gear", "fired_mold_gear"),
        ("mold_scythe", "fired_mold_scythe"),
    ];

    public static IEnumerable<object[]> AllMolds => All.Select(name => new object[] { name });

    public static IEnumerable<object[]> MoldPairs => Pairs.Select(p => new object[] { p.Raw, p.Fired });

    private static BakedQuad[] Quads(string name) => ContentRegistry.RequireBlock(name).BakedModel!.Quads;

    /// <summary>Footprint of a horizontal quad, which is all an up or down quad ever is.</summary>
    private static float Area(BakedQuad quad)
    {
        var xs = quad.Positions.Select(p => p.X).ToArray();
        var zs = quad.Positions.Select(p => p.Z).ToArray();
        return (xs.Max() - xs.Min()) * (zs.Max() - zs.Min());
    }

    private static ushort BranchPile => ContentRegistry.RequireBlock("branch_pile").Id;

    private static ChunkManager LitPile(out CampfireManager fires, out DropManager drops)
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunk.IsBlockDataReady = true;
        manager.Chunks[Vector3.Zero] = chunk;
        chunk.SetBlockRaw(0, 0, 0, BranchPile, 4);

        fires = new CampfireManager();
        drops = new DropManager();
        Assert.True(fires.Ignite(0, 0, 0));
        return manager;
    }

    [Theory]
    [MemberData(nameof(AllMolds))]
    public void MoldsBakeToNonOccludingSlabsWithinTheirHitbox(string name)
    {
        var type = ContentRegistry.RequireBlock(name);

        Assert.False(type.BakedModel!.IsFullCube);
        Assert.False(type.OccludesNeighbors);
        Assert.True(type.PassesLight);
        Assert.True(type.Solid);
        Assert.True(type.HasItem);
        Assert.True(type.CollidesByHitbox);
        Assert.False(type.CastsAmbientOcclusion);
        Assert.IsType<BlockItem>(ItemRegistry.TryGet(type.Id));

        // The boxes trace the rim and the pocket: together they span the whole cell footprint, all under a lid.
        var lid = type.Hitboxes.Max(h => h.Max.Y);
        Assert.InRange(lid, 0.001f, 0.999f);
        Assert.Equal(0f, type.Hitboxes.Min(h => h.Min.X), precision: 4);
        Assert.Equal(1f, type.Hitboxes.Max(h => h.Max.X), precision: 4);
        Assert.Equal(0f, type.Hitboxes.Min(h => h.Min.Z), precision: 4);
        Assert.Equal(1f, type.Hitboxes.Max(h => h.Max.Z), precision: 4);

        var quads = Quads(name);
        // The whole shape lives inside the cell footprint and under the hitbox lid, so the
        // declared slab really is what the body collides with.
        Assert.All(quads, q => Assert.All(q.Positions, p =>
        {
            Assert.InRange(p.X, 0f, 1f);
            Assert.InRange(p.Z, 0f, 1f);
            Assert.InRange(p.Y, 0f, lid + 1e-4f);
        }));
        // The generator's $SlabHeight/16 and the block JSON's hitbox height are one number.
        Assert.Equal(lid, quads.SelectMany(q => q.Positions).Max(p => p.Y), precision: 4);
        // Per-voxel model emitter: a few dozen quads is the budget. Trade detail away with the
        // script's $RimCells/$AlphaThreshold rather than raising this cap.
        Assert.InRange(quads.Length, 20, 300);
    }

    [Theory]
    [MemberData(nameof(AllMolds))]
    public void MoldHitboxesFollowTheDrawnTop(string name)
    {
        var type = ContentRegistry.RequireBlock(name);

        // Every top quad (rim or pocket floor) is covered by a box that reaches exactly its height, so the outline
        // and the collision hug the pocket instead of lidding it with one rectangle.
        foreach (var quad in Quads(name).Where(q => q.Face == 4))
        {
            var height = quad.Positions[0].Y;
            var cx = quad.Positions.Average(p => p.X);
            var cz = quad.Positions.Average(p => p.Z);
            Assert.Contains(type.Hitboxes, h => MathF.Abs(h.Max.Y - height) < 1e-4f
                && cx > h.Min.X && cx < h.Max.X && cz > h.Min.Z && cz < h.Max.Z);
        }
    }

    [Theory]
    [MemberData(nameof(AllMolds))]
    public void MoldTopsHaveARimAndASunkenPocket(string name)
    {
        var type = ContentRegistry.RequireBlock(name);
        var top = type.Hitboxes.Max(h => h.Max.Y);
        var ups = Quads(name).Where(q => q.Face == 4).ToArray();

        var levels = ups.Select(q => MathF.Round(q.Positions[0].Y, 4)).Distinct().OrderBy(y => y).ToArray();
        Assert.Equal(2, levels.Length);
        var floor = levels[0];
        Assert.Equal(top, levels[1], precision: 4);
        Assert.InRange(floor, 0.001f, top - 0.001f);

        foreach (var quad in ups.Where(q => MathF.Round(q.Positions[0].Y, 4) == floor))
        {
            // The pocket floor is interior geometry: nothing may cull it away.
            Assert.Equal(-1, quad.CullFace);
            Assert.All(quad.Positions, p =>
            {
                Assert.InRange(p.X, 1f / 16f, 15f / 16f);
                Assert.InRange(p.Z, 1f / 16f, 15f / 16f);
            });
        }

        // Rim and pocket floor together tile the cell top exactly once.
        Assert.Equal(1f, ups.Sum(Area), precision: 3);
    }

    [Theory]
    [MemberData(nameof(AllMolds))]
    public void MoldCullfacesOnlySitOnCellBoundaries(string name)
    {
        var quads = Quads(name);

        foreach (var quad in quads.Where(q => q.CullFace >= 0))
        {
            Assert.Equal(quad.Face, quad.CullFace);
            foreach (var p in quad.Positions)
            {
                var (coord, plane) = quad.Face switch
                {
                    0 => (p.Z, 0f),
                    1 => (p.Z, 1f),
                    2 => (p.X, 0f),
                    3 => (p.X, 1f),
                    5 => (p.Y, 0f),
                    _ => (float.NaN, 0f),
                };
                Assert.False(float.IsNaN(coord), "an up face may never be culled");
                Assert.Equal(plane, coord, precision: 5);
            }
        }

        Assert.DoesNotContain(quads, q => q.Face == 4 && q.CullFace >= 0);
        Assert.All(quads.Where(q => q.Face == 5), q =>
        {
            Assert.Equal(5, q.CullFace);
            Assert.All(q.Positions, p => Assert.Equal(0f, p.Y, precision: 5));
        });
        Assert.Equal(1f, quads.Where(q => q.Face == 5).Sum(Area), precision: 3);

        // A cullface culls against the world neighbor, never a sibling element, so every
        // pocket wall carries none and therefore sits strictly inside the cell.
        foreach (var quad in quads.Where(q => q.Face <= 3 && q.CullFace < 0))
        {
            var coord = quad.Face <= 1 ? quad.Positions[0].Z : quad.Positions[0].X;
            Assert.InRange(coord, 1e-5f, 1f - 1e-5f);
        }
    }

    [Fact]
    public void FiringChangesTheSurfaceButPreservesThePocket()
    {
        foreach (var (rawName, firedName) in Pairs)
        {
            var raw = Quads(rawName);
            var fired = Quads(firedName);
            Assert.Equal(raw.Length, fired.Length);
            for (var i = 0; i < raw.Length; i++)
            {
                Assert.Equal(raw[i].Positions, fired[i].Positions);
                Assert.Equal(raw[i].Face, fired[i].Face);
                Assert.Equal(raw[i].CullFace, fired[i].CullFace);
                Assert.NotEqual(raw[i].Tile, fired[i].Tile);
            }

            foreach (var mold in new[] { raw, fired })
            {
                var top = mold.Where(q => q.Face == 4).ToArray();
                var floor = top.Min(q => q.Positions[0].Y);
                var rimTiles = top.Where(q => q.Positions[0].Y > floor).Select(q => q.Tile).ToHashSet();
                Assert.All(top.Where(q => q.Positions[0].Y == floor), q => Assert.DoesNotContain(q.Tile, rimTiles));
            }
        }
    }

    [Fact]
    public void RawMoldsAreShapedOnAPoolStationAndNeitherFormIsMadeOrTakenApartInTheGrid()
    {
        var mudball = ContentRegistry.RequireItem("mudball").Id;
        foreach (var (rawName, firedName) in Pairs)
        {
            var rawId = ContentRegistry.RequireBlock(rawName).Id;
            var firedId = ContentRegistry.RequireBlock(firedName).Id;

            // Shaped out of the mudball pool, which takes the raw mold back at that cost
            var shaped = ContentRegistry.WorkRecipeForResult(rawId);
            Assert.NotNull(shaped);
            Assert.True(ContentRegistry.IsPoolStation(shaped!.Station), rawName);
            Assert.Equal(mudball, shaped.InputId);

            Assert.Null(ContentRegistry.WorkRecipeForResult(firedId));
            Assert.DoesNotContain(ContentRegistry.CraftingRecipes, r => r.ResultId == rawId || r.ResultId == firedId
                || r.Ingredients.Any(i => i.Accepts(rawId) || i.Accepts(firedId)));
        }
    }

    [Fact]
    public void NoGridRecipeMakesAMoldOrAPieceThatFiresIntoOne()
    {
        static bool IsMold(ushort id) => ContentRegistry.IsCastMold(id)
                                         || ContentRegistry.CookRecipeForInput(id) is { } firing && ContentRegistry.IsCastMold(firing.ResultId);
        Assert.DoesNotContain(ContentRegistry.CraftingRecipes, r => IsMold(r.ResultId));
    }

    [Fact]
    public void TheCrucibleIsFiredOnACampfireFromARawCrucibleShapedOnAPoolStation()
    {
        var crucible = ContentRegistry.RequireItem("crucible").Id;
        Assert.Null(ContentRegistry.RecipeForResult(crucible));

        var raw = ItemRegistry.All.Single(i => ContentRegistry.CookRecipeForInput(i.Id)?.ResultId == crucible);
        Assert.IsType<BlockItem>(raw);
        Assert.True(SaveNames.TryResolve("item/crucible_raw", out var restored));
        Assert.Equal(raw.Id, restored);
        var shaped = ContentRegistry.WorkRecipeForResult(raw.Id);
        Assert.NotNull(shaped);
        Assert.True(ContentRegistry.IsPoolStation(shaped!.Station));
        Assert.Null(ContentRegistry.RecipeForResult(raw.Id));

        // The fired bowl comes off the fire as a vessel of its own
        var manager = LitPile(out var fires, out var drops);
        Assert.True(fires.TryPlaceFood(0, 0, 0, raw.Id));
        fires.Update(ContentRegistry.CookRecipeForInput(raw.Id)!.CookSeconds, manager, drops);
        Assert.Equal([crucible], fires.CollectFinished(0, 0, 0));
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(crucible));
        Assert.True(inventory.PickBlock(crucible));
        Assert.True(inventory.HeldItem!.CrucibleCapacityMl > 0);
    }

    [Theory]
    [MemberData(nameof(MoldPairs))]
    public void RawMoldsFireOnACampfire(string rawName, string firedName)
    {
        var rawId = ContentRegistry.RequireBlock(rawName).Id;
        var firedId = ContentRegistry.RequireBlock(firedName).Id;

        var recipe = ContentRegistry.CookRecipeForInput(rawId)!;
        Assert.Equal(firedId, recipe.ResultId);
        Assert.Equal(1, recipe.ResultCount);
        // One firing has to fit inside a single burn, or the fire dies holding the mold.
        Assert.InRange(recipe.CookSeconds, 0.01f, CampfireManager.BurnSeconds);
        Assert.Null(ContentRegistry.CookRecipeForInput(firedId));

        var manager = LitPile(out var fires, out var drops);
        Assert.True(fires.TryPlaceFood(0, 0, 0, rawId));
        fires.Update(recipe.CookSeconds, manager, drops);
        Assert.Equal([firedId], fires.CollectFinished(0, 0, 0));
        Assert.Empty(drops.Drops);
        Assert.Null(fires.CookingAt(0, 0, 0));
    }

    [Theory]
    [InlineData("casting_basin")]
    [InlineData("casting_basin_raw")]
    [InlineData("crucible_stand")]
    [InlineData("crucible_raw")]
    public void BowlHitboxesFollowTheDrawnTop(string name)
    {
        var type = ContentRegistry.RequireBlock(name);
        foreach (var quad in Quads(name).Where(q => q.Face == 4))
        {
            var height = quad.Positions[0].Y;
            var cx = quad.Positions.Average(p => p.X);
            var cz = quad.Positions.Average(p => p.Z);
            Assert.Contains(type.Hitboxes, h => MathF.Abs(h.Max.Y - height) < 1e-4f
                && cx > h.Min.X && cx < h.Max.X && cz > h.Min.Z && cz < h.Max.Z);
        }
    }
}
