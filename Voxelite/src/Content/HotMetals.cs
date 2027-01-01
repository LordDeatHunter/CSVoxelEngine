using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;
using VoxelEngine.Interaction;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.Content;

/// <summary>
/// The hot form of every metal piece, made at load from the cold item (nobody writes one): <c>hot_&lt;name&gt;</c>, drawn
/// with the cold item's own sprite under the heat shader. A piece has one when the forge takes it or makes it, or when a
/// mold casts it from a molten metal (<see cref="Stations.MoltenMaterial.Metal"/>), so new metal content gets its hot form
/// with its recipe. Recipes are written, listed and walked in cold ids throughout; heat is what the stations add at their
/// edges: the forge takes <see cref="HotOf"/> its input and gives <see cref="HotOf"/> its result, a mold and a bloomery
/// give theirs hot, a fire heats a cold piece (<see cref="ReheatRecipeFor"/>) and water cools a hot one
/// (<see cref="ColdOf"/>). A hot form has no use of its own and no recipe takes it. GL-free and read-only after
/// <see cref="ContentRegistry.Load"/>.
/// </summary>
public static class HotMetals
{
    /// <summary>The recipe folder whose stations work metal hot: the anvil's.</summary>
    public const string Forge = "forge";

    private const string Prefix = "hot_";

    // By cold id and by hot id; an id missing from both is no metal piece
    private static readonly Dictionary<ushort, ushort> Hot = [];
    private static readonly Dictionary<ushort, ushort> Cold = [];
    private static readonly Dictionary<ushort, CookRecipe> Reheats = [];

    /// <summary>Whether <paramref name="id"/> is the hot form of a metal piece.</summary>
    public static bool IsHot(ushort id) => Cold.ContainsKey(id);

    /// <summary>Whether <paramref name="id"/> is a cold metal piece that has a hot form.</summary>
    public static bool CanHeat(ushort id) => Hot.ContainsKey(id);

    /// <summary>The hot form of <paramref name="id"/>, or the id itself when it has none (or is hot already).</summary>
    public static ushort HotOf(ushort id) => Hot.GetValueOrDefault(id, id);

    /// <summary>What <paramref name="id"/> is once cooled, or the id itself when it is not hot.</summary>
    public static ushort ColdOf(ushort id) => Cold.GetValueOrDefault(id, id);

    /// <summary>Every cold piece with its hot form.</summary>
    public static IReadOnlyDictionary<ushort, ushort> Pairs => Hot;

    /// <summary>How a kiln, a smeltery or a bloomery heats a cold piece, or null when there is nothing to heat.</summary>
    public static CookRecipe? ReheatRecipeFor(ushort id) => Reheats.GetValueOrDefault(id);

    /// <summary>
    /// The items that get a hot form, by file name, read from the recipe files alone: the ids are handed out before any
    /// loader runs. <paramref name="items"/> are the item files; a block (a cast gold block) has none.
    /// </summary>
    internal static List<string> NamesIn(string dataRoot, IEnumerable<string> items)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (_, path) in FilesIn(Path.Combine(dataRoot, "recipes", Forge)))
        {
            var recipe = ContentFiles.ReadJson<WorkRecipeDefinition>(path);
            Note(recipe.Input);
            Note(recipe.Result);
        }

        var metals = FilesIn(Path.Combine(dataRoot, "molten"))
            .Where(file => RecipeLoader.IsMetal(ContentFiles.ReadJson<MoltenMaterialDefinition>(file.Path)))
            .Select(file => file.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var (_, path) in FilesIn(Path.Combine(dataRoot, "recipes", "cast")))
        {
            var recipe = ContentFiles.ReadJson<CastRecipeDefinition>(path);
            if (recipe.Fluid != null && metals.Contains(recipe.Fluid)) Note(recipe.Result);
        }

        var known = items.ToHashSet(StringComparer.Ordinal);
        names.IntersectWith(known);
        if (names.FirstOrDefault(name => known.Contains(Prefix + name)) is { } taken)
            throw new InvalidOperationException($"Item '{Prefix}{taken}' is written by hand, but the hot form of '{taken}' is made at load.");
        return [.. names];

        void Note(string? name)
        {
            const string item = "item/";
            if (name != null) names.Add(name.StartsWith(item, StringComparison.Ordinal) ? name[item.Length..] : name);
        }
    }

    private static List<(string Name, string Path)> FilesIn(string folder) =>
        Directory.Exists(folder) ? ContentFiles.JsonFilesIn(folder) : [];

    /// <summary>Gives the hot form of item <paramref name="name"/> its id, and its name to content.</summary>
    internal static void Register(string name, ushort hotId)
    {
        var cold = ContentRegistry.ItemIds[name];
        Hot[cold] = hotId;
        Cold[hotId] = cold;
        ContentRegistry.ItemIds[Prefix + name] = hotId;
        Reheats[cold] = new CookRecipe(Prefix + name, cold, hotId, 1, HeatConfig.ReheatSeconds);
    }

    /// <summary>The hot form of a cold item, or null when it has none: its looks and nothing it can do.</summary>
    internal static ItemFactory.ItemSpec? SpecOf(ItemFactory.ItemSpec cold)
    {
        if (!Hot.TryGetValue(cold.Id, out var id)) return null;
        return new ItemFactory.ItemSpec(id, "Hot " + cold.Name, cold.TexturePath, ItemUseAction.None, 0, 0, 0, 1f, 0, 0f,
            cold.SpriteCols, cold.SpriteRows, cold.FrameCount, cold.Animation, cold.AnimationFps,
            cold.Rotation, cold.Translation, cold.Scale, IsTool: false, Mining.DefaultPower, null, AttackPattern.Punch,
            Mining.DefaultBlockDamage, Mining.DefaultEntityDamage, null, Prefix + cold.SourceName,
            InsertSfx: cold.InsertSfx, Rarity: cold.Rarity, HeldModel: cold.HeldModel, SpriteInHand: cold.SpriteInHand,
            ModelOnlyInHand: cold.ModelOnlyInHand, ModelInHand: cold.ModelInHand, Emissive: cold.Emissive,
            EmissiveMaskPath: cold.EmissiveMaskPath, Description: Hint, InGuide: false);
    }

    private const string Hint = "Glowing hot: it can be hammered on an anvil, and burns whoever carries it in the hotbar. Throw it into water to cool it.";

    internal static void Reset()
    {
        Hot.Clear();
        Cold.Clear();
        Reheats.Clear();
    }
}
