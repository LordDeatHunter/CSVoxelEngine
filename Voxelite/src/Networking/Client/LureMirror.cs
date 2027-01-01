using System.Collections.Generic;
using VoxelEngine.Simulation.Fishing;

namespace VoxelEngine.Networking.Client;

/// <summary>
/// A multiplayer client's copies of the server's fishing lures (<see cref="NetEntityKind.Lure"/> entries), its own
/// included, reconciled by network id each snapshot and flown on along their velocity between snapshots while airborne
/// (<see cref="FishingLure.DeadReckon"/>). They never fish: the server draws the fish, judges the bite and lands the
/// catch. Owned by <see cref="ClientMirror"/>; main thread only.
/// </summary>
internal sealed class LureMirror
{
    private readonly Dictionary<int, FishingLure> _byId = [];
    private readonly HashSet<int> _seen = [];
    private readonly List<int> _removals = [];
    private readonly List<FishingLure> _lures = [];

    /// <summary>Every mirrored lure, for the draw and the lines.</summary>
    public IReadOnlyList<FishingLure> Lures => _lures;

    /// <summary>Takes the snapshot's lures: a known one follows the server's state, a new one appears, an unlisted one
    /// goes (reeled in).</summary>
    public void Apply(IReadOnlyList<NetEntity> entities)
    {
        _seen.Clear();
        foreach (var entry in entities)
        {
            if (entry.Kind != NetEntityKind.Lure) continue;
            _seen.Add(entry.Id);
            if (!_byId.TryGetValue(entry.Id, out var lure))
                _byId[entry.Id] = lure = new FishingLure(entry.Ammo, entry.Position, entry.Velocity, entry.ItemId);
            lure.Mirror(entry.Position, entry.Velocity, (entry.Health & NetEntity.NetLureFloating) != 0,
                (entry.Health & NetEntity.NetLureBitten) != 0, entry.ItemId);
        }
        _removals.Clear();
        foreach (var id in _byId.Keys)
            if (!_seen.Contains(id)) _removals.Add(id);
        foreach (var id in _removals) _byId.Remove(id);
        _lures.Clear();
        _lures.AddRange(_byId.Values);
    }

    /// <summary>Flies the airborne copies on between snapshots.</summary>
    public void Advance(float deltaTime)
    {
        foreach (var lure in _lures) lure.DeadReckon(deltaTime);
    }
}
