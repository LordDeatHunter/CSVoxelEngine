using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// No dead ends, walked from an empty pack: every way the shipped content makes an item (crafting at its station and
/// upgrade, the work stations with their tool, second input and collect item, quenching, the quern, the spring coiler
/// and the cutter, the kiln's bake,
/// melting and alloying, tapping a tree's sap into a vessel, casting, the bloomery, the smeltery's carburizer, the
/// barrel's recipes) and every loot table
/// that drops one, each table at the zone of the ladder it is found in (0 spawn ... 8 the sky). A furnace built around a found part (the multiblock and carburizer
/// fittings) opens only once that part is reached. Every item a recipe makes is reachable; copper, tin and lead are
/// open from the start; the furnace that alloys bronze waits for the tower along the intended road (bronze found
/// ready-made in a ruin is loot, and melting it down is fair); and each gated metal is reachable by the zone its kit is
/// made for. Plates (the <c>metal_plates</c> tag) are the sheet metal of machinery: every machine, told by its own block
/// data, is built from one, nothing on the way to a plate takes a plate, the first power's plates are of a metal open
/// from the start, and the trip hammer stands by the iron stage.
/// </summary>
public sealed class ProgressionReachabilityTests
{
    public ProgressionReachabilityTests() => TestContent.EnsureLoaded();

    private const int Unreached = int.MaxValue;

    // The zone each table that matters to the ladder is found in; any other table counts as spawn's (zone 0). Every table
    // that drops a station fitting must be listed (EveryFittingIsFoundOnlyInAZonedTable).
    private static readonly Dictionary<string, int> TableZones = new(StringComparer.Ordinal)
    {
        ["hideout_stash"] = 0,
        ["tower_treasure"] = 2,
        ["skeleton_king"] = 2,
        ["ruin_underground_jungle"] = 4,
        ["trex"] = 4,
        ["centipede"] = 4,
        ["forge_vault"] = 4,
        ["pyramid_treasury"] = 3,
        ["garden_room"] = 8,
        ["garden_treasury"] = 8,
    };

    // A lucky find off the intended road: an early crucible from a goblin stash
    private static readonly string[] Luck = ["hideout_stash"];

    private const int TowerZone = 2;

    // The zone each gated metal's kit is made for: bronze the pyramid, iron the frost lands
    // (with the centipede set), steel hell
    private static readonly (string Metal, int Zone)[] KitZones = [("bronze_ingot", 3), ("bloom", 5), ("steel_bloom", 6)];

    [Fact]
    public void EveryItemARecipeMakesIsReachableFromAnEmptyPack()
    {
        var (zones, _) = Walk(skip: []);
        var unreached = Made().Where(id => zones.GetValueOrDefault(id, Unreached) == Unreached)
            .Select(id => ItemRegistry.TryGet(id)?.Name ?? BlockType.ById[id]?.Name ?? id.ToString()).ToList();
        Assert.True(unreached.Count == 0, "unreachable: " + string.Join(", ", unreached));
    }

    [Fact]
    public void EveryFittingIsFoundOnlyInAZonedTable()
    {
        var fittings = Fittings().ToList();
        Assert.NotEmpty(fittings);
        foreach (var part in fittings)
        {
            Assert.Null(ContentRegistry.RecipeForResult(part));
            Assert.Null(ContentRegistry.WorkRecipeForResult(part));
            var tables = ContentRegistry.LootTables.Values.Where(t => Drops(t, part)).ToList();
            Assert.NotEmpty(tables);
            Assert.All(tables, t => Assert.True(TableZones.ContainsKey(t.Name), $"{t.Name} drops a station part but has no zone"));
        }
    }

    [Fact]
    public void CopperTinAndLeadAreOpenFromTheStartAndBronzeWaitsForTheTower()
    {
        var (road, molten) = Walk(skip: Luck);
        foreach (var name in new[] { "copper", "tin", "lead" })
            Assert.Equal(0, molten[ContentRegistry.MoltenMaterialByName(name)!.Id]);
        // Bronze is alloyed only in a furnace that can alloy, and none stands before the tower (melting down found
        // bronze is fair)
        var alloyers = BlockType.Types.Values.Where(t => t.Kiln is { CanAlloy: true }).ToList();
        Assert.NotEmpty(alloyers);
        Assert.All(alloyers, t => Assert.True(road.GetValueOrDefault(t.Id, Unreached) >= TowerZone, $"{t.Name} before the tower"));
        // The kit the tower is made for needs no bronze
        foreach (var name in new[] { "leather_cap", "leather_tunic", "leather_pants", "leather_boots", "leather_gloves", "obsidian_dagger" })
            Assert.True(road[ContentRegistry.RequireItem(name).Id] < TowerZone, $"{name} waits for the tower");
    }

    [Fact]
    public void EachGatedMetalIsReachableByItsKitsZoneAndInLadderOrder()
    {
        var (road, _) = Walk(skip: Luck);
        var previous = 0;
        foreach (var (metal, zone) in KitZones)
        {
            var reached = road[ContentRegistry.RequireItem(metal).Id];
            Assert.True(reached <= zone, $"{metal} first at zone {reached}, its kit is for zone {zone}");
            Assert.True(reached >= previous, $"{metal} comes before the metal below it");
            previous = reached;
        }
        // Every part is found by the zone of the metal it opens: the metal is never reachable before its part
        foreach (var part in Fittings())
            Assert.True(road.GetValueOrDefault(part, Unreached) <= KitZones.Max(k => k.Zone),
                $"{ItemRegistry.TryGet(part)?.Name} is found past every gated metal's zone");
    }

    [Fact]
    public void EveryMachineIsBuiltFromAMetalPlate()
    {
        var recipes = Machinery().Select(ContentRegistry.RecipeForResult).OfType<CraftingRecipe>().ToList();
        Assert.NotEmpty(recipes);
        Assert.All(recipes, r => Assert.True(r.Ingredients.Any(TakesAPlate), $"{r.Name} is built without a metal plate"));
    }

    [Fact]
    public void NothingOnTheWayToAPlateTakesAPlate()
    {
        // Every plate is reached exactly as early with every plate-built recipe struck out: the anvil, the hammers, the
        // furnaces and the molds stand without one
        var (full, _) = Walk(skip: []);
        var (bare, _) = Walk(skip: [], without: r => r.Ingredients.Any(TakesAPlate));
        var plates = ContentRegistry.Tags[Plates];
        Assert.NotEmpty(plates);
        foreach (var plate in plates)
        {
            Assert.True(full.ContainsKey(plate), $"{ItemRegistry.TryGet(plate)?.Name} is never reached");
            Assert.Equal(full[plate], bare.GetValueOrDefault(plate, Unreached));
        }
    }

    [Fact]
    public void TheFirstPowersPlatesAreOfAMetalOpenFromTheStartAndTheTripHammerStandsByTheIronStage()
    {
        var (road, molten) = Walk(skip: Luck);
        var alloys = ContentRegistry.AlloyRecipes.Select(a => a.ResultId).ToHashSet();
        var first = BlockType.Types.Values
            .Where(t => t is { HasItem: true, Power.Kind: PowerKind.Crank or PowerKind.WaterWheel }).ToList();
        Assert.NotEmpty(first);
        foreach (var source in first)
        {
            var plates = ContentRegistry.RecipeForResult(source.Id)!.Ingredients.Where(TakesAPlate)
                .SelectMany(i => i.AcceptedIds).ToList();
            Assert.NotEmpty(plates);
            foreach (var plate in plates)
            {
                // The plate's metal: what its ingot is cast from
                var ingot = ContentRegistry.WorkRecipeForResult(plate)!.InputId;
                var cast = ContentRegistry.CastRecipesList.Single(c => c.ResultId == ingot);
                Assert.DoesNotContain(cast.MaterialId, alloys);
                Assert.Equal(0, molten[cast.MaterialId]);
            }
        }

        var iron = KitZones.Single(k => k.Metal == "bloom").Zone;
        var hammers = BlockType.Types.Values.Where(t => t.Power?.Machine == MachineKind.Hammer).ToList();
        Assert.NotEmpty(hammers);
        Assert.All(hammers, t => Assert.True(road.GetValueOrDefault(t.Id, Unreached) <= iron, $"{t.Name} waits past the iron stage"));
    }

    private const string Plates = "metal_plates";

    private static bool TakesAPlate(CraftingRecipe.Ingredient ingredient) =>
        ingredient.AcceptedIds.Any(id => ContentRegistry.IsInTag(Plates, id));

    // Machinery by its own block data, as the item it is built as: whatever turns or is turned (every power block but
    // the plain shaft), a pipe or a pipe's outlet, an arcana work and a boiler; a structure counts as the blocks it is
    // built of
    private static IEnumerable<ushort> Machinery() => BlockType.Types.Values
        .Where(t => t.Power is { Kind: not PowerKind.Shaft } || t.Pipe != PipeKind.None || t.FluidOutlet
            || t.ArcanaWork != null || t.Kiln is { Boiler: true })
        .SelectMany(t => t.Multiblock?.Materials.Select(m => m.Id) ?? [t.Id]).Distinct();

    private static IEnumerable<ushort> Fittings() => BlockType.Types.Values
        .SelectMany(t => new[] { t.MultiblockFitting?.ItemId ?? 0, t.Kiln?.Carburize?.Fitting?.ItemId ?? 0 })
        .Where(id => id != 0).Distinct();

    private static bool Drops(LootTable table, ushort id) =>
        table.AllEntries().Any(e => e.Item == id || (e.Nested != null && Drops(e.Nested, id)));

    private static IEnumerable<ushort> Entries(LootTable table) =>
        table.AllEntries().SelectMany(e => e.Nested != null ? Entries(e.Nested) : e.IsEmpty ? [] : [e.Item]);

    // Everything a modelled process makes
    private static HashSet<ushort> Made()
    {
        var made = new HashSet<ushort>();
        made.UnionWith(ContentRegistry.CraftingRecipes.Select(r => r.ResultId));
        made.UnionWith(ContentRegistry.AssemblyRecipes.Select(r => r.ResultId));
        made.UnionWith(ContentRegistry.WorkRecipes.Select(r => r.ResultId));
        made.UnionWith(ContentRegistry.WorkRecipes.Where(r => r.ByproductId != 0).Select(r => r.ByproductId));
        made.UnionWith(ContentRegistry.QuenchRecipes.Select(r => r.ResultId));
        made.UnionWith(ContentRegistry.CrushRecipes.SelectMany(r => r.Outputs.Select(o => o.Id)));
        made.UnionWith(ContentRegistry.CoilRecipes.Concat(ContentRegistry.CutterRecipes)
            .Concat(ContentRegistry.HandStationRecipes(HandStationKind.Spin))
            .Concat(ContentRegistry.HandStationRecipes(HandStationKind.Weave)).Select(r => r.ResultId));
        made.UnionWith(ContentRegistry.BakeRecipes.Select(r => r.ResultId));
        made.UnionWith(ContentRegistry.DryBurnRecipes.Select(r => r.ResultId));
        made.UnionWith(ContentRegistry.BarrelRecipes.Where(r => r.ResultId != 0).Select(r => r.ResultId));
        made.UnionWith(ItemRegistry.All.Where(i => i.LiquidId != 0).Select(i => i.Id));
        made.UnionWith(ContentRegistry.CastRecipesList.Select(r => r.ResultId));
        foreach (var type in BlockType.Types.Values)
        {
            if (type.Bloomery is { } bloomery) made.Add(bloomery.BloomId);
            if (type.Kiln?.Carburize is { } carburize) made.Add(carburize.ResultId);
            if (type.Drying is { } drying) made.UnionWith(drying.Recipes.Select(r => r.ResultId));
            if (type.Multiblock != null) made.Add(type.Id);
            if (type.StageWork is { GivesId: not 0 } work) made.Add(work.GivesId);
        }
        return made;
    }

    /// <summary>The first zone each item and each molten metal is reached at (absent: never), skipping the named
    /// tables and the crafting recipes <paramref name="without"/> strikes out.</summary>
    private static (Dictionary<ushort, int> Items, Dictionary<byte, int> Molten) Walk(string[] skip,
        Func<CraftingRecipe, bool>? without = null)
    {
        var zone = new Dictionary<ushort, int>();
        var molten = new Dictionary<byte, int>();
        int Z(ushort id) => id == 0 ? 0 : zone.GetValueOrDefault(id, Unreached);
        int M(byte material) => molten.GetValueOrDefault(material, Unreached);
        int Max(params int[] values) => values.Max();
        int AnyOf(IEnumerable<ushort> ids) => ids.Select(Z).DefaultIfEmpty(Unreached).Min();
        bool grew;
        bool Offer(ushort id, int at)
        {
            if (at == Unreached || at >= Z(id)) return false;
            zone[id] = at;
            return true;
        }
        bool OfferMolten(byte material, int at)
        {
            if (at == Unreached || at >= M(material)) return false;
            molten[material] = at;
            return true;
        }

        // Raw: what no modelled process makes and no table drops (wood, stone, food, a machine's output) is at hand
        var made = Made();
        var dropped = ContentRegistry.LootTables.Values.SelectMany(Entries).ToHashSet();
        foreach (var id in ContentRegistry.ItemIds.Values.Concat(ContentRegistry.BlockIds.Values))
            if (!made.Contains(id) && !dropped.Contains(id)) zone[id] = 0;
        foreach (var table in ContentRegistry.LootTables.Values.Where(t => !skip.Contains(t.Name)))
        foreach (var id in Entries(table))
            Offer(id, TableZones.GetValueOrDefault(table.Name, 0));

        var blocks = BlockType.Types.Values.ToList();
        var fuel = ItemRegistry.All.Where(i => i.FuelSeconds > 0f).Select(i => i.Id).ToList();
        var bellows = ContentRegistry.RequireBlock("bellows").Id;
        var tappers = ItemRegistry.All.Where(i => i.UseAction == ItemUseAction.TapSap).Select(i => i.Id).ToList();
        var vessels = ItemRegistry.All.Where(i => i.CrucibleCapacityMl > 0 || i.LiquidForms.Count > 0).Select(i => i.Id).ToList();
        do
        {
            grew = false;
            // A structure stands once every block it is built of and its found part are reached
            foreach (var type in blocks.Where(t => t.Multiblock != null))
                grew |= Offer(type.Id, Max(type.Multiblock!.Materials.Max(m => Z(m.Id)), Z(type.MultiblockFitting?.ItemId ?? 0)));

            var melter = AnyOf(blocks.Where(t => t.Kiln is { Boiler: false } k && (k.IsVessel || k.HoldsCrucible)).Select(t => t.Id));
            var alloyer = AnyOf(blocks.Where(t => t.Kiln is { CanAlloy: true }).Select(t => t.Id));
            var baker = AnyOf(blocks.Where(t => t.Kiln is { BakeCap: > 0 }).Select(t => t.Id));

            foreach (var recipe in ContentRegistry.CraftingRecipes)
            {
                if (without?.Invoke(recipe) == true) continue;
                var at = recipe.Ingredients.Select(i => AnyOf(i.AcceptedIds)).DefaultIfEmpty(0).Max();
                if (recipe.NeedsStation) at = Max(at, Z(recipe.StationId));
                if (recipe.Upgrade is { } upgrade)
                    at = Max(at, upgrade.ItemId != 0 ? Z(upgrade.ItemId) : AnyOf(ContentRegistry.Tags.GetValueOrDefault(upgrade.Tag!) ?? []));
                grew |= Offer(recipe.ResultId, at);
            }
            foreach (var recipe in ContentRegistry.WorkRecipes)
            {
                var station = blocks.Where(t => t.WorkStation?.Recipes == recipe.Station)
                    .Select(t => Max(Z(t.Id), t.WorkStation!.ToolTag is { } tag ? AnyOf(ContentRegistry.Tags[tag]) : 0))
                    .DefaultIfEmpty(Unreached).Min();
                var at = Max(station, Z(recipe.InputId), Z(recipe.ExtraId));
                grew |= Offer(recipe.ResultId, at);
                if (recipe.ByproductId != 0) grew |= Offer(recipe.ByproductId, at);
            }
            foreach (var recipe in ContentRegistry.QuenchRecipes)
                grew |= Offer(recipe.ResultId, Z(recipe.InputId));
            // A mix is worked only by a powered crusher; a plain crush by hand too
            var crusher = AnyOf(blocks.Where(t => t.Power?.Machine == MachineKind.Crush).Select(t => t.Id));
            foreach (var recipe in ContentRegistry.CrushRecipes)
            {
                var at = recipe.Ingredients.Select(i => Z(i.Id)).Max();
                if (recipe.MachineOnly) at = Max(at, crusher);
                foreach (var (id, _) in recipe.Outputs)
                    grew |= Offer(id, at);
            }
            foreach (var (kind, recipes) in new[]
                         { (MachineKind.Coil, ContentRegistry.CoilRecipes), (MachineKind.Cut, ContentRegistry.CutterRecipes) })
            {
                var machine = AnyOf(blocks.Where(t => t.Power?.Machine == kind).Select(t => t.Id));
                foreach (var recipe in recipes)
                    grew |= Offer(recipe.ResultId, Max(machine, Z(recipe.InputId)));
            }
            foreach (var kind in new[] { HandStationKind.Spin, HandStationKind.Weave })
            {
                var station = AnyOf(blocks.Where(t => t.HandStation == kind).Select(t => t.Id));
                foreach (var recipe in ContentRegistry.HandStationRecipes(kind))
                    grew |= Offer(recipe.ResultId, Max(station, Z(recipe.InputId)));
            }
            var assembler = AnyOf(blocks.Where(t => t.Power?.Machine == MachineKind.Assemble).Select(t => t.Id));
            foreach (var recipe in ContentRegistry.AssemblyRecipes)
                grew |= Offer(recipe.ResultId, recipe.Ingredients.Select(i => AnyOf(i.AcceptedIds)).Append(assembler).Max());
            foreach (var recipe in ContentRegistry.BakeRecipes)
                grew |= Offer(recipe.ResultId, Max(baker, Z(recipe.InputId)));
            var ovens = blocks.Where(t => t.CokeOven != null).ToList();
            var oven = AnyOf(ovens.Select(t => t.Id));
            foreach (var recipe in ContentRegistry.DryBurnRecipes)
            {
                var at = Max(oven, Z(recipe.InputId));
                grew |= Offer(recipe.ResultId, at);
                // What it sweats out is drawn with an empty bucket
                foreach (var bucket in ItemRegistry.All.Where(i => recipe.LiquidMl > 0 && i.LiquidId != 0 && ovens.Any(o => o.CokeOven!.LiquidId == i.LiquidId)))
                    grew |= Offer(bucket.Id, Max(at, Z(bucket.LiquidEmptiedId)));
            }
            foreach (var recipe in ContentRegistry.MeltRecipes)
                grew |= OfferMolten(recipe.MaterialId, Max(melter, Z(recipe.InputId)));
            foreach (var alloy in ContentRegistry.AlloyRecipes)
                grew |= OfferMolten(alloy.ResultId, alloy.Parts.Select(p => M(p.MaterialId)).Append(alloyer).Max());
            // A tree's sap is drained from its wood with an extractor in hand and a vessel in the offhand
            foreach (var type in blocks.Where(t => t.TapHole != null))
                grew |= OfferMolten(type.TapHole!.MaterialId, Max(Z(type.Id), AnyOf(tappers), AnyOf(vessels)));
            // An animal is milked into a vessel; what it takes to tame one is at hand
            foreach (var type in VoxelEngine.Entities.EntityRegistry.ByName.Values.Where(t => t is { Milk: not null, Tame: not null }))
                grew |= OfferMolten(type.Milk!.MaterialId, AnyOf(vessels));
            foreach (var type in blocks.Where(t => t.StageWork != null))
            {
                var work = type.StageWork!;
                if (work.GivesId != 0) grew |= Offer(work.GivesId, Max(Z(type.Id), AnyOf(ContentRegistry.Tags[work.ToolTag])));
            }
            foreach (var cast in ContentRegistry.CastRecipesList)
                grew |= Offer(cast.ResultId, Max(Z(cast.MoldId), M(cast.MaterialId)));
            foreach (var type in blocks)
            {
                if (type.Bloomery is { } bloomery)
                    grew |= Offer(bloomery.BloomId, Max(Z(type.Id), Z(bloomery.OreId), Z(bellows), AnyOf(fuel)));
                if (type.Kiln?.Carburize is { } carburize)
                    grew |= Offer(carburize.ResultId, Max(Z(type.Id), Z(carburize.InputId), Z(carburize.CarburizerId),
                        Z(carburize.Fitting?.ItemId ?? 0), Z(bellows), AnyOf(fuel)));
                if (type.Barrel != null)
                    foreach (var soak in ContentRegistry.BarrelRecipes)
                    {
                        var liquid = soak.Liquid.MaterialId != 0 ? M(soak.Liquid.MaterialId)
                            : AnyOf(ItemRegistry.All.Where(i => i.UseAction == ItemUseAction.PlaceFluid && i.UseFluidId == soak.Liquid.FluidId).Select(i => i.Id));
                        var at = Max(Z(type.Id), Z(soak.InputId), liquid);
                        grew |= soak.ResultId != 0 ? Offer(soak.ResultId, at) : OfferMolten(soak.ResultLiquid.MaterialId, at);
                    }
                if (type.Drying is { } drying)
                    foreach (var dries in drying.Recipes)
                        grew |= Offer(dries.ResultId, Max(Z(type.Id), Z(dries.InputId), Z(dries.CatalystId)));
            }
        } while (grew);
        return (zone, molten);
    }
}
