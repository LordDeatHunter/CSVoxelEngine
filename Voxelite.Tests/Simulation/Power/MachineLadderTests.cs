using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation.Power;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.Simulation.Power;

/// <summary>
/// The machine ladder (docs/agents/recipes-and-metalworks.md, "The machine ladder"): in the order the machines are met,
/// each finished one (a structure of all its blocks, a steam engine with its boiler) costs clearly more ore than the one
/// before it, down the whole recipe tree; none is built from anything that only itself or a later one makes; and
/// every machine there is stands on the ladder.
/// </summary>
public sealed class MachineLadderTests
{
    private readonly ITestOutputHelper _output;

    public MachineLadderTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
    }

    // The ladder in the order the machines are met, each step the structures and blocks it takes
    private static readonly string[][] Ladder =
    [
        ["hand_crank"], ["water_wheel"], ["windmill"], ["ore_washer"], ["trip_hammer"], ["spring_coiler"], ["cutter"],
        ["stamp_mill"], ["sawmill"], ["mechanical_bellows"], ["assembler"], ["boiler", "steam_engine"],
        ["dynamo"], ["electric_motor"], ["battery"], ["electric_furnace"], ["lithium_battery"],
    ];

    // Machinery that is laid by the dozen or belongs to another craft's own ladder (the railway's drive)
    private static readonly string[] OffTheLadder = ["shaft", "clutch", "gearbox", "power_hub", "track_drive"];

    // The least a step costs over the one before it: enough to feel, whatever the counts are tuned to
    private const double Climb = 1.1;

    // What one finished machine is crafted from: itself, or the blocks its structure stands of
    private static IEnumerable<(ushort Id, int Count)> Built(string name)
    {
        var type = ContentRegistry.RequireBlock(name);
        if (type.Multiblock is not { } pattern) return [(type.Id, 1)];
        return pattern.Materials.Select(m => (m.Id, m.Required + m.Optional));
    }

    [Fact]
    public void EveryStepCostsClearlyMoreOreThanTheOneBeforeIt()
    {
        var walker = new RawOreCost();
        var previous = 0.0;
        foreach (var step in Ladder)
        {
            var cost = step.SelectMany(Built).Sum(part => walker.Of(part.Id).Total * part.Count);
            _output.WriteLine($"{string.Join(" + ", step)}: {cost:0.#}");
            Assert.True(cost > previous * Climb, $"{string.Join(" + ", step)} costs {cost:0.#} ore after {previous:0.#}");
            previous = cost;
        }
    }

    [Fact]
    public void EveryMachineAndPowerSourceIsOnTheLadder()
    {
        var known = Ladder.SelectMany(step => step).Concat(OffTheLadder).ToHashSet();
        foreach (var type in BlockType.Types.Values.Where(t => (t.Power != null || t.Electric is { TakesWires: false }) && (t.HasItem || t.Multiblock != null)))
            Assert.True(known.Contains(type.Name), $"{type.Name} is a machine with no place on the ladder");
    }

    // What only a machine makes, by its kind: the results of its own recipes that nothing by hand gives
    private static Dictionary<ushort, MachineKind> OnlyByMachine()
    {
        var byHand = ContentRegistry.CraftingRecipes.Select(r => r.ResultId)
            .Concat(ContentRegistry.WorkRecipes.Select(r => r.ResultId))
            .Concat(ContentRegistry.CastRecipesList.Select(r => r.ResultId))
            .Concat(ContentRegistry.CrushRecipes.Where(r => !r.MachineOnly).SelectMany(r => r.Outputs).Select(o => o.Id))
            .ToHashSet();
        var only = new Dictionary<ushort, MachineKind>();
        foreach (var kind in Enum.GetValues<MachineKind>())
        foreach (var recipe in MachineRecipes.For(kind))
            if (!byHand.Contains(recipe.ResultId))
                only.TryAdd(recipe.ResultId, kind);
        return only;
    }

    [Fact]
    public void NoMachineIsBuiltFromWhatOnlyItselfOrALaterOneMakes()
    {
        var only = OnlyByMachine();
        Assert.Contains(only.Values, kind => kind == MachineKind.Coil);
        var stands = new HashSet<MachineKind>();
        foreach (var step in Ladder)
        {
            var open = new Stack<ushort>(step.SelectMany(Built).Select(part => part.Id));
            var seen = new HashSet<ushort>();
            while (open.TryPop(out var id))
            {
                if (!seen.Add(id)) continue;
                if (only.TryGetValue(id, out var kind))
                    Assert.True(stands.Contains(kind), $"{string.Join(" + ", step)} needs what only a later {kind} machine makes");
                foreach (var input in InputsOf(id)) open.Push(input);
            }
            foreach (var name in step)
                if (ContentRegistry.RequireBlock(name).Power is { Machine: not MachineKind.None } power) stands.Add(power.Machine);
        }
    }

    // What one making of an item takes: crafted, worked or coiled
    private static IEnumerable<ushort> InputsOf(ushort id) =>
        ContentRegistry.WorkRecipeForResult(id) is { } work ? [work.InputId]
        : ContentRegistry.RecipeForResult(id) is { } craft ? craft.Ingredients.SelectMany(i => i.AcceptedIds)
        : ContentRegistry.CoilRecipes.Where(r => r.ResultId == id).Select(r => r.InputId);
}
