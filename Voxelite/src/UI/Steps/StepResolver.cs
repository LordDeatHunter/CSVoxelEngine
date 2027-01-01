using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.UI.Crafting;

namespace VoxelEngine.UI.Steps;

/// <summary>
/// Walks back from an item through every way to make or find things (<see cref="StepWays"/>), GL-free, to the one road the
/// steps show. Where there are several ways, in this order:
/// <list type="number">
/// <item>the one the player flipped to, then the one they last crafted it by (<see cref="CraftChoices"/>);</item>
/// <item>the one that starts from what they hold enough of;</item>
/// <item>the simplest: the fewest steps, a hand before a machine, the ground before a creature, a chest only when nothing
/// else gives it, and for a thing that is made also what a creature leaves.</item>
/// </list>
/// Things are settled cheapest first and a way only counts once all it takes is settled, so nothing is ever made of itself
/// (ingot and block, metal and ingot), and the item is never handed on as an input. That also ends the walk: everything is
/// settled once. A thing no way leads to is settled as unknown.
/// </summary>
public sealed class StepResolver
{
    private const float UnknownCost = 1_000f;

    // An unknown origin for something that has ways: only when every one of them needs the item itself
    private const float DeadEndCost = 1_000_000f;

    // Added to finding the item the steps are asked for, when it can be made
    private const float FoundTargetCost = 100_000f;

    private readonly int _target;
    private readonly List<int> _nodes;
    private readonly Dictionary<int, List<(StepWay Way, int Input)>> _uses = new();
    private readonly Func<int, int> _stock;
    private readonly IReadOnlyDictionary<int, StepWay> _flips;
    private readonly CraftChoices _kept;

    // Things whose flip or kept way turned out to need the item itself: they go by the other rules
    private readonly HashSet<int> _freed = [];

    private StepResolver(ushort itemId, Func<int, int> stock, IReadOnlyDictionary<int, StepWay> flips, CraftChoices kept)
    {
        _target = itemId;
        _stock = stock;
        // Found lying about is no answer to how the item itself is made
        _flips = flips.GetValueOrDefault(itemId) is { IsRaw: true }
            ? flips.Where(flip => flip.Key != itemId).ToDictionary(flip => flip.Key, flip => flip.Value)
            : flips;
        _kept = kept;
        _nodes = Reachable(itemId);
        foreach (var way in _nodes.SelectMany(StepWays.For).Distinct())
            for (var i = 0; i < way.Inputs.Count; i++)
                foreach (var node in way.Inputs[i].Nodes)
                {
                    if (!_uses.TryGetValue(node, out var uses)) _uses[node] = uses = [];
                    uses.Add((way, i));
                }
    }

    /// <summary>Everything that some way to <paramref name="itemId"/> takes, at any depth, and itself.</summary>
    public static List<int> Reachable(ushort itemId)
    {
        var seen = new HashSet<int> { itemId };
        var nodes = new List<int> { itemId };
        for (var i = 0; i < nodes.Count; i++)
            foreach (var node in StepWays.For(nodes[i]).SelectMany(way => way.Inputs).SelectMany(input => input.Nodes))
                if (seen.Add(node)) nodes.Add(node);
        return nodes;
    }

    /// <summary>
    /// The steps to one of <paramref name="itemId"/>. <paramref name="stock"/> says how many of a node the player holds,
    /// <paramref name="flips"/> which way they flipped a thing to, <paramref name="kept"/> how they last crafted things.
    /// </summary>
    public static StepPlan Resolve(ushort itemId, Func<int, int> stock, IReadOnlyDictionary<int, StepWay> flips, CraftChoices kept)
    {
        var resolver = new StepResolver(itemId, stock, flips, kept);
        var route = resolver.Route(resolver._flips);
        var order = route.Order(itemId)!;
        // A road that ends in nothing known because of them is no road
        while (resolver.Stuck(route, order) is { Count: > 0 } stuck)
        {
            resolver._freed.UnionWith(stuck);
            route = resolver.Route(resolver._flips);
            order = route.Order(itemId)!;
        }
        var rows = resolver.Rows(route, order);
        for (var i = 0; i < rows.Count; i++)
            rows[i] = rows[i] with { Ways = resolver.WaysOf(rows[i], route, order) };
        return new StepPlan(itemId, rows);
    }

    // The flips and kept ways that leave a thing without an origin, or the item with nothing to make it of
    private List<int> Stuck(StepRoute route, List<int> order) =>
        (route.Legs.GetValueOrDefault(_target)?.Way.IsRaw != false ? _nodes : order.FindAll(node => IsUnknown(route, node)))
        .FindAll(IsPinned);

    private static bool IsUnknown(StepRoute route, int node) => route.Legs.GetValueOrDefault(node)?.Way.Kind == StepKind.Unknown;

    private bool IsPinned(int node) => !_freed.Contains(node) && (_flips.ContainsKey(node) || KeptFor(node) != null);

    // The ways to a row's thing that still lead to the item when it is flipped to them, without leaving anything unknown
    // that was known. A chest is not worth a flip.
    private IReadOnlyList<StepWay> WaysOf(StepRow row, StepRoute route, List<int> order)
    {
        var ways = StepWays.For(row.Node);
        if (row.Way == null || ways.Count < 2) return [];
        var unknown = Unknown(route, order);
        List<StepWay> open = [.. ways.Where(way => way == row.Way
            || way.Kind != StepKind.Found && !(way.IsRaw && row.Node == _target) && Leads(way))];
        return open.Count > 1 ? open : [];

        bool Leads(StepWay way)
        {
            var wasFreed = _freed.Remove(row.Node);
            var flipped = Route(new Dictionary<int, StepWay>(_flips) { [row.Node] = way });
            if (wasFreed) _freed.Add(row.Node);
            var road = flipped.Order(_target)!;
            return road.Contains(row.Node) && flipped.Legs.GetValueOrDefault(row.Node)?.Way == way && Unknown(flipped, road) <= unknown;
        }
    }

    private static int Unknown(StepRoute route, List<int> order) =>
        order.Count(node => IsUnknown(route, node));

    // The road by the rule above. What is held counts as settled only while there is enough of it for the road it leads to;
    // then the steps that made it are filled in behind it, which the player is past.
    private StepRoute Route(IReadOnlyDictionary<int, StepWay> flips)
    {
        var held = _nodes.Where(node => node != _target && !flips.ContainsKey(node) && _stock(node) > 0).ToHashSet();
        while (true)
        {
            var route = Settle(flips, held);
            var order = route.Order(_target)!;
            var needs = route.Needs(_target, order);
            var tooFew = order.Where(node => held.Contains(node) && _stock(node) < needs[node]).ToList();
            if (tooFew.Count > 0)
            {
                held.ExceptWith(tooFew);
                continue;
            }
            var used = order.Where(held.Contains).ToList();
            return used.Count == 0 ? route : FillIn(route, used, Settle(flips, []));
        }
    }

    private StepRoute FillIn(StepRoute route, List<int> held, StepRoute unheld)
    {
        var road = new StepRoute { Legs = route.Order(_target)!.Where(route.Legs.ContainsKey).ToDictionary(n => n, n => route.Legs[n]) };
        foreach (var node in held)
        {
            if (IsUnknown(unheld, node)) continue;
            var filled = new StepRoute { Legs = new Dictionary<int, StepRoute.Leg>(road.Legs) };
            foreach (var behind in unheld.Order(node) ?? [])
                if (unheld.Legs.TryGetValue(behind, out var leg)) filled.Legs.TryAdd(behind, leg);
            // Something held that is only made out of what it makes here stays a plain "you hold it"
            if (filled.Order(_target) != null) road = filled;
        }
        return road;
    }

    // Settles every node cheapest first (Knuth's generalization of Dijkstra's algorithm to recipes)
    private StepRoute Settle(IReadOnlyDictionary<int, StepWay> flips, HashSet<int> held)
    {
        var route = new StepRoute();
        var settled = new HashSet<int>();
        // Of two kinds as good, the more ordinary one
        var queue = new PriorityQueue<(int Node, StepRoute.Leg? Leg), (float Cost, int Rank, int Turn)>();
        var open = new Dictionary<StepWay, (int[] Picks, int Left, float Cost)>(ReferenceEqualityComparer.Instance);
        var turn = 0;
        foreach (var node in _nodes)
        {
            if (held.Contains(node)) queue.Enqueue((node, null), (0f, StepWays.RankOf(node), turn++));
            var ways = StepWays.For(node);
            foreach (var way in ways)
                if (way.IsRaw) Offer(way, [], CostOf(way.Kind));
            var unknown = new StepWay(StepKind.Unknown, [], [(node, 1)], "", "", 0);
            queue.Enqueue((node, new StepRoute.Leg(unknown, [])), (ways.Count > 0 ? DeadEndCost : UnknownCost, StepWays.RankOf(node), turn++));
        }
        while (queue.TryDequeue(out var next, out var at))
        {
            if (!settled.Add(next.Node)) continue;
            if (next.Leg != null) route.Legs[next.Node] = next.Leg;
            if (next.Node == _target) continue;
            foreach (var (way, input) in _uses.GetValueOrDefault(next.Node) ?? [])
            {
                if (NeedsTarget(way)) continue;
                if (!open.TryGetValue(way, out var state)) state = (new int[way.Inputs.Count], way.Inputs.Count, CostOf(way.Kind));
                if (state.Picks[input] != 0 || !MayUse(way, input, next.Node)) continue;
                state.Picks[input] = next.Node;
                state.Left--;
                state.Cost += at.Cost;
                open[way] = state;
                if (state.Left == 0) Offer(way, state.Picks, state.Cost);
            }
        }
        return route;

        void Offer(StepWay way, int[] picks, float cost)
        {
            foreach (var (node, _) in way.Outputs)
            {
                if (!_freed.Contains(node)
                    && (flips.TryGetValue(node, out var flip) ? flip != way : KeptFor(node) is { } kept && kept.Recipe != way.Recipe))
                    continue;
                var extra = node == _target && way.IsRaw && !flips.ContainsKey(node) ? FoundTargetCost : 0f;
                queue.Enqueue((node, new StepRoute.Leg(way, picks)), (cost + extra, StepWays.RankOf(node), turn++));
            }
        }
    }

    // Whether the way is walked at the item itself or with it for a tool (a saw's cut at the workbench, for a workbench)
    private bool NeedsTarget(StepWay way) => way.IconId == _target
        || way.Recipe is { } recipe && recipe.Ingredients.Any(i => i is { IsTool: true, AcceptedIds: [var only] } && only == _target);

    private CraftChoice? KeptFor(int node) => StepWay.IsMolten(node) ? null : _kept.Of((ushort)node);

    // Whether an input may be met with this node: a way crafted before is repeated with the kinds it was made with
    private bool MayUse(StepWay way, int input, int node)
    {
        if (way.Recipe is not { } recipe || _freed.Contains(recipe.ResultId) || _kept.Of(recipe.ResultId) is not { } kept || kept.Recipe != recipe) return true;
        for (var i = 0; i < recipe.Ingredients.Length; i++)
            if (!recipe.Ingredients[i].IsTool && input-- == 0) return kept.Members[i] == node;
        return true;
    }

    private static float CostOf(StepKind kind) => kind switch
    {
        StepKind.Creature => 3f,
        StepKind.Machine => 4f,
        StepKind.Found => 300f,
        _ => 1f,
    };

    private List<StepRow> Rows(StepRoute route, List<int> order)
    {
        var needs = route.Needs(_target, order);
        var missing = route.Needs(_target, order, _stock);
        var anyKind = AnyKind(route, order);
        var rows = new List<StepRow>(order.Count);
        foreach (var node in order.OrderBy(node => route.Legs.GetValueOrDefault(node)?.Way.IsRaw == false))
        {
            var need = needs[node];
            var have = need - Math.Min(need, missing[node]);
            if (!route.Legs.TryGetValue(node, out var leg))
            {
                rows.Add(new StepRow(node, null, need, need, have, [], anyKind.Contains(node), StepWay.Amount(node, need), "you hold it"));
                continue;
            }
            var (way, picks) = (leg.Way, leg.Picks);
            var runs = StepRoute.Runs(leg, node, need);
            var amount = runs * way.Gives(node);
            var parts = picks.Select((pick, i) => new StepPart(pick, runs * way.Inputs[i].Count, missing[pick] == 0)).ToList();
            // A metal on its way into an alloy melts in the smeltery that mixes it
            var into = StepWay.IsMolten(node)
                ? order.Select(n => route.Legs.GetValueOrDefault(n)).FirstOrDefault(l => l?.Way.Kind == StepKind.Alloy && l.Picks.Contains(node))
                : null;
            if (into != null && !way.IsRaw && way.Kind != StepKind.Alloy)
                way = way with { IconId = into.Way.IconId, Where = into.Way.Where };
            var title = StepWay.Amount(node, amount);
            rows.Add(new StepRow(node, leg.Way, amount, need, have, parts, anyKind.Contains(node),
                way.Verb.Length > 0 ? $"{way.Verb} {title}" : title, way.Where) { StationId = way.IconId });
        }
        return rows;
    }

    // What every step that takes it would take in another kind too (any log)
    private static HashSet<int> AnyKind(StepRoute route, List<int> order)
    {
        var any = new HashSet<int>();
        var only = new HashSet<int>();
        foreach (var node in order)
        {
            if (!route.Legs.TryGetValue(node, out var leg)) continue;
            for (var i = 0; i < leg.Picks.Length; i++)
                (leg.Way.Inputs[i].Nodes.Length > 1 ? any : only).Add(leg.Picks[i]);
        }
        any.ExceptWith(only);
        return any;
    }
}
