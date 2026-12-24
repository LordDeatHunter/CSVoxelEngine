using System.Linq;
using VoxelEngine.Content.Loot;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

public sealed class MiningTests
{
    public MiningTests() => TestContent.EnsureLoaded();

    private static Item ItemOf(string name) => ContentRegistry.RequireItem(name);

    private static ushort BlockOf(string name) => ContentRegistry.RequireBlock(name).Id;

    [Fact]
    public void ToolPaceAndPowerComeFromTheItemWithBaselineFallback()
    {
        var pickaxe = ItemOf("primitive_pickaxe");
        var axe = ItemOf("primitive_axe");
        var flint = ItemOf("flint");
        Assert.True(pickaxe.IsTool);
        Assert.True(axe.IsTool);
        Assert.False(flint.IsTool);

        // A declared pace drives both the punch and the block hit gap; an item without one falls back to
        // the bare hand's paces, and mining is quicker than punching.
        Assert.True(pickaxe.HitDelayMs is > 0f);
        Assert.Equal(pickaxe.HitDelayMs!.Value / 1000f, Mining.HitGapSeconds(pickaxe), precision: 5);
        Assert.Equal(pickaxe.HitDelayMs!.Value / 1000f, Mining.BlockHitGapSeconds(pickaxe), precision: 5);
        Assert.Equal(Mining.HitGapSeconds(null), Mining.HitGapSeconds(flint), precision: 5);
        Assert.Equal(Mining.BlockHitGapSeconds(null), Mining.BlockHitGapSeconds(flint), precision: 5);
        Assert.True(Mining.BlockHitGapSeconds(null) < Mining.HitGapSeconds(null));

        // Same split for power and damage: tools carry their own numbers, the hand falls back.
        Assert.Equal(Mining.DefaultPower, Mining.Power(flint), precision: 5);
        Assert.Equal(Mining.DefaultPower, Mining.Power(null), precision: 5);
        Assert.Equal(Mining.DefaultBlockDamage, Mining.BlockDamage(flint), precision: 5);
        Assert.Equal(Mining.DefaultBlockDamage, Mining.BlockDamage(null), precision: 5);
        Assert.Equal(Mining.DefaultEntityDamage, Mining.EntityDamage(null), precision: 5);
    }

    [Fact]
    public void ToolTagsResolveThroughTheTagFiles()
    {
        Assert.True(ContentRegistry.IsInTag("pickaxe", ItemOf("primitive_pickaxe").Id));
        Assert.True(ContentRegistry.IsInTag("axe", ItemOf("primitive_axe").Id));
        Assert.False(ContentRegistry.IsInTag("pickaxe", ItemOf("primitive_axe").Id));
    }

    [Fact]
    public void GatedBlocksCarryAGateWhileUngatedBlocksCarryNone()
    {
        var stone = ContentRegistry.RequireBlock("stone");
        Assert.True(stone.RequiresTool);
        Assert.NotNull(stone.Tools);
        Assert.NotEmpty(stone.Tools!);
        Assert.True(stone.Hardness > 0f);

        var log = ContentRegistry.RequireBlock("oak_log");
        Assert.True(log.RequiresTool);
        Assert.NotNull(log.Tools);
        Assert.NotEmpty(log.Tools!);

        var rope = ContentRegistry.RequireBlock("rope");
        Assert.False(rope.RequiresTool);
        Assert.Null(rope.Tools);
    }

    [Fact]
    public void ABlockCraftedOnlyFromPickaxeRockNeedsAPickaxeItself()
    {
        static bool NeedsPickaxe(ushort id) =>
            BlockType.ById[id] is { RequiresTool: true, Tools: { } tools } && tools.ContainsKey("pickaxe");

        var crafted = ContentRegistry.Recipes.Where(r => BlockType.ById[r.ResultId] != null
            && r.Ingredients.All(i => !i.IsTag && BlockType.ById[i.Id] != null && NeedsPickaxe(i.Id)));
        foreach (var recipe in crafted)
            Assert.True(NeedsPickaxe(recipe.ResultId), recipe.Name);
        Assert.NotEmpty(crafted);
    }

    [Fact]
    public void TheRightToolMinesAndTheWrongToolIsRefused()
    {
        var stone = BlockOf("stone");
        var log = BlockOf("oak_log");
        var pickaxe = ItemOf("primitive_pickaxe");
        var axe = ItemOf("primitive_axe");
        var flint = ItemOf("flint");

        Assert.True(Mining.CanMine(stone, pickaxe));
        Assert.Equal(Mining.BlockDamage(pickaxe), Mining.HitDamage(stone, pickaxe), precision: 5);

        Assert.False(Mining.CanMine(stone, axe));
        Assert.Equal(0f, Mining.HitDamage(stone, axe));
        Assert.False(Mining.CanMine(stone, flint));
        Assert.False(Mining.CanMine(stone, null));

        Assert.True(Mining.CanMine(log, axe));
        Assert.False(Mining.CanMine(log, pickaxe));
    }

    [Fact]
    public void UngatedBlocksAcceptAnyToolOrHand()
    {
        var dirt = BlockOf("dirt");
        Assert.True(Mining.CanMine(dirt, null));
        Assert.True(Mining.CanMine(dirt, ItemOf("primitive_pickaxe")));
        Assert.Equal(Mining.DefaultBlockDamage, Mining.HitDamage(dirt, null), precision: 5);
    }

    [Fact]
    public void HematiteNeedsALeadPickaxeWhereMalachiteTakesAnyPickaxe()
    {
        var hematite = BlockOf("hematite_ore");
        var malachite = BlockOf("malachite_ore");
        var primitive = ItemOf("primitive_pickaxe");
        var copper = ItemOf("copper_pickaxe");
        var lead = ItemOf("lead_pickaxe");

        // The primitive and copper pickaxes open malachite but whiff on hematite: iron needs lead or better
        // (PR-2)
        Assert.True(Mining.CanMine(malachite, primitive));
        Assert.True(Mining.CanMine(malachite, copper));
        Assert.False(Mining.CanMine(hematite, primitive));
        Assert.False(Mining.CanMine(hematite, copper));
        Assert.Equal(0f, Mining.HitDamage(hematite, copper), precision: 5);

        Assert.True(Mining.CanMine(hematite, lead));
        Assert.True(Mining.HitDamage(hematite, lead) > 0f);
        Assert.True(Mining.CanMine(hematite, ItemOf("bronze_pickaxe")));
        Assert.False(Mining.CanMine(hematite, null));

        // The gate only tightens: whatever mines hematite also mines malachite.
        Item?[] held =
        [
            primitive, copper, lead, ItemOf("bronze_pickaxe"), ItemOf("primitive_axe"), ItemOf("copper_axe"),
            ItemOf("bronze_axe"), null,
        ];
        foreach (var item in held.Where(item => Mining.CanMine(hematite, item)))
            Assert.True(Mining.CanMine(malachite, item));
    }

    [Fact]
    public void TinSitsBetweenThePrimitiveAndCopperToolsAndMinesItsOwnOre()
    {
        var tinOre = BlockOf("cassiterite_ore");
        var primitive = ItemOf("primitive_pickaxe");
        var tin = ItemOf("tin_pickaxe");
        var copper = ItemOf("copper_pickaxe");

        Assert.True(Mining.CanMine(tinOre, primitive));
        Assert.True(primitive.ToolPower < tin.ToolPower && tin.ToolPower < copper.ToolPower);
        Assert.True(ItemOf("tin_sword").EntityDamage < ItemOf("copper_sword").EntityDamage);
        Assert.True(ItemOf("copper_sword").EntityDamage < ItemOf("iron_sword").EntityDamage);
        Assert.False(Mining.CanMine(BlockOf("hematite_ore"), tin));
    }

    [Fact]
    public void BronzeOutranksCopperAndMinesWhatCopperMines()
    {
        var copper = ItemOf("copper_pickaxe");
        var bronze = ItemOf("bronze_pickaxe");

        Assert.True(bronze.ToolPower > copper.ToolPower);
        Assert.True(Mining.BlockDamage(bronze) > Mining.BlockDamage(copper));
        Assert.True(ItemOf("bronze_sword").EntityDamage > ItemOf("copper_sword").EntityDamage);
        Assert.True(ItemOf("bronze_axe").ToolPower > ItemOf("copper_axe").ToolPower);

        // A higher tier only widens the gate: every ore copper opens, bronze opens too.
        foreach (var ore in new[] { "malachite_ore", "cassiterite_ore", "hematite_ore" })
        {
            var block = BlockOf(ore);
            if (Mining.CanMine(block, copper))
                Assert.True(Mining.CanMine(block, bronze));
        }
    }

    [Fact]
    public void TheCaveOresGateByTheirDepth()
    {
        // Crystal and fungal sit above the magma-touched deep: copper opens them, the deep's cinnabar waits for iron.
        foreach (var ore in new[] { "amethyst_crystal", "jade_crystal" })
        {
            Assert.False(Mining.CanMine(BlockOf(ore), ItemOf("tin_pickaxe")), ore);
            Assert.True(Mining.CanMine(BlockOf(ore), ItemOf("copper_pickaxe")), ore);
        }

        var cinnabar = BlockOf("cinnabar_ore");
        Assert.False(Mining.CanMine(cinnabar, ItemOf("bronze_pickaxe")));
        Assert.True(Mining.CanMine(cinnabar, ItemOf("iron_pickaxe")));
        Assert.False(Mining.CanMine(cinnabar, null));
    }

    [Fact]
    public void IronOutranksBronzeAndMinesEverythingBronzeMines()
    {
        var bronze = ItemOf("bronze_pickaxe");
        var iron = ItemOf("iron_pickaxe");

        Assert.True(iron.ToolPower > bronze.ToolPower);
        Assert.True(Mining.BlockDamage(iron) > Mining.BlockDamage(bronze));
        Assert.True(iron.EntityDamage > bronze.EntityDamage);

        // The top tier only widens the gate, over every block, not just the ores
        foreach (var block in BlockType.Types.Values.Where(block => Mining.CanMine(block.Id, bronze)))
            Assert.True(Mining.CanMine(block.Id, iron), block.Name);
    }

    [Fact]
    public void VulcaniteOutranksIronAndMinesEverythingIronMines()
    {
        var iron = ItemOf("iron_pickaxe");
        var vulcanite = ItemOf("vulcanite_pickaxe");

        Assert.True(vulcanite.ToolPower > iron.ToolPower);
        Assert.True(Mining.BlockDamage(vulcanite) > Mining.BlockDamage(iron));
        Assert.True(vulcanite.EntityDamage > iron.EntityDamage);
        Assert.True(ItemOf("vulcanite_axe").ToolPower > ItemOf("iron_axe").ToolPower);
        Assert.True(ItemOf("bleeding_edge").EntityDamage > ItemOf("iron_sword").EntityDamage);

        // The tier above iron only widens the gate, over every block
        foreach (var block in BlockType.Types.Values.Where(block => Mining.CanMine(block.Id, iron)))
            Assert.True(Mining.CanMine(block.Id, vulcanite), block.Name);
    }

    [Fact]
    public void VulcaniteOreNeedsTheIronPickaxeAndOutlastsTheBasaltItVeins()
    {
        var ore = ContentRegistry.RequireBlock("vulcanite_ore");
        Assert.False(Mining.CanMine(ore.Id, ItemOf("bronze_pickaxe")));
        Assert.True(Mining.CanMine(ore.Id, ItemOf("iron_pickaxe")));
        Assert.True(Mining.CanMine(ore.Id, ItemOf("vulcanite_pickaxe")));
        Assert.False(Mining.CanMine(ore.Id, null));
        Assert.True(ore.Hardness > ContentRegistry.RequireBlock("basalt").Hardness);
    }

    [Fact]
    public void FluidCellsRefuseEveryTool()
    {
        var water = BlockOf("water");
        Assert.False(Mining.CanMine(water, ItemOf("primitive_pickaxe")));
        Assert.False(Mining.CanMine(water, null));
        Assert.Equal(0f, Mining.HitDamage(water, ItemOf("primitive_pickaxe")), precision: 5);
        Assert.Equal(0f, Mining.HitDamage(water, null), precision: 5);
    }

    [Fact]
    public void PowerThresholdsAreInclusive()
    {
        Assert.True(Mining.MeetsRequired(1f, 1f));
        Assert.True(Mining.MeetsRequired(1.5f, 1f));
        Assert.False(Mining.MeetsRequired(0.99f, 1f));
        Assert.True(Mining.MeetsRequired(0f, 0f));
    }

    [Fact]
    public void ThinWoodIsPunchableButNeverYieldsALog()
    {
        var gated = BlockType.Types.Values.Where(t => BlockType.IsTreeWood(t.Id) && t.RequiresTool).ToList();
        Assert.NotEmpty(gated);
        foreach (var wood in gated)
        {
            Assert.True(wood.HandMaxThickness >= 0, wood.Name);
            for (var t = 0; t <= WoodState.MaxThickness; t++)
            {
                var state = WoodState.Encode(t, 0, false);
                var thin = t <= wood.HandMaxThickness;
                Assert.Equal(thin, Mining.CanMine(wood.Id, null, state));
                Assert.Equal(thin, Mining.HitDamage(wood.Id, null, state) > 0f);
                // Whatever a hand may punch must not drop the log itself
                if (thin) Assert.False(WoodLootBand.Select(wood.WoodLootBands, t).Self, $"{wood.Name} thickness {t}");
            }

            // Placed (detached) wood is a full cube and keeps the axe gate
            Assert.False(Mining.CanMine(wood.Id, null, WoodState.Detached));
            Assert.False(Mining.CanMine(wood.Id, null));
        }
    }

    [Fact]
    public void ThinnerWoodIsSofter()
    {
        var woods = BlockType.Types.Values.Where(t => BlockType.IsTreeWood(t.Id)).ToList();
        Assert.NotEmpty(woods);
        foreach (var wood in woods)
        {
            // Hardness never drops as the wood thickens, whatever the parent direction says,
            // and only the full cube carries the block's whole hardness
            for (var parent = 0; parent < WoodState.ParentDetached; parent++)
            {
                var previous = 0f;
                for (var t = 0; t <= WoodState.MaxThickness; t++)
                {
                    var hardness = Mining.HardnessOf(wood.Id, WoodState.Encode(t, parent, false));
                    Assert.True(hardness >= previous, $"{wood.Name} softens from thickness {t - 1} to {t}");
                    previous = hardness;
                }
            }

            Assert.Equal(wood.Hardness, Mining.HardnessOf(wood.Id, WoodState.Encode(WoodState.FullCube, 0, false)), precision: 4);
            Assert.Equal(wood.Hardness, Mining.HardnessOf(wood.Id, WoodState.Detached), precision: 4);
        }

        // Anything that is not tree wood ignores the state byte
        var stone = ContentRegistry.RequireBlock("stone");
        for (var state = 0; state < 256; state += 17)
            Assert.Equal(stone.Hardness, Mining.HardnessOf(stone.Id, (byte)state), precision: 5);
    }

    [Fact]
    public void WeaponsHitHarderThanFistsWithTheBladeOnTop()
    {
        var bareHand = Mining.EntityDamage(null);
        Assert.Equal(Mining.DefaultEntityDamage, bareHand, precision: 5);
        Assert.Equal(bareHand, ItemOf("flint").EntityDamage, precision: 5);
        Assert.Equal((int)bareHand, Combat.PunchDamage(null));

        var primitive = ItemOf("primitive_pickaxe").EntityDamage;
        var copper = ItemOf("copper_pickaxe").EntityDamage;
        var blade = ItemOf("obsidian_dagger").EntityDamage;
        Assert.True(primitive > bareHand);
        Assert.True(copper > primitive);
        Assert.True(blade >= copper);

        Assert.Equal((int)primitive, Combat.PunchDamage(ItemOf("primitive_pickaxe")));
        Assert.Equal((int)copper, Combat.PunchDamage(ItemOf("copper_pickaxe")));
        Assert.Equal((int)blade, Combat.PunchDamage(ItemOf("obsidian_dagger")));
    }

    [Fact]
    public void DamageComesFromTheItemWhilePowerOnlyGates()
    {
        var pickaxe = ItemOf("primitive_pickaxe");
        Assert.Equal(pickaxe.BlockDamage, Mining.BlockDamage(pickaxe), precision: 5);
        Assert.True(Mining.BlockDamage(ItemOf("copper_pickaxe")) > Mining.BlockDamage(pickaxe));
        Assert.Equal(Mining.DefaultBlockDamage, Mining.BlockDamage(ItemOf("flint")), precision: 5);
        Assert.Equal(Mining.DefaultBlockDamage, Mining.BlockDamage(null), precision: 5);

        Assert.Equal(Mining.BlockDamage(pickaxe), Mining.HitDamage(BlockOf("stone"), pickaxe), precision: 5);
        Assert.Equal(0f, Mining.HitDamage(BlockOf("stone"), ItemOf("primitive_axe")), precision: 5);
        Assert.Equal(Mining.DefaultBlockDamage, Mining.HitDamage(BlockOf("dirt"), null), precision: 5);
    }
}
