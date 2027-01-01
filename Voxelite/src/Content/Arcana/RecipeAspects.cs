using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// Derives what crafted things carry from the recipes that make them, deterministically and without cycles. A recipe's
/// offer to each output is its inputs (a tag input counts its cheapest member) times <see cref="ArcanaConfig.RecipeKeep"/>,
/// split over its outputs by count. The recipe graph (input to output) is taken one strongly connected group at a time,
/// inputs before outputs: a thing outside any loop takes the smallest offer of all its recipes, so no way of making it
/// gives more than it costs. Inside a loop (an ingot melted and cast again) values spread in layers from what the loop
/// already has: each layer every usable recipe offers to outputs with no value yet, the smallest offer wins (ties: the
/// earlier recipe), and a value once set is never revised, so a loop cannot feed itself. A listed thing keeps its value.
/// </summary>
internal static class RecipeAspects
{
    /// <summary>
    /// Every node's value (a vector indexed by <c>aspect index * 2 + tier - 1</c>), the listed ones as given and the
    /// derived ones added. <paramref name="listed"/> is not changed.
    /// </summary>
    /// <param name="listed">The seed values.</param>
    /// <param name="makings">Every recipe.</param>
    /// <param name="width">The vector length.</param>
    /// <param name="settle">Turns an offer into the value a thing shows (whole amounts, the strongest few), applied as
    /// each block's or item's value is set (a molten material's stays fractional), so a recipe's inputs count exactly
    /// what the table will show and no rounding adds up.</param>
    internal static Dictionary<int, double[]> Derive(IReadOnlyDictionary<int, double[]> listed,
        IReadOnlyList<AspectMaking> makings, int width, Func<double[], double[]> settle)
    {
        var values = new Dictionary<int, double[]>(listed);
        var producers = new Dictionary<int, List<AspectMaking>>();
        var next = new Dictionary<int, List<int>>();
        foreach (var making in makings)
            foreach (var (output, _) in making.Outputs)
            {
                if (!producers.TryGetValue(output, out var list)) producers[output] = list = [];
                list.Add(making);
                foreach (var input in making.Inputs)
                    foreach (var node in input.Nodes)
                    {
                        if (!next.TryGetValue(node, out var targets)) next[node] = targets = [];
                        targets.Add(output);
                    }
            }

        foreach (var group in Groups(next))
        {
            var members = new HashSet<int>(group);
            var groupMakings = group.Where(producers.ContainsKey).SelectMany(n => producers[n]).Distinct().ToList();
            while (true)
            {
                var offers = new Dictionary<int, (double Total, double[] Value)>();
                foreach (var making in groupMakings)
                {
                    if (InputValue(making, values, width) is not { } input) continue;
                    var units = making.Outputs.Sum(o => o.Count);
                    if (units <= 0) continue;
                    var share = new double[width];
                    for (var k = 0; k < width; k++) share[k] = input[k] * ArcanaConfig.RecipeKeep / units;
                    var settled = settle(share);
                    foreach (var (node, _) in making.Outputs)
                    {
                        if (!members.Contains(node) || values.ContainsKey(node)) continue;
                        // A molten material is counted per milliliter and stays fractional
                        var value = node >= AspectMaking.MaterialBase ? share : settled;
                        var total = value.Sum();
                        if (offers.TryGetValue(node, out var best) && best.Total <= total) continue;
                        offers[node] = (total, value);
                    }
                }
                if (offers.Count == 0) break;
                foreach (var (node, offer) in offers) values[node] = offer.Value;
            }
        }
        return values;
    }

    // What one run of the making consumes, or null while an input has no value yet
    private static double[]? InputValue(AspectMaking making, Dictionary<int, double[]> values, int width)
    {
        var sum = new double[width];
        foreach (var input in making.Inputs)
        {
            double[]? cheapest = null;
            var cheapestTotal = double.MaxValue;
            foreach (var node in input.Nodes)
            {
                if (!values.TryGetValue(node, out var value)) continue;
                var total = value.Sum();
                if (total >= cheapestTotal) continue;
                cheapest = value;
                cheapestTotal = total;
            }
            if (cheapest == null) return null;
            for (var k = 0; k < width; k++) sum[k] += cheapest[k] * input.Count;
        }
        return sum;
    }

    /// <summary>
    /// The strongly connected groups of the graph, each before every group it leads to (Tarjan's algorithm, iterative,
    /// visiting nodes and edges in sorted order so the result is deterministic).
    /// </summary>
    private static List<List<int>> Groups(Dictionary<int, List<int>> next)
    {
        var nodes = next.Keys.Concat(next.Values.SelectMany(t => t)).Distinct().Order().ToList();
        var index = new Dictionary<int, int>();
        var low = new Dictionary<int, int>();
        var onStack = new HashSet<int>();
        var stack = new Stack<int>();
        var groups = new List<List<int>>();
        var counter = 0;
        foreach (var root in nodes)
        {
            if (index.ContainsKey(root)) continue;
            var work = new Stack<(int Node, int Edge)>();
            work.Push((root, 0));
            index[root] = low[root] = counter++;
            stack.Push(root);
            onStack.Add(root);
            while (work.Count > 0)
            {
                var (node, edge) = work.Pop();
                var targets = next.TryGetValue(node, out var t) ? t : [];
                if (edge < targets.Count)
                {
                    work.Push((node, edge + 1));
                    var target = targets[edge];
                    if (!index.ContainsKey(target))
                    {
                        index[target] = low[target] = counter++;
                        stack.Push(target);
                        onStack.Add(target);
                        work.Push((target, 0));
                    }
                    else if (onStack.Contains(target))
                        low[node] = Math.Min(low[node], index[target]);
                    continue;
                }
                if (work.Count > 0) low[work.Peek().Node] = Math.Min(low[work.Peek().Node], low[node]);
                if (low[node] != index[node]) continue;
                var group = new List<int>();
                int member;
                do
                {
                    member = stack.Pop();
                    onStack.Remove(member);
                    group.Add(member);
                } while (member != node);
                groups.Add(group);
            }
        }
        // Tarjan finishes a group after every group it leads to: reverse for inputs first
        groups.Reverse();
        return groups;
    }
}
