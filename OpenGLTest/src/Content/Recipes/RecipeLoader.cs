using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Stations;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Interaction.Planning;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.Saves;

namespace VoxelEngine.Content.Recipes;

/// <summary>Loads <c>data/recipes</c> (crafting), <c>recipes/assemble</c>, <c>recipes/cook</c>, <c>recipes/bake</c>, <c>recipes/crush</c>, <c>recipes/quench</c>, <c>data/molten</c>, <c>recipes/melt</c>, <c>recipes/cast</c>, <c>recipes/alloy</c> and <c>recipes/forge</c> into the compiled lists <see cref="ContentRegistry"/> serves; a missing folder is no recipes.</summary>
internal static class RecipeLoader
{
    /// <summary>Loads the crafting recipes (<c>data/recipes</c>) or, in the same schema, what only an assembler makes
    /// (<c>recipes/assemble</c>) into <paramref name="target"/>.</summary>
    internal static void LoadRecipes(string folder, List<CraftingRecipe> target)
    {
        StationUpgradeParser.ValidateTags();
        if (!Directory.Exists(folder)) return;
        foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
            target.Add(CompileRecipe(name, ContentFiles.ReadJson<RecipeDefinition>(path), path));
    }

    /// <summary>Loads campfire (<c>recipes/cook</c>) or kiln bake (<c>recipes/bake</c>) recipes, which share one schema,
    /// into <paramref name="target"/>; <paramref name="kind"/> names them in errors.</summary>
    internal static void LoadCookRecipes(string folder, List<CookRecipe> target, string kind)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
        {
            var definition = ContentFiles.ReadJson<CookRecipeDefinition>(path);
            foreach (var inputId in CookInputs(definition, path, kind))
                target.Add(CompileCookRecipe(name, definition, inputId, path, target, kind));
        }
    }

    /// <summary>Gives the kiln's bake chamber every campfire recipe whose input no <c>recipes/bake</c> file takes, a
    /// little quicker (<see cref="KilnConfig.CampfireTimeShare"/>): whatever cooks on a campfire bakes in a kiln.</summary>
    internal static void BakeWhatCampfiresCook()
    {
        foreach (var cook in ContentRegistry.CookRecipes)
            if (ContentRegistry.BakeRecipeForInput(cook.InputId) == null)
                ContentRegistry.BakeRecipes.Add(new CookRecipe(cook.Name, cook.InputId, cook.ResultId, cook.ResultCount,
                    cook.CookSeconds * KilnConfig.CampfireTimeShare));
    }

    // The inputs a cook or bake recipe stands for: its one input, or every member of its tag
    private static IEnumerable<ushort> CookInputs(CookRecipeDefinition definition, string path, string kind)
    {
        if (definition.Tag != null && definition.Input != null)
            throw new InvalidOperationException(
                $"{kind} recipe '{path}' names both input '{definition.Input}' and tag '{definition.Tag}'; a recipe takes one or the other.");
        if (definition.Tag != null) return TagMembers(definition.Tag, path, kind);
        if (definition.Input == null || !ContentFiles.TryResolve(definition.Input, out var inputId))
            throw new InvalidOperationException(
                $"{kind} recipe '{path}' names input '{definition.Input}', which is not a registered block or item.");
        return [inputId];
    }

    private static IEnumerable<ushort> TagMembers(string tag, string path, string kind)
    {
        if (!ContentRegistry.Tags.TryGetValue(tag, out var members) || members.Count == 0)
            throw new InvalidOperationException($"{kind} recipe '{path}' names tag '{tag}', which has no loaded members.");
        return members.OrderBy(id => id);
    }

    /// <summary>Loads quern (<c>recipes/crush</c>), water quench (<c>recipes/quench</c>), sawmill (<c>recipes/saw</c>), ore
    /// washer (<c>recipes/wash</c>), spring coiler (<c>recipes/coil</c>) or cutter (<c>recipes/cutter</c>) recipes, which share
    /// one schema, into <paramref name="target"/>; <paramref name="kind"/> names them in errors.</summary>
    internal static void LoadCrushRecipes(string folder, List<CrushRecipe> target, string kind)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
        {
            var definition = ContentFiles.ReadJson<CrushRecipeDefinition>(path);
            // A machine saves the recipe it is set to by name, so each member's has one of its own
            foreach (var ingredients in CrushInputs(definition, path, kind))
                target.Add(CompileCrushRecipe(definition.Tag == null ? name : $"{name}:{SaveNames.NameOf(ingredients[0].Id)}", definition, ingredients, path, target, kind));
        }
    }

    // What each recipe of the file takes: one recipe, or one for every member of its tag
    private static IEnumerable<List<(ushort Id, int Count)>> CrushInputs(CrushRecipeDefinition definition, string path, string kind)
    {
        if (definition.Tag == null) return [CompileCrushIngredients(definition, path, kind)];
        if (kind != "Crush" || definition.Input != null || definition.Ingredients != null)
            throw new InvalidOperationException($"{kind} recipe '{path}' names a tag; only a crush recipe may, in place of its input and ingredients.");
        return TagMembers(definition.Tag, path, kind).Select(id => new List<(ushort Id, int Count)> { (id, 1) });
    }

    internal static void LoadMoltenMaterials(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
        {
            var definition = ContentFiles.ReadJson<MoltenMaterialDefinition>(path);
            ContentRegistry.MoltenMaterialsList.Add(CompileMoltenMaterial(name, definition, path));
            if (definition.Spritesheet != null)
                TextureSheetRegistry.Add(BlockSchemaParser.ParseSpritesheet(definition.Spritesheet, path));
        }
    }

    internal static void LoadMeltRecipes(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
            ContentRegistry.MeltRecipes.Add(CompileMeltRecipe(name, ContentFiles.ReadJson<MeltRecipeDefinition>(path), path));
    }

    internal static void LoadCastRecipes(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
            ContentRegistry.CastRecipes.Add(CompileCastRecipe(name, ContentFiles.ReadJson<CastRecipeDefinition>(path), path));
    }

    internal static void LoadAlloyRecipes(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
            ContentRegistry.AlloyRecipesList.Add(CompileAlloyRecipe(ContentFiles.ReadJson<AlloyRecipeDefinition>(path), path, name));
    }

    /// <summary>
    /// Loads the work recipes of every work station kind the blocks declare: each distinct
    /// <see cref="Stations.WorkStationProfile.Recipes"/> folder under <paramref name="recipesRoot"/> (a missing folder is
    /// no recipes). Also refuses a station whose tool, or a kiln or bloomery whose fuels, names no loaded tag, so a typo
    /// never leaves a station no tool works or a hearth nothing burns in, and a recipe folder some stations keep as a
    /// pool and others do not (<see cref="CheckPoolStation"/> holds a pool folder's recipes to one input).
    /// Runs after the blocks and the tags.
    /// </summary>
    internal static void LoadWorkRecipes(string recipesRoot)
    {
        var folders = new SortedSet<string>(StringComparer.Ordinal);
        var plain = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in BlockType.Types.Values)
        {
            if (type.WorkStation is not { } station) continue;
            if (station.ToolTag != null && !ContentRegistry.Tags.ContainsKey(station.ToolTag))
                throw new InvalidOperationException(
                    $"Block '{type.Name}' has workstation tool '{station.ToolTag}', which is not a loaded tag.");
            folders.Add(station.Recipes);
            (station.Pool ? ContentRegistry.PoolStations : plain).Add(station.Recipes);
            if (ContentRegistry.PoolStations.Overlaps(plain))
                throw new InvalidOperationException(
                    $"Block '{type.Name}' shares workstation recipes '{station.Recipes}' with a station that differs on pool.");
        }
        foreach (var type in BlockType.Types.Values)
        {
            var fuelTag = type.Kiln?.FuelTag ?? type.Bloomery?.FuelTag;
            if (fuelTag != null && !ContentRegistry.Tags.ContainsKey(fuelTag))
                throw new InvalidOperationException($"Block '{type.Name}' burns fuels '{fuelTag}', which is not a loaded tag.");
        }

        foreach (var station in folders)
        {
            var folder = Path.Combine(recipesRoot, station);
            if (!Directory.Exists(folder)) continue;
            foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
                ContentRegistry.WorkRecipesList.Add(
                    CompileWorkRecipe(name, station, ContentFiles.ReadJson<WorkRecipeDefinition>(path), path));
            if (ContentRegistry.IsPoolStation(station)) CheckPoolStation(station);
        }
    }

    /// <summary>
    /// Refuses a pool folder (<see cref="Stations.WorkStationProfile.Pool"/>) whose recipes do not all take the same
    /// input, make one result and leave no byproduct: the pool is one material, and a result put
    /// back on the station returns exactly its recipe's cost.
    /// </summary>
    private static void CheckPoolStation(string station)
    {
        ushort input = 0;
        foreach (var recipe in ContentRegistry.WorkRecipesList)
        {
            if (recipe.Station != station) continue;
            if (input == 0) input = recipe.InputId;
            if (recipe.InputId != input || recipe.ResultCount != 1 || recipe.ByproductId != 0
                || recipe.ExtraId != 0)
                throw new InvalidOperationException(
                    $"Work recipe '{recipe.Name}' of pool station '{station}' must take the folder's one input and make one result, with no byproduct or extra.");
        }
    }

    /// <summary>
    /// Compiles one work recipe of <paramref name="station"/>: a registered input taken 1..<see cref="MaxWorkInputCount"/>
    /// at a time, a registered result other than the input, made 1 or more at a time in 1..<see cref="MaxWorkHits"/>
    /// hits, an optional registered byproduct, and one recipe per
    /// result across every station (a pick names its recipe by the result). Every error names <paramref name="path"/>.
    /// </summary>
    private static WorkRecipe CompileWorkRecipe(string name, string station, WorkRecipeDefinition definition, string path)
    {
        if (definition.Input == null || !ContentFiles.TryResolve(definition.Input, out var inputId))
            throw new InvalidOperationException(
                $"Work recipe '{path}' names input '{definition.Input}', which is not a registered block or item.");
        var inputCount = definition.InputCount ?? 0;
        if (inputCount is < 1 or > MaxWorkInputCount)
            throw new InvalidOperationException(
                $"Work recipe '{path}' has inputCount {definition.InputCount}; expected 1..{MaxWorkInputCount}.");
        if (definition.Result == null || !ContentFiles.TryResolve(definition.Result, out var resultId))
            throw new InvalidOperationException(
                $"Work recipe '{path}' names result '{definition.Result}', which is not a registered block or item.");
        if (resultId == inputId)
            throw new InvalidOperationException($"Work recipe '{path}' works its input into itself.");
        var resultCount = definition.Count ?? 1;
        if (resultCount <= 0)
            throw new InvalidOperationException($"Work recipe '{path}' has count {resultCount}; expected 1 or more.");
        if (ContentRegistry.WorkRecipeForResult(resultId) is { } other)
            throw new InvalidOperationException(
                $"Work recipe '{path}' duplicates the result of '{other.Name}': one work recipe per result.");
        var hits = definition.Hits ?? 0;
        if (hits is < 1 or > MaxWorkHits)
            throw new InvalidOperationException(
                $"Work recipe '{path}' has hits {definition.Hits}; expected 1..{MaxWorkHits}.");
        ushort byproductId = 0;
        var byproductCount = 0;
        if (definition.Byproduct is { } byproduct)
        {
            if (byproduct.Item == null || !ContentFiles.TryResolve(byproduct.Item, out byproductId))
                throw new InvalidOperationException(
                    $"Work recipe '{path}' names byproduct '{byproduct.Item}', which is not a registered block or item.");
            byproductCount = byproduct.Count ?? 1;
            if (byproductCount <= 0)
                throw new InvalidOperationException(
                    $"Work recipe '{path}' has byproduct count {byproductCount}; expected 1 or more.");
        }
        ushort extraId = 0;
        var extraCount = 0;
        if (definition.Extra is { } extra)
        {
            if (extra.Item == null || !ContentFiles.TryResolve(extra.Item, out extraId))
                throw new InvalidOperationException(
                    $"Work recipe '{path}' names extra '{extra.Item}', which is not a registered block or item.");
            extraCount = extra.Count ?? 1;
            if (extraCount is < 1 or > MaxWorkInputCount)
                throw new InvalidOperationException(
                    $"Work recipe '{path}' has extra count {extraCount}; expected 1..{MaxWorkInputCount}.");
            if (extraId == inputId || extraId == resultId)
                throw new InvalidOperationException($"Work recipe '{path}' takes its input or its result as its extra.");
        }
        return new WorkRecipe(name, station, inputId, inputCount, resultId, resultCount, hits, byproductId,
            byproductCount, extraId, extraCount);
    }

    /// <summary>The most input one work recipe may take: a station's stack is capped by its input's largest recipe,
    /// and the stack rides the wire in a byte.</summary>
    internal const int MaxWorkInputCount = 64;

    /// <summary>The most hits one work recipe may take: a station's hit count rides the wire in a byte.</summary>
    internal const int MaxWorkHits = 64;

    /// <summary>The most turns of a spinning wheel or a loom one unit may take: the count rides the wire in a byte.</summary>
    internal const int MaxStationTurns = 64;

    /// <summary>
    /// Compiles one alloy recipe: a molten result and at least two parts, each a distinct molten
    /// material other than the result with 1..10000 ml. A metal may be a part of several alloys (the smeltery settles
    /// which takes it, <see cref="Simulation.AlloyRules.Resolve"/>), but no alloy is a part of another, and no two
    /// alloys take the same set of parts (a vessel could not tell which to make). Pure apart from the molten material
    /// lookup and the alloys already compiled; every error names <paramref name="path"/>.
    /// </summary>
    internal static AlloyRecipe CompileAlloyRecipe(AlloyRecipeDefinition definition, string path, string name)
    {
        var result = definition.Result == null ? null : ContentRegistry.MoltenMaterialByName(definition.Result);
        if (result == null)
            throw new InvalidOperationException(
                $"Alloy recipe '{path}' names result '{definition.Result}', which is not a molten material; known materials: {KnownMoltenMaterials()}.");
        if (definition.Parts is not { Count: >= 2 } partDefinitions)
            throw new InvalidOperationException($"Alloy recipe '{path}' needs at least two parts.");
        var parts = new List<(byte MaterialId, int Ml)>();
        foreach (var part in partDefinitions)
        {
            var material = part.Fluid == null ? null : ContentRegistry.MoltenMaterialByName(part.Fluid);
            if (material == null)
                throw new InvalidOperationException(
                    $"Alloy recipe '{path}' names part '{part.Fluid}', which is not a molten material; known materials: {KnownMoltenMaterials()}.");
            if (material.Id == result.Id || parts.Any(p => p.MaterialId == material.Id))
                throw new InvalidOperationException(
                    $"Alloy recipe '{path}' names '{part.Fluid}' twice; parts are distinct and never the result.");
            var ml = part.Ml ?? 0;
            if (ml is < 1 or > 10000)
                throw new InvalidOperationException($"Alloy recipe '{path}' has part ml {part.Ml}; expected 1..10000.");
            if (ContentRegistry.AlloyRecipesList.FirstOrDefault(a => a.ResultId == material.Id) is { } made)
                throw new InvalidOperationException(
                    $"Alloy recipe '{path}' takes '{part.Fluid}', the alloy '{made.Name}' makes: an alloy is never a part.");
            parts.Add((material.Id, ml));
        }
        if (ContentRegistry.AlloyRecipesList.FirstOrDefault(a => a.HasPart(result.Id)) is { } user)
            throw new InvalidOperationException(
                $"Alloy recipe '{path}' makes '{definition.Result}', a part of '{user.Name}': an alloy is never a part.");
        var set = parts.Select(p => p.MaterialId).Order().ToArray();
        if (ContentRegistry.AlloyRecipesList.FirstOrDefault(a => a.Parts.Select(p => p.MaterialId).Order().SequenceEqual(set))
            is { } twin)
            throw new InvalidOperationException(
                $"Alloy recipe '{path}' takes the same parts as '{twin.Name}': a vessel could not tell which to make.");
        return new AlloyRecipe(name, result.Id, parts);
    }

    private static MoltenMaterial CompileMoltenMaterial(string name, MoltenMaterialDefinition definition, string path)
    {
        // Ids are 1-based positions in file-name order, so 0 stays free as "no material".
        if (ContentRegistry.MoltenMaterialsList.Count >= 255)
            throw new InvalidOperationException(
                $"Molten material '{path}' exceeds the 255 ids a molten material id can hold.");
        if (string.IsNullOrWhiteSpace(definition.Texture))
            throw new InvalidOperationException($"Molten material '{path}' names no texture; one atlas tile is required.");
        if (definition.Color is not { Length: 3 })
            throw new InvalidOperationException(
                $"Molten material '{path}' has {definition.Color?.Length ?? 0} color components; expected exactly 3 (r, g, b in 0..255).");
        if (definition.Color.Any(component => !float.IsFinite(component) || component < 0f || component > 255f))
        {
            throw new InvalidOperationException(
                $"Molten material '{path}' has an invalid color component; expected 0..255.");
        }

        if (definition.BurnSeconds is { } burn && !(burn is >= 1f and <= 3600f))
            throw new InvalidOperationException($"Molten material '{path}' has burnSeconds {burn}; expected 1..3600.");

        var color = new Rgba((byte)definition.Color[0], (byte)definition.Color[1], (byte)definition.Color[2]);
        return new MoltenMaterial(
            (byte)(ContentRegistry.MoltenMaterialsList.Count + 1), name, definition.Name ?? name, definition.Texture!, color,
            Items.FluidLayer.ParseRamp(definition.Ramp ?? [], path), definition.Hot ?? true, definition.BurnSeconds ?? 0f);
    }

    /// <summary>Whether a molten material is a metal: every hot one that does not say otherwise.</summary>
    internal static bool IsMetal(MoltenMaterialDefinition definition) => definition.Metal ?? definition.Hot ?? true;

    private static MeltRecipe CompileMeltRecipe(string name, MeltRecipeDefinition definition, string path)
    {
        if (definition.Input == null || !ContentFiles.TryResolve(definition.Input, out var inputId))
            throw new InvalidOperationException(
                $"Melt recipe '{path}' names input '{definition.Input}', which is not a registered block or item.");
        var material = definition.Fluid == null ? null : ContentRegistry.MoltenMaterialByName(definition.Fluid);
        if (material == null)
            throw new InvalidOperationException(
                $"Melt recipe '{path}' names fluid '{definition.Fluid}', which is not a molten material; known materials: {KnownMoltenMaterials()}.");
        var amountMl = definition.AmountMl ?? 0;
        if (amountMl < 1 || amountMl > 10000)
            throw new InvalidOperationException(
                $"Melt recipe '{path}' has amountMl {definition.AmountMl}; expected 1..10000.");
        if (ContentRegistry.MeltRecipes.Any(r => r.InputId == inputId))
            throw new InvalidOperationException(
                $"Melt recipe '{path}' duplicates the input of '{ContentRegistry.MeltRecipes.First(r => r.InputId == inputId).Name}': one melt recipe per input.");
        return new MeltRecipe(name, inputId, material.Id, amountMl);
    }

    private static CastRecipe CompileCastRecipe(string name, CastRecipeDefinition definition, string path)
    {
        if (definition.Mold == null || !ContentFiles.TryResolve(definition.Mold, out var moldId) || BlockType.ById[moldId] == null)
            throw new InvalidOperationException(
                $"Cast recipe '{path}' names mold '{definition.Mold}', which is not a registered block.");
        var material = definition.Fluid == null ? null : ContentRegistry.MoltenMaterialByName(definition.Fluid);
        if (material == null)
            throw new InvalidOperationException(
                $"Cast recipe '{path}' names fluid '{definition.Fluid}', which is not a molten material; known materials: {KnownMoltenMaterials()}.");
        var amountMl = definition.AmountMl ?? 0;
        if (amountMl < 1 || amountMl > 10000)
            throw new InvalidOperationException(
                $"Cast recipe '{path}' has amountMl {definition.AmountMl}; expected 1..10000.");
        var coolSeconds = definition.CoolSeconds ?? 0f;
        if (!float.IsFinite(coolSeconds) || coolSeconds <= 0f || coolSeconds > 600f)
            throw new InvalidOperationException(
                $"Cast recipe '{path}' has coolSeconds {definition.CoolSeconds}; expected 0..600 exclusive of 0.");
        if (definition.Result == null || !ContentFiles.TryResolve(definition.Result, out var resultId))
            throw new InvalidOperationException(
                $"Cast recipe '{path}' names result '{definition.Result}', which is not a registered block or item.");
        var resultCount = definition.Count ?? 1;
        if (resultCount <= 0)
            throw new InvalidOperationException($"Cast recipe '{path}' has count {resultCount}; expected 1 or more.");
        if (ContentRegistry.CastRecipes.Any(r => r.MoldId == moldId && r.MaterialId == material.Id))
            throw new InvalidOperationException(
                $"Cast recipe '{path}' duplicates the mold and fluid of '{ContentRegistry.CastRecipes.First(r => r.MoldId == moldId && r.MaterialId == material.Id).Name}': one cast recipe per mold and molten material.");
        return new CastRecipe(name, moldId, material.Id, amountMl, coolSeconds, resultId, resultCount);
    }

    private static string KnownMoltenMaterials() =>
        ContentRegistry.MoltenMaterialsList.Count == 0 ? "(none)" : string.Join(", ", ContentRegistry.MoltenMaterialsList.Select(m => m.Name));

    private static CookRecipe CompileCookRecipe(string name, CookRecipeDefinition definition, ushort inputId, string path,
        List<CookRecipe> existing, string kind)
    {
        if (definition.Result == null || !ContentFiles.TryResolve(definition.Result, out var resultId))
            throw new InvalidOperationException(
                $"{kind} recipe '{path}' names result '{definition.Result}', which is not a registered block or item.");
        var resultCount = definition.Count ?? 1;
        if (resultCount <= 0)
            throw new InvalidOperationException($"{kind} recipe '{path}' has count {resultCount}; expected 1 or more.");
        var cookSeconds = definition.CookSeconds ?? 0f;
        if (!float.IsFinite(cookSeconds) || cookSeconds <= 0f || cookSeconds > 600f)
            throw new InvalidOperationException(
                $"{kind} recipe '{path}' has cookSeconds {definition.CookSeconds}; expected 0..600 exclusive of 0.");
        if (existing.Any(r => r.InputId == inputId))
            throw new InvalidOperationException(
                $"{kind} recipe '{path}' duplicates the input of '{existing.First(r => r.InputId == inputId).Name}': one recipe per input.");
        return new CookRecipe(name, inputId, resultId, resultCount, cookSeconds);
    }

    private static CrushRecipe CompileCrushRecipe(string name, CrushRecipeDefinition definition,
        List<(ushort Id, int Count)> ingredients, string path, List<CrushRecipe> existing, string kind)
    {
        var machineOnly = definition.MachineOnly ?? false;
        if (machineOnly && kind != "Crush")
            throw new InvalidOperationException($"{kind} recipe '{path}' is machineOnly; only crush recipes may be.");
        if (definition.Ingredients != null && !machineOnly)
            throw new InvalidOperationException(
                $"{kind} recipe '{path}' takes a mix without machineOnly; a quern grinds one thing at a time.");
        var inputId = ingredients[0].Id;
        if (definition.Result == null || !ContentFiles.TryResolve(definition.Result, out var resultId))
            throw new InvalidOperationException(
                $"{kind} recipe '{path}' names result '{definition.Result}', which is not a registered block or item.");
        var resultCount = definition.Count ?? 1;
        if (resultCount <= 0)
            throw new InvalidOperationException($"{kind} recipe '{path}' has count {resultCount}; expected 1 or more.");
        if (existing.Any(r => r.InputId == inputId))
            throw new InvalidOperationException(
                $"{kind} recipe '{path}' duplicates the input of '{existing.First(r => r.InputId == inputId).Name}': one recipe per input.");
        var byproducts = new List<(ushort Id, int Count)>();
        if (definition.Byproducts is { Length: > 0 } && kind == "Quench")
            throw new InvalidOperationException($"{kind} recipe '{path}' has byproducts; only quern (crush) and saw recipes may.");
        foreach (var byproduct in definition.Byproducts ?? [])
        {
            if (byproduct?.Item == null || !ContentFiles.TryResolve(byproduct.Item, out var byproductId))
                throw new InvalidOperationException(
                    $"{kind} recipe '{path}' names byproduct '{byproduct?.Item}', which is not a registered block or item.");
            var count = byproduct.Count ?? 1;
            if (count <= 0)
                throw new InvalidOperationException($"{kind} recipe '{path}' has byproduct count {count}; expected 1 or more.");
            byproducts.Add((byproductId, count));
        }
        var turned = kind is "Spin" or "Weave";
        if (turned ? definition.Turns is null or < 1 or > MaxStationTurns : definition.Turns != null)
            throw new InvalidOperationException($"{kind} recipe '{path}' has turns {definition.Turns}; "
                + $"a spin or a weave recipe takes 1..{MaxStationTurns} and no other has any.");
        return new CrushRecipe(name, inputId, resultId, resultCount, byproducts, ResolveSfx(definition.Sfx, path, kind),
            ingredients, machineOnly, definition.Turns ?? 0);
    }

    // A crush recipe's ingredients: its one input once, or its mix (crush recipes only), each id once with a count
    private static List<(ushort Id, int Count)> CompileCrushIngredients(CrushRecipeDefinition definition, string path,
        string kind)
    {
        if (definition.Ingredients == null)
        {
            if (definition.Input == null || !ContentFiles.TryResolve(definition.Input, out var inputId))
                throw new InvalidOperationException(
                    $"{kind} recipe '{path}' names input '{definition.Input}', which is not a registered block or item.");
            var inputCount = definition.InputCount ?? 1;
            if (definition.InputCount != null && kind is not ("Coil" or "Cutter" or "Spin" or "Weave"))
                throw new InvalidOperationException($"{kind} recipe '{path}' has an inputCount; only a coil, cutter, spin or weave recipe may.");
            if (inputCount <= 0 || inputCount > MachineConfig.InputCap)
                throw new InvalidOperationException(
                    $"{kind} recipe '{path}' has inputCount {inputCount}; expected 1..{MachineConfig.InputCap}.");
            return [(inputId, inputCount)];
        }
        if (definition.Input != null || definition.InputCount != null)
            throw new InvalidOperationException($"{kind} recipe '{path}' names both an input and ingredients; it takes one or the other, and a mix counts its own.");
        if (kind != "Crush" || definition.Ingredients.Length == 0)
            throw new InvalidOperationException($"{kind} recipe '{path}' has ingredients; only a crush recipe may, and at least one.");
        var ingredients = new List<(ushort Id, int Count)>();
        foreach (var ingredient in definition.Ingredients)
        {
            if (ingredient?.Item == null || !ContentFiles.TryResolve(ingredient.Item, out var id))
                throw new InvalidOperationException(
                    $"{kind} recipe '{path}' names ingredient '{ingredient?.Item}', which is not a registered block or item.");
            var count = ingredient.Count ?? 1;
            if (count <= 0 || count > MachineConfig.InputCap)
                throw new InvalidOperationException(
                    $"{kind} recipe '{path}' takes {count} of '{ingredient.Item}'; expected 1..{MachineConfig.InputCap}.");
            if (ingredients.Any(i => i.Id == id))
                throw new InvalidOperationException($"{kind} recipe '{path}' names '{ingredient.Item}' twice.");
            ingredients.Add((id, count));
        }
        if (ingredients.Count > MachineConfig.MaxMixParts)
            throw new InvalidOperationException(
                $"{kind} recipe '{path}' takes {ingredients.Count} ingredients; a machine holds at most {MachineConfig.MaxMixParts}.");
        return ingredients;
    }

    // A recipe's own sound: only a quench has one to replace, and an unknown group is a warning and the kind's sound
    private static string? ResolveSfx(string? name, string path, string kind)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (kind != "Quench")
            throw new InvalidOperationException($"{kind} recipe '{path}' has an sfx; only quench recipes may.");
        if (ContentRegistry.SfxGroups.ContainsKey(name)) return name;

        Log.Warn($"{kind} recipe '{path}' names sfx group '{name}', which has no .wav files under assets/sfx; using the default.");
        return null;
    }

    private static CraftingRecipe CompileRecipe(string name, RecipeDefinition definition, string path)
    {
        if (definition.Result == null || !ContentFiles.TryResolve(definition.Result, out var resultId))
            throw new InvalidOperationException(
                $"Recipe '{path}' names result '{definition.Result}', which is not a registered block or item.");
        var resultCount = definition.Count ?? 1;
        if (resultCount <= 0)
            throw new InvalidOperationException($"Recipe '{path}' has count {resultCount}; expected 1 or more.");

        var ingredients = new List<CraftingRecipe.Ingredient>();
        foreach (var ingredient in definition.Ingredients ?? [])
        {
            var count = ingredient.Count ?? 1;
            if (count <= 0)
                throw new InvalidOperationException($"Recipe '{path}' has an ingredient with count {count}; expected 1 or more.");
            if (ingredient.Tag != null && ingredient.Item != null)
                throw new InvalidOperationException(
                    $"Recipe '{path}' names both item '{ingredient.Item}' and tag '{ingredient.Tag}'; an ingredient takes one or the other.");
            var wear = ingredient.Wear ?? 0;
            if (ingredient.Wear != null && (wear <= 0 || ingredient.Count != null))
                throw new InvalidOperationException(
                    $"Recipe '{path}' wears an ingredient by {wear} with count {ingredient.Count}; expected a wear of 1 or more and no count.");
            if (ingredient.Tag != null)
            {
                if (!ContentRegistry.Tags.TryGetValue(ingredient.Tag, out var members) || members.Count == 0)
                    throw new InvalidOperationException(
                        $"Recipe '{path}' names tag '{ingredient.Tag}', which has no loaded members.");
                ingredients.Add(new CraftingRecipe.Ingredient(0, count, ingredient.Tag,
                    members.OrderBy(id => id).ToArray(), wear) { Shows = ingredient.Shows });
                continue;
            }
            if (ingredient.Item == null || !ContentFiles.TryResolve(ingredient.Item, out var id))
                throw new InvalidOperationException(
                    $"Recipe '{path}' names ingredient '{ingredient.Item}', which is not a registered block or item.");
            ingredients.Add(new CraftingRecipe.Ingredient(id, count, Wear: wear) { Shows = ingredient.Shows });
        }
        if (ingredients.TrueForAll(i => i.IsTool))
            throw new InvalidOperationException($"Recipe '{path}' has no ingredients.");
        ValidateTools(ingredients, path);

        if (definition.Site) ValidateSite(resultId, resultCount, ingredients, path);

        var stationId = CompileStation(definition.Station, path);
        return new CraftingRecipe(name, resultId, resultCount, ingredients.ToArray(), stationId,
            CompileUpgrade(definition.Upgrade, stationId, path), definition.Site);
    }

    // A recipe built in the world makes one block of one cell that stands by itself, and every part brought to the site
    // belongs to one ingredient alone and is used up whole
    private static void ValidateSite(ushort resultId, int count, List<CraftingRecipe.Ingredient> ingredients, string path)
    {
        if (count != 1 || BlockType.ById[resultId] is not { HasItem: true, Renderer: BlockRenderer.Model, WallBlockId: 0 } type
            || PlacementPlan.FillsSeveralCells(type))
            throw new InvalidOperationException($"Recipe '{path}' is built at a site; its result must be one block that fills one cell.");
        foreach (var id in ingredients.SelectMany(i => i.AcceptedIds))
            if (ingredients.Count(i => i.Accepts(id)) > 1 || ingredients.Exists(i => i.IsTool)
                || ItemRegistry.TryGet(id) is { CraftRemainderId: not 0 })
                throw new InvalidOperationException(
                    $"Recipe '{path}' is built at a site; '{Inventory.DisplayName(id)}' must belong to one ingredient, wear nothing and leave nothing behind.");
        // A hand holds one thing to choose
        if (ingredients.Count(i => i.HasAlternatives) > 1)
            throw new InvalidOperationException($"Recipe '{path}' is built at a site; only one of its ingredients may leave a choice.");
    }

    /// <summary>Refuses a site recipe that shows an ingredient as a texture the model of what it builds does not have; run
    /// once the models are baked.</summary>
    internal static void ValidateShown(IEnumerable<CraftingRecipe> recipes)
    {
        foreach (var recipe in recipes.Where(r => r.BuiltAtSite))
        foreach (var shown in recipe.Ingredients.SelectMany(i => i.Shows ?? []))
            if (!Array.Exists(BlockType.ById[recipe.ResultId]!.BakedModel!.Quads, q => TextureAtlas.TileNames[q.Tile] == shown))
                throw new InvalidOperationException(
                    $"Recipe '{recipe.Name}' shows an ingredient as texture '{shown}', which is not on the model of what it builds.");
    }

    /// <summary>Refuses two site recipes for one block: a site is known by what it builds.</summary>
    internal static void ValidateSites(IEnumerable<CraftingRecipe> recipes)
    {
        foreach (var made in recipes.Where(r => r.BuiltAtSite).GroupBy(r => r.ResultId))
            if (made.Count() > 1)
                throw new InvalidOperationException($"Recipes {string.Join(", ", made.Select(r => r.Name))} build the same block at a site.");
    }

    // A tool a recipe wears has uses to wear off, and is not also an ingredient the same recipe consumes (one stock
    // would be counted in two units)
    private static void ValidateTools(List<CraftingRecipe.Ingredient> ingredients, string path)
    {
        foreach (var tool in ingredients.Where(i => i.IsTool))
        foreach (var id in tool.AcceptedIds)
        {
            if (ItemRegistry.TryGet(id) is not { MaxDurability: > 0 })
                throw new InvalidOperationException(
                    $"Recipe '{path}' wears '{Inventory.DisplayName(id)}', which has no durability to wear.");
            if (ingredients.Count(i => i.Accepts(id)) > 1)
                throw new InvalidOperationException(
                    $"Recipe '{path}' names '{Inventory.DisplayName(id)}', a tool it wears, twice.");
        }
    }

    // The row of the station's upgrades a recipe names, or -1 for none; only a station that lists it may be named
    private static int CompileUpgrade(string? upgrade, ushort stationId, string path)
    {
        if (upgrade == null) return -1;
        if (stationId == 0)
            throw new InvalidOperationException($"Recipe '{path}' names upgrade '{upgrade}' but no station to carry it.");
        var station = BlockType.ById[stationId]!;
        foreach (var row in station.Upgrades)
            if (row.Name == upgrade) return row.Index;
        throw new InvalidOperationException(
            $"Recipe '{path}' names upgrade '{upgrade}', which station '{station.Name}' does not list.");
    }

    // The station a recipe names: a registered, placeable block (never the side half of a pair), or 0 for none
    private static ushort CompileStation(string? station, string path)
    {
        if (station == null) return 0;
        if (!ContentFiles.TryResolve(station, out var id) || ItemRegistry.IsItem(id) || BlockType.ById[id] is not { } type)
            throw new InvalidOperationException($"Recipe '{path}' names station '{station}', which is not a registered block.");
        if (type.SideMainId != 0 || type.LowerHalfId != 0 || !type.HasItem)
            throw new InvalidOperationException(
                $"Recipe '{path}' names station '{station}', which is never placed by itself; name the block a player holds.");
        return id;
    }
}
