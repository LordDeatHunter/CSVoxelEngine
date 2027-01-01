using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.UI.Steps;

/// <summary>
/// The way picked for each thing on the road to an item, and for each of that way's inputs the one kind picked. Every thing
/// has one way at most, and <see cref="Order"/> puts it after everything it is made of, which a road with a loop cannot have.
/// </summary>
internal sealed class StepRoute
{
    /// <summary>A way and, in its inputs' order, the node each is met with.</summary>
    internal sealed record Leg(StepWay Way, int[] Picks);

    internal Dictionary<int, Leg> Legs { get; init; } = new();

    /// <summary>Everything <paramref name="target"/> is made of and itself last, each after what it takes; null when the
    /// road runs in a circle.</summary>
    internal List<int>? Order(int target)
    {
        var order = new List<int>();
        var open = new HashSet<int>();
        var done = new HashSet<int>();
        return Visit(target) ? order : null;

        bool Visit(int node)
        {
            if (done.Contains(node)) return true;
            if (!open.Add(node)) return false;
            if (Legs.TryGetValue(node, out var leg) && !leg.Picks.All(Visit)) return false;
            open.Remove(node);
            done.Add(node);
            order.Add(node);
            return true;
        }
    }

    /// <summary>How many of each thing one of <paramref name="target"/> takes. With <paramref name="stock"/>, only what it
    /// still takes once everything held is used, so a held thing also covers what it is made of.</summary>
    internal Dictionary<int, int> Needs(int target, List<int> order, System.Func<int, int>? stock = null)
    {
        var needs = order.ToDictionary(node => node, _ => 0);
        needs[target] = 1;
        for (var i = order.Count - 1; i >= 0; i--)
        {
            var node = order[i];
            if (stock != null && node != target) needs[node] = System.Math.Max(0, needs[node] - stock(node));
            if (!Legs.TryGetValue(node, out var leg)) continue;
            var runs = Runs(leg, node, needs[node]);
            for (var input = 0; input < leg.Picks.Length; input++)
                needs[leg.Picks[input]] += runs * leg.Way.Inputs[input].Count;
        }
        return needs;
    }

    /// <summary>How many runs of <paramref name="leg"/> give <paramref name="need"/> of <paramref name="node"/>.</summary>
    internal static int Runs(Leg leg, int node, int need)
    {
        var gives = leg.Way.Gives(node);
        return (need + gives - 1) / gives;
    }
}
