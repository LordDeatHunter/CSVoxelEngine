using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Simulation.Power;

/// <summary>
/// The recipes each kind of powered machine works (plans/TODO.md P-21), GL-free and in a fixed order, so a recipe's index
/// means the same on the server, every client and the wire: a stamp mill's are the quern's (<c>recipes/crush</c>); a sawmill's
/// are its own (<c>recipes/saw</c>: a log into planks and sawdust) followed by every crafting recipe of one ingredient that
/// needs a station carrying the <c>saw</c> upgrade (planks, slabs, stairs, doors, trapdoors, the wooden gear, shafts and
/// support beams), less the inputs a saw recipe of the same result already covers (a log is sawn into planks once, with
/// its sawdust); a spring coiler's are its own (<c>recipes/coil</c>); a cutter's are its own (<c>recipes/cutter</c>) followed by
/// the saw bench recipes of one block that is not wood (stone slabs, stairs and panels); an assembler's are the workbench recipes that need no upgrade, so it never bypasses one (its
/// workbench carries none), followed by its own (<c>recipes/assemble</c>). A machine works the recipe its player
/// picked (<see cref="Resolve"/>), or on <see cref="Auto"/> the first one that takes what it holds.
/// </summary>
public static class MachineRecipes
{
    /// <summary>The pick of a machine nobody set: it works the first recipe that takes its input.</summary>
    public const int Auto = -1;

    // The station upgrade whose one-ingredient crafting recipes a sawmill works too
    private const string SawUpgrade = "saw";

    // The station whose recipes an assembler crafts
    private const string AssemblerStation = "workbench";

    // Built once from the loaded content, like the power block ids (content loads once a process)
    private static readonly ConcurrentDictionary<MachineKind, IReadOnlyList<MachineRecipe>> Cache = new();

    /// <summary>Every recipe a <paramref name="kind"/> machine works, in their fixed order (empty for a bellows).</summary>
    public static IReadOnlyList<MachineRecipe> For(MachineKind kind) => Cache.GetOrAdd(kind, Build);

    /// <summary>Whether a <paramref name="kind"/> machine has any recipe for <paramref name="id"/>.</summary>
    public static bool Accepts(MachineKind kind, ushort id) => For(kind).Any(r => r.Accepts(id));

    /// <summary>
    /// The recipe a <paramref name="kind"/> machine with pick <paramref name="pick"/> works <paramref name="inputId"/> by:
    /// the picked recipe when it takes the input, on <see cref="Auto"/> the first that does, else null.
    /// </summary>
    public static MachineRecipe? Resolve(MachineKind kind, int pick, ushort inputId) => Resolve(kind, pick, [inputId]);

    /// <summary>
    /// The recipe a <paramref name="kind"/> machine with pick <paramref name="pick"/> holding the distinct
    /// <paramref name="ids"/> side by side works by (<see cref="MachineRecipe.TakesAll"/>: a mix's parts, or one input):
    /// the picked recipe when it takes them all, on <see cref="Auto"/> the first that does, else null.
    /// </summary>
    public static MachineRecipe? Resolve(MachineKind kind, int pick, IReadOnlyCollection<ushort> ids)
    {
        if (ids.Count == 0) return null;
        var recipes = For(kind);
        if (pick == Auto) return recipes.FirstOrDefault(r => r.TakesAll(ids));
        return (uint)pick < (uint)recipes.Count && recipes[pick].TakesAll(ids) ? recipes[pick] : null;
    }

    /// <summary>Whether <paramref name="pick"/> is <see cref="Auto"/> or one of a <paramref name="kind"/> machine's recipes.</summary>
    public static bool IsPick(MachineKind kind, int pick) => pick == Auto || (uint)pick < (uint)For(kind).Count;

    /// <summary>The index of the <paramref name="kind"/> recipe named <paramref name="name"/>, or <see cref="Auto"/>.</summary>
    public static int IndexOf(MachineKind kind, string? name)
    {
        var recipes = For(kind);
        for (var i = 0; i < recipes.Count; i++)
            if (recipes[i].Name == name) return i;
        return Auto;
    }

    private static IReadOnlyList<MachineRecipe> Build(MachineKind kind)
    {
        switch (kind)
        {
            case MachineKind.Crush:
                return ContentRegistry.CrushRecipes.Select(MachineRecipe.From).ToList();
            case MachineKind.Assemble:
                // Every workbench recipe a plain workbench crafts, and those of an upgrade whose tool the assembler wears
                // in its chests (the wirecutter); the others need the bench itself, and the saw's are a machine of their own.
                // Then what it alone makes
                return ContentRegistry.Recipes
                    .Where(r => r.NeedsStation && BlockType.ById[r.StationId]?.Name == AssemblerStation
                        && (r.Upgrade == null || r.Upgrade.Assembler))
                    .Concat(ContentRegistry.AssemblyRecipes)
                    .Select(MachineRecipe.Whole)
                    .ToList();
            case MachineKind.Wash:
                return ContentRegistry.WashRecipes.Select(MachineRecipe.From).ToList();
            case MachineKind.Coil:
                return ContentRegistry.CoilRecipes.Select(MachineRecipe.From).ToList();
            case MachineKind.Saw:
                return WithSawBench(ContentRegistry.SawRecipes, _ => true);
            case MachineKind.Cut:
                return WithSawBench(ContentRegistry.CutterRecipes, IsBlockButNoWood);
            default:
                return [];
        }
    }

    // A machine folder's recipes, then what a saw bench cuts by hand out of the inputs the machine takes, less an input
    // the folder already works into the same result
    private static IReadOnlyList<MachineRecipe> WithSawBench(List<CrushRecipe> folder, Func<ushort, bool> takes)
    {
        var own = folder.Select(MachineRecipe.From).ToList();
        var byHand = ContentRegistry.Recipes
            .Where(r => r.Upgrade?.Name == SawUpgrade)
            .Select(MachineRecipe.From)
            .OfType<MachineRecipe>()
            .Select(r => r with
            {
                InputIds = r.InputIds
                    .Where(id => takes(id) && !own.Any(s => s.ResultId == r.ResultId && s.Accepts(id)))
                    .ToList(),
            })
            .Where(r => r.InputIds.Count > 0);
        return [.. own, .. byHand];
    }

    private static bool IsBlockButNoWood(ushort id) => BlockType.ById[id] is { } type && !BurnRules.IsWood(type.Sfx);
}
