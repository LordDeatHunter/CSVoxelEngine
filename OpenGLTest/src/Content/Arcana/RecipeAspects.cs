using System.Collections.Generic;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// Derives what crafted things carry from the recipes that make them, deterministically and without cycles. Values
/// spread out in layers from the listed (raw) things: in each layer every recipe whose inputs all have a value offers
/// one to each output that has none yet, worth its inputs times <see cref="ArcanaConfig.RecipeKeep"/>, split over its
/// outputs by count; an output offered several takes the smallest total (ties: the earlier recipe), and a tag input
/// counts its cheapest member. A value is never revised once set, so a loop of recipes cannot feed itself: a thing
/// takes its aspects from the shallowest chain of recipes back to raw things.
/// </summary>
internal static class RecipeAspects
{
    /// <summary>
    /// Every node's value (a vector indexed by <c>aspect index * 2 + tier - 1</c>), the listed ones as given and the
    /// derived ones added. <paramref name="listed"/> is not changed.
    /// </summary>
    internal static Dictionary<int, double[]> Derive(IReadOnlyDictionary<int, double[]> listed,
        IReadOnlyList<AspectMaking> makings, int width)
    {
        var values = new Dictionary<int, double[]>(listed);
        while (true)
        {
            var offers = new Dictionary<int, (double Total, double[] Value)>();
            foreach (var making in makings)
            {
                if (InputValue(making, values, width) is not { } input) continue;
                var units = 0.0;
                foreach (var (_, count) in making.Outputs) units += count;
                if (units <= 0) continue;
                var share = new double[width];
                for (var k = 0; k < width; k++) share[k] = input[k] * ArcanaConfig.RecipeKeep / units;
                var total = Sum(share);
                foreach (var (node, _) in making.Outputs)
                {
                    if (values.ContainsKey(node)) continue;
                    if (offers.TryGetValue(node, out var best) && best.Total <= total) continue;
                    offers[node] = (total, share);
                }
            }
            if (offers.Count == 0) return values;
            foreach (var (node, offer) in offers) values[node] = offer.Value;
        }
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
                var total = Sum(value);
                if (total >= cheapestTotal) continue;
                cheapest = value;
                cheapestTotal = total;
            }
            if (cheapest == null) return null;
            for (var k = 0; k < width; k++) sum[k] += cheapest[k] * input.Count;
        }
        return sum;
    }

    private static double Sum(double[] value)
    {
        var total = 0.0;
        foreach (var v in value) total += v;
        return total;
    }
}
