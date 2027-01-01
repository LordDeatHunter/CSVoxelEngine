using System;
using System.Collections.Generic;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Electricity;

/// <summary>
/// One connected run of electric blocks (<see cref="ElectricNetworks.Build"/>). A <see cref="Balance"/> meets its demand
/// from the dynamos first and the batteries after, and what is left over charges the batteries. Short of power, or asking
/// more of a wire than its metal carries, everything on it gets the same share (<see cref="Satisfaction"/>), so it all
/// runs slower and nothing trips. GL-free.
/// </summary>
public sealed class ElectricNetwork(List<ElectricNode> nodes, int[] parents, float[] limits)
{
    private readonly float[] _through = new float[nodes.Count];

    /// <summary>Its blocks, each after the one it hangs on (<c>parents</c>), so a walk from the back sums every branch.</summary>
    public IReadOnlyList<ElectricNode> Nodes => nodes;

    /// <summary>What its dynamos and batteries could give together at the last balance.</summary>
    public float Supply { get; private set; }

    /// <summary>What its consumers asked for.</summary>
    public float Demand { get; private set; }

    /// <summary>What reached the consumers and the batteries it charged.</summary>
    public float Flowing { get; private set; }

    /// <summary>The share of its demand every consumer got, 0..1 (1 when nothing asks and there is power).</summary>
    public float Satisfaction { get; private set; }

    /// <summary>Whether its bare wires shock: a dynamo in it produces, or a battery in it holds charge.</summary>
    public bool Live { get; private set; }

    /// <summary>Balances supply and demand over <paramref name="seconds"/> and moves the batteries' charge.</summary>
    public void Balance(float seconds)
    {
        if (seconds <= 0f) return;
        var made = 0f;
        var wanted = 0f;
        var stored = 0f;
        var room = 0f;
        foreach (var node in nodes)
        {
            made += node.Supply;
            wanted += node.Demand;
            stored += CanGive(node, seconds);
            room += CanTake(node, seconds);
        }
        // What goes round is settled first, then one share of all of it is what the thinnest wire lets through
        var missing = MathF.Max(0f, wanted - made);
        var spare = MathF.Max(0f, made - wanted);
        var given = MathF.Min(missing, stored);
        var taken = MathF.Min(spare, room);
        var met = wanted > 0f ? MathF.Min(1f, (made + given) / wanted) : 0f;
        var used = made > 0f ? MathF.Min(1f, (wanted * met + taken - given) / made) : 0f;
        foreach (var node in nodes)
            node.Flow = node.Supply * used - node.Demand * met + Share(CanGive(node, seconds), stored) * given
                        - Share(CanTake(node, seconds), room) * taken;

        var carried = Carried();
        foreach (var node in nodes)
        {
            node.Flow *= carried;
            if (node.Profile.Kind != ElectricKind.Battery) continue;
            var change = node.Flow > 0f ? -node.Flow : -node.Flow * node.Profile.Keeps;
            node.Charge = Math.Clamp(node.Charge + change * seconds, 0f, node.Profile.Capacity);
        }

        Supply = made + stored;
        Demand = wanted;
        Flowing = (wanted * met + taken) * carried;
        Satisfaction = wanted > 0f ? met * carried : Supply > 0f ? 1f : 0f;
        Live = Supply > 0f;
    }

    // The most a battery gives now: its rate, or what it still holds
    private static float CanGive(ElectricNode node, float seconds) => node.Profile.Kind == ElectricKind.Battery
        ? MathF.Min(node.Profile.Rate, node.Charge / seconds)
        : 0f;

    // The most a battery takes now: its rate, or the room it has left, reckoned with what is lost on the way in
    private static float CanTake(ElectricNode node, float seconds) => node.Profile.Kind == ElectricKind.Battery
        ? MathF.Min(node.Profile.Rate, (node.Profile.Capacity - node.Charge) / node.Profile.Keeps / seconds)
        : 0f;

    private static float Share(float part, float whole) => whole > 0f ? part / whole : 0f;

    // The share of the settled flows that the wires carry: all of it, or what the most overloaded wire leaves
    private float Carried()
    {
        for (var i = 0; i < nodes.Count; i++) _through[i] = nodes[i].Flow;
        var share = 1f;
        for (var i = nodes.Count - 1; i > 0; i--)
        {
            var through = MathF.Abs(_through[i]);
            if (through > limits[i]) share = MathF.Min(share, limits[i] / through);
            _through[parents[i]] += _through[i];
        }
        return share;
    }
}
