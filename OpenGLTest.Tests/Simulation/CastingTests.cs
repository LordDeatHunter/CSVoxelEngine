using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>Casting: pouring a crucible of molten metal into a fired mold, letting it set and taking the result
/// out.</summary>
public sealed class CastingTests
{
    public CastingTests() => TestContent.EnsureLoaded();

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

        Assert.Equal(Enumerable.Repeat(recipe.GivenId, recipe.ResultCount), casting.Collect(Cell));

        // Creosote has no basin recipe: the pour is refused
        var creosote = ContentRegistry.MoltenMaterialByName("creosote")!.Id;
        var creosoteStack = CrucibleInventory.Add(inventory, Crucible.Id, new CrucibleComponent(creosote, 100, 0))!;
        Assert.False(casting.TryStartPour(Cell, basin, creosoteStack));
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

        Assert.Equal(Enumerable.Repeat(recipe.GivenId, recipe.ResultCount), casting.Collect(Cell));
        Assert.Null(casting.StateAt(0, 0, 0));
        Assert.Empty(casting.Collect(Cell));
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
    public void RemovedMoldDropsAFinishedCastOnly()
    {
        var (casting, chunks, drops, inventory, stack, recipe, moldId) = Setup();
        var pourTime = recipe.AmountMl / CastingManager.PourMlPerSecond + 1f;

        // A set cast survives the mold being mined
        Assert.True(casting.TryStartPour(Cell, moldId, stack));
        casting.Update(pourTime, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        casting.Update(recipe.CoolSeconds + 0.01f, chunks, drops, Pourer(inventory, stack.InstanceId, Standing), Reach);
        casting.NotifyBlockRemoved(Cell, drops);
        Assert.Equal(recipe.ResultCount, drops.Drops.CountOf(recipe.GivenId));
        Assert.All(drops.Drops, drop => Assert.Equal(recipe.GivenId, drop.BlockId));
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
        Assert.Equal(recipe.ResultCount, blasted.Drops.CountOf(recipe.GivenId));
        Assert.All(blasted.Drops, drop => Assert.Equal(recipe.GivenId, drop.BlockId));
        Assert.Null(casting.StateAt(0, 0, 0));
        Assert.False(casting.HasAny);
    }
}
