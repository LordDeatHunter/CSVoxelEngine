using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// Casting: pouring a crucible of molten metal into a fired mold, letting it set and taking the
/// result out. Every number here comes out of the recipe, out of
/// <see cref="CastingManager.PourMlPerSecond"/> or out of the baked models — the rules under test
/// are relations (mass is conserved, the pour only pauses and never loses what it poured, the
/// cooling curve is monotone and the dissolve is complementary), never the particular milliliters
/// or seconds the JSON happens to ship.
/// </summary>
public sealed class CastingTests
{
    public CastingTests() => TestContent.EnsureLoaded();

    private static readonly string[] FiredMolds =
    [
        "fired_mold_pickaxe", "fired_mold_axe", "fired_mold_ingot",
    ];

    public static IEnumerable<object[]> AllFiredMolds =>
        FiredMolds.Select(name => new object[] { name });

    private static byte Copper => ContentRegistry.MoltenMaterialByName("copper")!.Id;

    private static Item Crucible => ContentRegistry.RequireItem("crucible");

    private static readonly Vector3 Cell = Vector3.Zero;

    private static readonly Vector3 Standing = new(0.5f, 1f, 0.5f);

    private const float Reach = 10f;

    /// <summary>One chunk holding a single mold block at the origin, so Update sees a live cell.</summary>
    private static ChunkManager MoldWorld(ushort moldId)
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunk.IsBlockDataReady = true;
        manager.Chunks[Vector3.Zero] = chunk;
        chunk.SetBlockRaw(0, 0, 0, moldId, 0);
        return manager;
    }

    /// <summary>
    /// The local pourer: holding the button with its eye at <paramref name="eye"/>, looking straight down onto the
    /// mold below it, and the crucible <paramref name="selectedInstance"/> selected (0 selects another slot).
    /// </summary>
    private static PlayerContext Pourer(Inventory inventory, int selectedInstance, Vector3 eye, bool held = true)
    {
        // Equipping the instance a slot already shows would clear it
        if (selectedInstance > 0)
        {
            if (inventory.SelectedToolInstance != selectedInstance)
                Assert.True(inventory.EquipTool(inventory.SelectedIndex, selectedInstance));
        }
        else if (inventory.SelectedToolInstance > 0)
            inventory.Select(inventory.SelectedIndex + 1);
        return new PlayerContext(inventory) { Eye = eye, Forward = -Vector3.UnitY, UseHeld = held };
    }

    private static void SetCell(ChunkManager manager, ushort id) =>
        manager.Chunks[Vector3.Zero]!.SetBlockRaw(0, 0, 0, id, 0);

    private static (CastingManager Casting, ChunkManager Chunks, DropManager Drops, Inventory Inventory,
        ItemStack Stack, CastRecipe Recipe, ushort MoldId) Setup(int moltenMl = -1)
    {
        var moldId = ContentRegistry.RequireBlock("fired_mold_pickaxe").Id;
        var recipe = ContentRegistry.CastRecipeFor(moldId, Copper)!;
        Assert.NotNull(recipe);

        var inventory = TestInventory.Stocked();
        var stack = CrucibleInventory.Add(inventory, Crucible.Id,
            new CrucibleComponent(Copper, moltenMl < 0 ? recipe.AmountMl * 2 : moltenMl, 0));
        Assert.NotNull(stack);

        return (new CastingManager(), MoldWorld(moldId), new DropManager(), inventory, stack!, recipe, moldId);
    }

    /// <summary>
    /// Contract between <see cref="CastingRenderer"/> and the models
    /// <c>tools/generate-mold-models.ps1</c> bakes: the liquid height lerps between the pocket
    /// floor and the slab top, so those two levels have to be the ones the generator actually
    /// carves, and the pocket has to stand inside the rim the renderer scales the sheet to.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllFiredMolds))]
    public void PocketConstantsMatchTheBakedFiredMolds(string name)
    {
        var quads = ContentRegistry.RequireBlock(name).BakedModel!.Quads
            .Where(q => q.Face == 4)
            .ToArray();
        Assert.NotEmpty(quads);

        var levels = quads
            .Select(q => MathF.Round(q.Positions.Max(p => p.Y), 4))
            .Distinct()
            .OrderBy(y => y)
            .ToArray();
        Assert.Equal(
            new[] { MathF.Round(CastingRenderer.PocketFloorY, 4), MathF.Round(CastingRenderer.PocketTopY, 4) },
            levels);

        foreach (var quad in quads.Where(q =>
                     MathF.Abs(q.Positions.Max(p => p.Y) - CastingRenderer.PocketFloorY) < 1e-4f))
        {
            Assert.All(quad.Positions, p =>
            {
                Assert.InRange(p.X, CastingRenderer.PocketInset, 1f - CastingRenderer.PocketInset);
                Assert.InRange(p.Z, CastingRenderer.PocketInset, 1f - CastingRenderer.PocketInset);
            });
        }

        // The sheet never z-fights the floor it rests on nor pokes out through the slab top
        Assert.True(CastingRenderer.LiquidHeight(0f) > CastingRenderer.PocketFloorY);
        Assert.True(CastingRenderer.LiquidHeight(1f) < CastingRenderer.PocketTopY);
    }


    /// <summary>The basin's pocket constants follow its baked model, and a mold keeps its own.</summary>
    [Fact]
    public void BasinPocketMatchesItsBakedModelAndBlockCastsUseIt()
    {
        var pocket = CastingRenderer.Basin;
        var quads = ContentRegistry.RequireBlock("casting_basin").BakedModel!.Quads
            .Where(q => q.Face == 4)
            .ToArray();
        var levels = quads.Select(q => MathF.Round(q.Positions.Max(p => p.Y), 4)).Distinct().OrderBy(y => y).ToArray();
        Assert.Equal(new[] { MathF.Round(pocket.FloorY, 4), MathF.Round(pocket.TopY, 4) }, levels);

        foreach (var quad in quads.Where(q => MathF.Abs(q.Positions.Max(p => p.Y) - pocket.FloorY) < 1e-4f))
            Assert.All(quad.Positions, p =>
            {
                Assert.InRange(p.X, pocket.Inset, 1f - pocket.Inset);
                Assert.InRange(p.Z, pocket.Inset, 1f - pocket.Inset);
            });

        // Its hitbox reaches the rim top, and a block result stays inside the bowl
        Assert.Equal(pocket.TopY, ContentRegistry.RequireBlock("casting_basin").Hitboxes!.Max(h => h.Max.Y), precision: 4);
        Assert.True(pocket.ResultCubeY - pocket.ResultCubeSize / 2f >= pocket.FloorY - 1e-4f);
        Assert.True(pocket.ResultCubeY + pocket.ResultCubeSize / 2f <= pocket.TopY + 1e-4f);
        Assert.True(pocket.ResultCubeSize <= pocket.Width);
        Assert.True(pocket.LiquidHeightAt(1f) < pocket.TopY && pocket.LiquidHeightAt(0f) > pocket.FloorY);

        Assert.Equal(CastingRenderer.Basin, CastingRenderer.PocketFor(resultIsBlock: true));
        Assert.Equal(CastingRenderer.Mold, CastingRenderer.PocketFor(resultIsBlock: false));
    }

    [Fact]
    public void CastingMoltenGlassInABasinYieldsExactlyOneGlassBlockAndConservesMass()
    {
        var glass = ContentRegistry.MoltenMaterialByName("glass")!.Id;
        var basin = ContentRegistry.RequireBlock("casting_basin").Id;
        var recipe = ContentRegistry.CastRecipeFor(basin, glass)!;
        Assert.NotNull(recipe);

        var inventory = TestInventory.Stocked();
        var start = recipe.AmountMl * 2;
        var stack = CrucibleInventory.Add(inventory, Crucible.Id, new CrucibleComponent(glass, start, 0))!;
        var chunks = MoldWorld(basin);
        var casting = new CastingManager();
        var drops = new DropManager();

        Assert.True(casting.TryStartPour(Cell, basin, stack));
        casting.Update(recipe.AmountMl / CastingManager.PourMlPerSecond + 1f,
            chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        Assert.Equal(start - recipe.AmountMl, stack.Get<CrucibleComponent>().MoltenMl);
        casting.Update(recipe.CoolSeconds + 0.01f, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);

        Assert.Equal(Enumerable.Repeat(recipe.ResultId, recipe.ResultCount), casting.Collect(Cell));

        // Molten copper has no basin recipe: the pour is refused
        var copperStack = CrucibleInventory.Add(inventory, Crucible.Id, new CrucibleComponent(Copper, 100, 0))!;
        Assert.False(casting.TryStartPour(Cell, basin, copperStack));
    }
    [Fact]
    public void PourDrainsTheSelectedCrucibleAtTheDeclaredRateAndConservesMass()
    {
        var (casting, chunks, drops, inventory, stack, recipe, moldId) = Setup();
        var startMolten = stack.Get<CrucibleComponent>().MoltenMl;

        Assert.True(casting.TryStartPour(Cell, moldId, stack));

        // Half the mold's worth of pour time moves exactly that much metal
        var half = recipe.AmountMl / CastingManager.PourMlPerSecond / 2f;
        casting.Update(half, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);

        var state = casting.StateAt(0, 0, 0)!;
        Assert.NotNull(state);
        var poured = (int)(CastingManager.PourMlPerSecond * half);
        Assert.Equal(poured, state.FilledMl);
        Assert.Equal(startMolten - poured, stack.Get<CrucibleComponent>().MoltenMl);

        // Plenty of time to top it up: the mold takes exactly its amount and no more
        casting.Update(half + 1f, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        Assert.Equal(recipe.AmountMl, state.FilledMl);
        Assert.Equal(startMolten - recipe.AmountMl, stack.Get<CrucibleComponent>().MoltenMl);
        Assert.True(state.Cooling);
        Assert.False(state.Done);
        Assert.False(state.Pouring);
        // The frame that completes the fill does not also cool
        Assert.Equal(recipe.CoolSeconds, state.CoolLeft, precision: 4);

        casting.Update(recipe.CoolSeconds + 0.01f, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        Assert.True(state.Done);

        Assert.Equal(Enumerable.Repeat(recipe.ResultId, recipe.ResultCount), casting.Collect(Cell));
        Assert.Null(casting.StateAt(0, 0, 0));
        Assert.Empty(casting.Collect(Cell));
    }

    /// <summary>
    /// The pour is a hold: metal runs only while the pourer holds the button and aims at that mold. Looking away holds
    /// it bound (it runs again when the aim comes back), letting go unbinds it, neither loses a drop, and only the next
    /// press (a new <see cref="CastingManager.TryStartPour"/>) runs it again.
    /// </summary>
    [Fact]
    public void APourRunsOnlyWhileItsButtonIsHeldOnTheMoldAndResumesOnTheNextHold()
    {
        var (casting, chunks, drops, inventory, stack, recipe, moldId) = Setup();
        var start = stack.Get<CrucibleComponent>().MoltenMl;
        var step = recipe.AmountMl / CastingManager.PourMlPerSecond / 5f;
        var pourer = Pourer(inventory, stack.InstanceId, Standing);
        int Total() => casting.StateAt(0, 0, 0)!.FilledMl + stack.Get<CrucibleComponent>().MoltenMl;

        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(step, chunks, drops, pourer, Reach);
        var state = casting.StateAt(0, 0, 0)!;
        var held = state.FilledMl;
        Assert.True(held > 0);
        Assert.True(state.Flowing);

        // Aimed off the mold: nothing runs, the pour stays bound
        pourer.Forward = Vector3.UnitX;
        casting.Update(step, chunks, drops, pourer, Reach);
        Assert.Equal(held, state.FilledMl);
        Assert.False(state.Flowing);
        Assert.True(state.Pouring);

        // Back on it with the button still held: it runs on without a new click
        pourer.Forward = -Vector3.UnitY;
        casting.Update(step, chunks, drops, pourer, Reach);
        Assert.True(state.FilledMl > held);

        // Let go: unbound, nothing lost, and holding again is not enough without a new press
        pourer.UseHeld = false;
        var released = state.FilledMl;
        casting.Update(step, chunks, drops, pourer, Reach);
        Assert.False(state.Pouring);
        pourer.UseHeld = true;
        casting.Update(step, chunks, drops, pourer, Reach);
        Assert.Equal(released, state.FilledMl);
        Assert.Equal(start, Total());

        // The next held press picks it up where it stopped
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(step, chunks, drops, pourer, Reach);
        Assert.True(state.FilledMl > released);
        Assert.Equal(start, Total());
    }

    [Fact]
    public void PourPausesWhenDeselectedOutOfReachOrDryAndResumesOnClick()
    {
        var (casting, chunks, drops, inventory, stack, recipe, moldId) = Setup();
        var pourTime = recipe.AmountMl / CastingManager.PourMlPerSecond + 1f;

        // Another hotbar slot: the bound crucible is no longer the selected instance
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(pourTime, chunks, drops, Pourer(inventory, 0, Standing), Reach);
        var state = casting.StateAt(0, 0, 0)!;
        Assert.Equal(0, state.FilledMl);
        Assert.False(state.Pouring);

        // Walking off: the mold cell is further away than the interaction reach
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(pourTime,
            chunks, drops, Pourer(inventory, stack.InstanceId, new Vector3(0.5f, 0.5f + Reach + 1f, 0.5f)), Reach);
        Assert.Equal(0, state.FilledMl);
        Assert.False(state.Pouring);

        // Running dry mid-pour keeps what went in and empties the vessel of its metal
        var halfCharge = recipe.AmountMl / 2;
        stack.Set(new CrucibleComponent(Copper, halfCharge, 0));
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(pourTime, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        Assert.Equal(halfCharge, state.FilledMl);
        var emptied = stack.Get<CrucibleComponent>();
        Assert.Equal(0, emptied.MoltenMl);
        Assert.True(emptied.IsEmpty);
        Assert.False(state.Cooling);
        Assert.False(state.Pouring);

        // A refilled vessel picks the same cast back up where it stopped
        stack.Set(new CrucibleComponent(Copper, recipe.AmountMl, 0));
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(pourTime, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        Assert.Equal(recipe.AmountMl, state.FilledMl);
        Assert.True(state.Cooling);
    }

    [Fact]
    public void WrongMaterialRawMoldAndFinishedCastAreRefused()
    {
        var (casting, chunks, drops, inventory, stack, recipe, moldId) = Setup();
        var pourTime = recipe.AmountMl / CastingManager.PourMlPerSecond + 1f;

        // An empty vessel has nothing to pour
        stack.Set(default(CrucibleComponent));
        Assert.False(casting.TryStartPour(Cell, moldId, stack));
        Assert.Null(casting.StateAt(0, 0, 0));

        // An unfired mold casts nothing
        stack.Set(new CrucibleComponent(Copper, recipe.AmountMl * 2, 0));
        var raw = ContentRegistry.RequireBlock("mold_pickaxe").Id;
        Assert.False(casting.TryStartPour(Cell, raw, stack));
        Assert.Null(casting.StateAt(0, 0, 0));

        // A half-filled mold refuses a metal it has no recipe for, and keeps what it holds
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(recipe.AmountMl / CastingManager.PourMlPerSecond / 2f,
            chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        var state = casting.StateAt(0, 0, 0)!;
        var partial = state.FilledMl;
        Assert.True(partial > 0);

        const byte foreign = 200;
        Assert.Null(ContentRegistry.MoltenMaterialById(foreign));
        stack.Set(new CrucibleComponent(foreign, recipe.AmountMl, 0));
        Assert.False(casting.TryStartPour(Cell, moldId, stack));
        Assert.Equal(partial, casting.StateAt(0, 0, 0)!.FilledMl);

        // A set cast is not a vessel for more metal until it has been taken out
        stack.Set(new CrucibleComponent(Copper, recipe.AmountMl * 2, 0));
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(pourTime, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        casting.Update(recipe.CoolSeconds + 0.01f, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        Assert.True(state.Done);
        Assert.False(casting.TryStartPour(Cell, moldId, stack));

        Assert.NotEmpty(casting.Collect(Cell));
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
    }

    [Fact]
    public void CoolingProgressIsMonotoneAndEndsAtOne()
    {
        var (casting, chunks, drops, inventory, stack, recipe, moldId) = Setup();
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(recipe.AmountMl / CastingManager.PourMlPerSecond + 1f,
            chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        var state = casting.StateAt(0, 0, 0)!;
        Assert.True(state.Cooling);
        Assert.Equal(0f, state.Cool01);

        const int steps = 10;
        var step = recipe.CoolSeconds / steps;
        var samples = new List<float> { state.Cool01 };
        for (var i = 0; i < steps + 1; i++)
        {
            casting.Update(step, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
            samples.Add(state.Cool01);
        }

        for (var i = 1; i < samples.Count; i++)
        {
            Assert.True(samples[i] >= samples[i - 1]);
            Assert.True(samples[i] - samples[i - 1] <= 1f / steps + 1e-3f);
        }
        Assert.Equal(1f, samples[^1]);
        Assert.True(state.Done);

        // The dissolve is one smooth hand-over: the two alphas always sum to a full image
        foreach (var sample in samples)
            Assert.Equal(1f, CastingRenderer.LiquidAlpha(sample) + CastingRenderer.ResultAlpha(sample),
                precision: 5);
    }

    [Fact]
    public void RemovedMoldDropsAFinishedCastOnly()
    {
        var (casting, chunks, drops, inventory, stack, recipe, moldId) = Setup();
        var pourTime = recipe.AmountMl / CastingManager.PourMlPerSecond + 1f;

        // A set cast survives the mold being mined
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(pourTime, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        casting.Update(recipe.CoolSeconds + 0.01f, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        casting.NotifyBlockRemoved(Cell, drops);
        Assert.Equal(recipe.ResultCount, drops.Drops.CountOf(recipe.ResultId));
        Assert.All(drops.Drops, drop => Assert.Equal(recipe.ResultId, drop.BlockId));
        Assert.Null(casting.StateAt(0, 0, 0));

        // Metal that had not set yet goes with the mold
        var fresh = new DropManager();
        stack.Set(new CrucibleComponent(Copper, recipe.AmountMl * 2, 0));
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(recipe.AmountMl / CastingManager.PourMlPerSecond / 2f,
            chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        casting.NotifyBlockRemoved(Cell, fresh);
        Assert.Empty(fresh.Drops);
        Assert.Null(casting.StateAt(0, 0, 0));

        // A cell that stopped being the mold (a blast, a replacement) throws its cast out on the
        // next Update rather than holding it forever
        var blasted = new DropManager();
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(pourTime, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        casting.Update(recipe.CoolSeconds + 0.01f, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        SetCell(chunks, ContentRegistry.RequireBlock("stone").Id);
        casting.Update(0.1f, chunks, blasted, Pourer(inventory, stack.InstanceId, Standing), Reach);
        Assert.Equal(recipe.ResultCount, blasted.Drops.CountOf(recipe.ResultId));
        Assert.All(blasted.Drops, drop => Assert.Equal(recipe.ResultId, drop.BlockId));
        Assert.Null(casting.StateAt(0, 0, 0));
        Assert.False(casting.HasAny);
    }

    [Fact]
    public void AnEmptyMoldTakesTheMostOfTheMoltenMetalsItCastsAndAHalfFilledOneItsOwn()
    {
        var mold = ContentRegistry.RequireBlock("fired_mold_ingot").Id;
        var copper = Copper;
        var tin = ContentRegistry.MoltenMaterialByName("tin")!.Id;
        var glass = ContentRegistry.MoltenMaterialByName("glass")!.Id;
        Assert.NotNull(ContentRegistry.CastRecipeFor(mold, copper));
        Assert.NotNull(ContentRegistry.CastRecipeFor(mold, tin));
        Assert.Null(ContentRegistry.CastRecipeFor(mold, glass));

        // The larger molten pool wins, whichever metal it is; pending charge and metals the mold
        // does not cast never count
        foreach (var (big, small) in new[] { (copper, tin), (tin, copper) })
        {
            var mixed = new CrucibleComponent([new CrucibleMetal(big, 400, 0), new CrucibleMetal(small, 200, 600),
                new CrucibleMetal(glass, 900, 0)]);
            Assert.Equal(big, CastingManager.PourRecipe(mold, mixed)!.MaterialId);
        }
        Assert.Null(CastingManager.PourRecipe(mold, new CrucibleComponent(glass, 900, 0)));

        // A mold started with one metal drains only that one from a mixed vessel
        var (casting, chunks, drops, inventory, stack, recipe, moldId) = Setup();
        stack.Set(new CrucibleComponent(Copper, recipe.AmountMl / 2, 0));
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(recipe.AmountMl / CastingManager.PourMlPerSecond,
            chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        var other = ContentRegistry.MoltenMaterials.First(m => m.Id != Copper && ContentRegistry.CastRecipeFor(moldId, m.Id) != null).Id;
        stack.Set(new CrucibleComponent([new CrucibleMetal(other, recipe.AmountMl * 4, 0),
            new CrucibleMetal(Copper, recipe.AmountMl, 0)]));
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(recipe.AmountMl / CastingManager.PourMlPerSecond + 1f,
            chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        var left = stack.Get<CrucibleComponent>();
        Assert.Equal(recipe.AmountMl * 4, left.MoltenOf(other));
        // The mold took only what it still lacked of its own metal: the half it already had
        Assert.Equal(recipe.AmountMl / 2, left.MoltenOf(Copper));
    }
}
