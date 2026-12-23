using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WikiExport;

/// <summary>
/// Grows each tree species step by step over flat ground, exactly like DevStudio's TREES tab
/// (the default seed, a root at (0, 1, 0), features from the maturity step on), and records the
/// per-step cell differences the wiki's growth slider replays. Every pulse up to the species'
/// <see cref="TreeSpecies.MaturityStepsMax"/> is a step; a species with a growth ceiling
/// (<see cref="TreeSpecies.MaxY"/>, the magic stalk, which grows only a sprout by itself and the rest
/// when fed ash) then goes on in samples every <see cref="FedStride"/> pulses until feeding adds nothing,
/// so its page shows it fed to full size.
/// </summary>
public static class TreeExporter
{
    /// <summary>The flat ground's top solid block; the root stands one above it.</summary>
    public const int GroundY = 0;

    /// <summary>Pulses between two samples of a fed species past its maturity.</summary>
    public const int FedStride = 50;

    /// <summary>The most pulses a fed species is sampled to.</summary>
    public const int FedCap = 2000;

    /// <summary>The pulse count of every exported step: each one up to maturity, then a fed species' samples.</summary>
    public static List<int> PulsesOf(TreeSpecies species, int seed)
    {
        var pulses = new List<int>();
        for (var step = 0; step <= species.MaturityStepsMax; step++) pulses.Add(step);
        if (species.MaxY == int.MaxValue) return pulses;

        var previous = NodeCount(species, seed, species.MaturityStepsMax);
        for (var p = species.MaturityStepsMax + FedStride; p <= FedCap; p += FedStride)
        {
            var count = NodeCount(species, seed, p);
            if (count == previous) break;
            pulses.Add(p);
            previous = count;
        }
        return pulses;
    }

    /// <summary>The species' cells at every exported step (<paramref name="pulses"/>), as diffs; each step's
    /// whole cell map is also added to <paramref name="grown"/> when one is given.</summary>
    public static List<TreeStepDiff.Step> GrowSteps(TreeSpecies species, int seed, out int maturity, out List<int> pulses,
        List<Dictionary<(int X, int Y, int Z), TreeStepDiff.Cell>>? grown = null)
    {
        maturity = TreeGrower.MaturityStepsAt(species, 0, GroundY + 1, 0, seed);
        pulses = PulsesOf(species, seed);
        var steps = new List<TreeStepDiff.Step>();
        var previous = new Dictionary<(int X, int Y, int Z), TreeStepDiff.Cell>();
        foreach (var p in pulses)
        {
            var current = CellsAt(species, seed, p, maturity);
            grown?.Add(current);
            steps.Add(TreeStepDiff.Between(previous, current));
            previous = current;
        }
        return steps;
    }

    /// <summary>The rasterized cells of the tree grown <paramref name="step"/> pulses.</summary>
    public static Dictionary<(int X, int Y, int Z), TreeStepDiff.Cell> CellsAt(TreeSpecies species, int seed, int step, int maturity)
    {
        var space = new VirtualTreeSpace(static (_, _) => GroundY);
        var cells = TreeRasterizer.Rasterize(Grow(species, seed, step, maturity, space), species, space, out _);
        return TreeStepDiff.ToMap(cells, species);
    }

    // A fresh space per step: the grower and rasterizer must never see another step's cells
    private static TreeGraph Grow(TreeSpecies species, int seed, int step, int maturity, ITreeSpace space) =>
        TreeGrower.GrowSteps(species, 0, GroundY + 1, 0, space, seed, step, applyFeatures: step >= maturity);

    private static int NodeCount(TreeSpecies species, int seed, int step) =>
        Grow(species, seed, step, species.MaturityStepsMax, new VirtualTreeSpace(static (_, _) => GroundY)).Count;

    /// <summary>Writes <c>outDir/species.json</c> for every species and returns how many.</summary>
    public static int WriteAll(string outDir, int seed)
    {
        Directory.CreateDirectory(outDir);
        var count = 0;
        foreach (var species in TreeSpeciesRegistry.All)
        {
            var steps = GrowSteps(species, seed, out var maturity, out var pulses);
            using var stream = File.Create(Path.Combine(outDir, species.Name + ".json"));
            using var json = new Utf8JsonWriter(stream);
            json.WriteStartObject();
            json.WriteString("species", species.Name);
            json.WriteNumber("seed", seed);
            json.WriteNumber("maturity", maturity);
            json.WriteNumber("maxStep", steps.Count - 1);
            WriteInts(json, "pulses", [.. pulses]);
            json.WriteStartArray("steps");
            foreach (var step in steps)
            {
                json.WriteStartObject();
                WriteInts(json, "set", step.Set);
                WriteInts(json, "del", step.Del);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
            count++;
        }
        return count;
    }

    private static void WriteInts(Utf8JsonWriter json, string name, int[] values)
    {
        json.WriteStartArray(name);
        foreach (var v in values) json.WriteNumberValue(v);
        json.WriteEndArray();
    }
}
