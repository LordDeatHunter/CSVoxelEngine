using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Items;

/// <summary>
/// The iron bucket as a vessel of molten metal: it takes any of them by the ml and turns back once empty, pours into a mold
/// and a basin exactly as a crucible does, never burns its carrier, never stands in a fire, and shows how full it is and of
/// what.
/// </summary>
public sealed class IronBucketTests
{
    public IronBucketTests() => TestContent.EnsureLoaded();

    private const float Reach = 10f;

    private static Item Bucket => ContentRegistry.RequireItem("iron_bucket");

    private static byte Copper => ContentRegistry.MoltenMaterialByName("copper")!.Id;

    private static (Inventory Inventory, int Instance) Holding(Item item)
    {
        var inventory = Inventory.Empty();
        Assert.True(inventory.AddInstance(new ItemStack(1, item)));
        var instance = inventory.ToolEntries().Single().InstanceId;
        if (inventory.SelectedToolInstance != instance) Assert.True(inventory.EquipTool(inventory.SelectedIndex, instance));
        return (inventory, instance);
    }

    [Fact]
    public void ItTakesEveryMoltenMaterialAndTurnsBackOnceEmpty()
    {
        foreach (var material in ContentRegistry.MoltenMaterials)
        {
            // A liquid with a full bucket of its own (creosote) is only ever drawn a whole bucket at a time
            if (LiquidVessels.FilledWith(Bucket, material.Id) != null) continue;
            var (inventory, instance) = Holding(Bucket);
            Assert.Equal(100, LiquidVessels.Fill(inventory, instance, material.Id, 100));
            var filled = inventory.GetToolStack(instance)!;
            Assert.Equal(100, filled.Get<CrucibleComponent>().MoltenOf(material.Id));
            Assert.Equal(filled.Item.CrucibleCapacityMl - 100, LiquidVessels.Fill(inventory, instance, material.Id, int.MaxValue));

            filled.Set(default(CrucibleComponent));
            LiquidVessels.SettleEmpty(inventory, filled);
            Assert.Equal(Bucket.Id, inventory.GetToolStack(instance)!.Item.Id);
        }
    }

    /// <summary>A filled bucket nobody filled (creative, /give, loot) is full of what it is named for, and one an older save
    /// kept with nothing in it loads as the empty bucket.</summary>
    [Fact]
    public void AFilledFormIsMadeFullAndLoadsEmptyAsItsEmptyForm()
    {
        var forms = ItemRegistry.All.Where(i => i.VesselEmptyFormId != 0).ToList();
        Assert.NotEmpty(forms);
        foreach (var form in forms)
        {
            var inventory = Inventory.Empty();
            Assert.True(inventory.Add(form.Id));
            var made = Assert.Single(inventory.ToolEntries());
            var stack = inventory.GetToolStack(made.InstanceId)!;
            Assert.Equal(form.CrucibleCapacityMl, stack.Get<CrucibleComponent>().MoltenMl);
            Assert.Contains(stack.Get<CrucibleComponent>().MostMoltenMaterial, ItemRegistry.ById[form.VesselEmptyFormId].LiquidForms.Keys);

            stack.Set(default(CrucibleComponent));
            var loaded = InventorySaveCodec.ImportInstance(1, InventorySaveCodec.ExportInstance(stack, [])!, []);
            Assert.Equal(form.VesselEmptyFormId, loaded!.DefinitionId);
        }
    }

    [Fact]
    public void TheWoodenBucketTakesOnlyTheLiquidsItHasAFormForAndNoMetal()
    {
        var wooden = ContentRegistry.RequireItem("wooden_bucket");
        Assert.All(ContentRegistry.MoltenMaterials, m => Assert.Equal(
            wooden.LiquidForms.ContainsKey(m.Id) ? VesselVerdict.Takes : VesselVerdict.NoContainer,
            LiquidVessels.Judge(wooden, null, m.Id, out _, out _)));
        Assert.Contains(ContentRegistry.MoltenMaterialByName("milk")!.Id, wooden.LiquidForms.Keys);
        Assert.DoesNotContain(Copper, wooden.LiquidForms.Keys);
    }

    [Fact]
    public void ItNeverCountsAsHotAndNeverStandsInAFire()
    {
        var (inventory, instance) = Holding(Bucket);
        LiquidVessels.Fill(inventory, instance, Copper, 500);
        var filled = inventory.GetToolStack(instance)!;
        Assert.Equal(0, HotCarry.Count(inventory));
        Assert.False(LiquidVessels.MayStandAsCrucible(filled.Item.Id, filled.Get<CrucibleComponent>()));
        Assert.Equal(0, HotCarry.Count(Holding(ContentRegistry.RequireItem("lava_bucket")).Inventory));
    }

    public static TheoryData<string> Vessels => new() { "crucible", "iron_bucket" };

    /// <summary>Two pours, the first too small, fill a mold and a basin alike, and what is left over stays in the vessel.</summary>
    [Theory]
    [MemberData(nameof(Vessels))]
    public void AnyVesselOfMoltenMetalFillsAMoldAndKeepsTheRest(string name)
    {
        var vessel = ContentRegistry.RequireItem(name);
        foreach (var recipe in ContentRegistry.CastRecipesList.GroupBy(r => r.MoldId).Select(g => g.First()))
        {
            const int left = 30;
            var (inventory, instance) = Holding(vessel);
            var casting = new CastingManager();
            var chunks = MoldWorld(recipe.MoldId);
            var player = new PlayerContext(inventory) { Eye = new Vector3(0.5f, 1.5f, 0.5f), Forward = -Vector3.UnitY, UseHeld = true };

            var first = recipe.AmountMl / 2;
            Pour(first);
            Assert.False(casting.StateAt(0, 0, 0)!.Cooling);
            Assert.Equal(first, casting.StateAt(0, 0, 0)!.FilledMl);
            // Poured dry, a bucket is the empty one again; a crucible stays one
            Assert.Equal(vessel.Id, inventory.GetToolStack(instance)!.Item.Id);

            Pour(recipe.AmountMl - first + left);
            Assert.True(casting.StateAt(0, 0, 0)!.Cooling);
            Assert.Equal(left, inventory.GetToolStack(instance)!.Get<CrucibleComponent>().MoltenOf(recipe.MaterialId));

            void Pour(int ml)
            {
                Assert.Equal(ml, LiquidVessels.Fill(inventory, instance, recipe.MaterialId, ml));
                Assert.True(casting.TryStartPour(Vector3.Zero, recipe.MoldId, inventory.GetToolStack(instance)!));
                for (var t = 0f; t < ml / CastingManager.PourMlPerSecond + 0.2f; t += 0.05f)
                    casting.Update(0.05f, chunks, new DropManager(), player, Reach);
            }
        }
    }

    private static ChunkManager MoldWorld(ushort moldId)
    {
        var chunks = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        chunks.Chunks[Vector3.Zero] = chunk;
        chunk.SetBlockRaw(0, 0, 0, moldId, 0);
        return chunks;
    }

    [Fact]
    public void ItShowsWhatIsInItAtThreeHeights()
    {
        var (inventory, instance) = Holding(Bucket);
        Assert.Equal(0, FluidLayer.FrameOf(inventory.GetToolStack(instance)));
        LiquidVessels.Fill(inventory, instance, Copper, 1);
        var filled = inventory.GetToolStack(instance)!;
        var capacity = filled.Item.CrucibleCapacityMl;
        int Level(int ml)
        {
            filled.Set(new CrucibleComponent(Copper, ml, 0));
            return filled.Item.FluidLayer!.LookOf(FluidLayer.FrameOf(filled)).Level;
        }

        Assert.Equal([1, 1, 2, 2, 3], new[] { 1, capacity / 2 - 1, capacity / 2, capacity - 1, capacity }.Select(Level));
        // Every material has looks of its own
        var frames = ContentRegistry.MoltenMaterials.SelectMany(m => new[] { 0.1f, 0.5f, 1f }.Select(f => FluidLayer.FrameOf(m.Id, f))).ToList();
        Assert.Equal(frames.Count, frames.Distinct().Count());
        Assert.All(frames, f => Assert.InRange(f, 1, FluidLayer.FrameCount - 1));
    }

    [Fact]
    public void TheLiquidOnlyEverCoversTheBucketAndGlowsOnlyWhenHot()
    {
        foreach (var item in ItemRegistry.All.Where(i => i.FluidLayer != null))
        {
            var empty = ItemRegistry.All.First(i => i.FluidLayer == null && i.TexturePath == item.TexturePath);
            var looks = item.CrucibleCapacityMl > 0 ? FluidLayer.FrameCount : 1;
            for (var look = 0; look < looks; look++)
            {
                var (pixels, width, height) = FluidLayerSprites.Compose(item, look);
                using var stream = System.IO.File.OpenRead(empty.TexturePath);
                var plain = StbImageSharp.ImageResult.FromStream(stream, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
                Assert.Equal((plain.Width, plain.Height), (width, height));
                for (var i = 3; i < pixels.Length; i += 4) Assert.Equal(plain.Data[i], pixels[i]);
                Assert.Equal(item.FluidLayer!.LookOf(look).Glows, FluidLayerSprites.Glow(item, look).Pixels.Any(p => p != 0));
            }
        }
    }

    [Fact]
    public void ASavedBucketIsAnIronBucket()
    {
        Assert.True(SaveNames.TryResolve("item/bucket", out var id));
        Assert.Equal(Bucket.Id, id);
    }
}
