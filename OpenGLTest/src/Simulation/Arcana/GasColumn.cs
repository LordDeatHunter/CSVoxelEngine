using System;
using System.Collections.Generic;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;

namespace VoxelEngine.Simulation.Arcana;

/// <summary>
/// The gas lying in an alembic's glass, GL-free: layers from the bottom up, each one aspect at one tier, never two
/// neighbors of the same gas (they are one layer). New gas settles on top (onto the top layer when it is the same gas),
/// so the order things were smelted in is the order the layers lie in, and a stir reacts neighbors by the spell ring's
/// own rule (<see cref="Stir"/>). Units are only ever added by <see cref="Add"/> within <see cref="Capacity"/> and taken
/// by <see cref="Take"/> or a stir: nothing else makes or loses gas.
/// </summary>
public sealed class GasColumn(int capacity)
{
    private readonly List<GasLayer> _layers = [];

    /// <summary>Units the glass holds, all layers together.</summary>
    public int Capacity { get; } = capacity;

    /// <summary>The layers, bottom first.</summary>
    public IReadOnlyList<GasLayer> Layers => _layers;

    /// <summary>Units in the glass.</summary>
    public int Total { get; private set; }

    /// <summary>Units the glass still has room for.</summary>
    public int Room => Capacity - Total;

    /// <summary>Bumped on every change, for a mirror or a renderer to tell it moved on.</summary>
    public int Version { get; private set; }

    /// <summary>Units of <paramref name="gas"/> in every layer of it.</summary>
    public int AmountOf(ArcanaOrb gas)
    {
        var sum = 0;
        foreach (var layer in _layers)
            if (layer.Gas == gas) sum += layer.Amount;
        return sum;
    }

    /// <summary>Lays <paramref name="units"/> of <paramref name="gas"/> on top; false (and nothing added) when they do not
    /// fit or are not positive.</summary>
    public bool Add(ArcanaOrb gas, int units)
    {
        if (units <= 0 || units > Room) return false;
        if (_layers.Count > 0 && _layers[^1].Gas == gas)
            _layers[^1] = _layers[^1] with { Amount = _layers[^1].Amount + units };
        else
            _layers.Add(new GasLayer(gas, units));
        Total += units;
        Version++;
        return true;
    }

    /// <summary>Takes up to <paramref name="units"/> of <paramref name="gas"/>, from its highest layer down; returns how
    /// many it took. A layer taken to nothing goes, and the layers that met over it become one when they are the same gas.</summary>
    public int Take(ArcanaOrb gas, int units)
    {
        var taken = 0;
        for (var i = _layers.Count - 1; i >= 0 && taken < units; i--)
        {
            if (_layers[i].Gas != gas) continue;
            var share = Math.Min(units - taken, _layers[i].Amount);
            _layers[i] = _layers[i] with { Amount = _layers[i].Amount - share };
            taken += share;
        }
        if (taken == 0) return 0;
        Total -= taken;
        Settle();
        Version++;
        return taken;
    }

    /// <summary>
    /// One stir: the layers react as ring neighbors do in an open row (<see cref="RingReactions.ResolveRow"/>), the bottom
    /// and top layers being no neighbors. Two opposite neighbors destroy each other unit for unit (the larger keeps its
    /// rest); two neighbors that fuse give one unit of the fused gas, at the weaker tier, for each unit of each parent,
    /// lying between what is left of them. Whatever did not react stays as it was.
    /// </summary>
    public StirOutcome Stir(ArcanaCatalog catalog)
    {
        if (_layers.Count < 2) return default;
        var row = new ArcanaOrb?[_layers.Count];
        for (var i = 0; i < row.Length; i++) row[i] = _layers[i].Gas;
        var (_, reactions) = RingReactions.ResolveRow(row, closed: false, catalog);
        if (reactions.Count == 0) return default;

        var amounts = new int[_layers.Count];
        for (var i = 0; i < amounts.Length; i++) amounts[i] = _layers[i].Amount;
        // A fusion's product lies between its parents: above the lower one's rest
        var between = new GasLayer?[_layers.Count];
        int fused = 0, destroyed = 0;
        foreach (var reaction in reactions)
        {
            var share = Math.Min(amounts[reaction.First], amounts[reaction.Second]);
            amounts[reaction.First] -= share;
            amounts[reaction.Second] -= share;
            if (reaction.Fuses)
            {
                between[reaction.First] = new GasLayer(new ArcanaOrb(reaction.Result!, reaction.Tier), share);
                fused += share;
            }
            else
                destroyed += 2 * share;
        }

        var stirred = new List<GasLayer>(_layers.Count + reactions.Count);
        for (var i = 0; i < _layers.Count; i++)
        {
            stirred.Add(_layers[i] with { Amount = amounts[i] });
            if (between[i] is { } product) stirred.Add(product);
        }
        _layers.Clear();
        _layers.AddRange(stirred);
        Settle();
        Version++;
        return new StirOutcome(fused, destroyed);
    }

    /// <summary>Replaces the layers with <paramref name="layers"/> (bottom first, as a save or a snapshot holds them),
    /// dropping empty ones, joining same-gas neighbors and keeping no more than <see cref="Capacity"/> units.</summary>
    public void Load(IEnumerable<GasLayer> layers)
    {
        _layers.Clear();
        Total = 0;
        foreach (var layer in layers)
        {
            var units = Math.Min(layer.Amount, Room);
            if (units <= 0) continue;
            _layers.Add(layer with { Amount = units });
            Total += units;
        }
        Settle();
        Version++;
    }

    // Drops empty layers and joins same-gas neighbors, recounting the total
    private void Settle()
    {
        var write = 0;
        for (var read = 0; read < _layers.Count; read++)
        {
            var layer = _layers[read];
            if (layer.Amount <= 0) continue;
            if (write > 0 && _layers[write - 1].Gas == layer.Gas)
                _layers[write - 1] = _layers[write - 1] with { Amount = _layers[write - 1].Amount + layer.Amount };
            else
                _layers[write++] = layer;
        }
        _layers.RemoveRange(write, _layers.Count - write);
        var total = 0;
        foreach (var layer in _layers) total += layer.Amount;
        Total = total;
    }
}
