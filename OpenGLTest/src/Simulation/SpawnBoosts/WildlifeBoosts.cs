using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Simulation.SpawnBoosts;

/// <summary>
/// The spawn boosts of the wild animals (<see cref="SpawnBoostTable"/>'s rows of the species a
/// <see cref="WildlifeManager"/> runs: fish at a shore and at sea, crabs on a sandy shore), on a
/// <see cref="SpawnBoostClock"/> beside the manager's ordinary turns: each turn that came round for a player places a
/// swimmer in the water of the rule's ring, or a walker on ground of it that the species' own land rules give it (so a
/// crab only on a beach), every one marked boosted (<see cref="RealmMob.IsBoosted"/>). Authoritative side, main thread.
/// </summary>
public sealed class WildlifeBoosts
{
    private readonly WildlifeManager _wildlife;
    private readonly MobCaps _caps;
    private readonly SpawnBoostClock _clock =
        new(SpawnBoostTable.RulesFor(static name => WildlifeSpecies.KindOf(name) != null));
    private readonly List<(IMobTarget Target, SpawnBoostRule Rule)> _turns = [];
    private readonly Func<SpawnBoostRule, IMobTarget, int> _living;
    private readonly Func<IMobTarget, SpawnPlace> _judge;
    private ChunkManager? _chunks;

    /// <summary>Runs the boosts of <paramref name="wildlife"/>'s species under its <paramref name="caps"/>.</summary>
    public WildlifeBoosts(WildlifeManager wildlife, MobCaps caps)
    {
        _wildlife = wildlife;
        _caps = caps;
        _living = (rule, target) => _wildlife.LivingOfRuleWithin(rule, target.Eye);
        _judge = target => Places?.Invoke(target) ?? SpawnPlaces.Judge(_chunks!, target.Eye, null);
    }

    /// <summary>Test seam: where a player stands; null judges the world round them (<see cref="SpawnPlaces.Judge"/>).</summary>
    internal Func<IMobTarget, SpawnPlace>? Places { get; set; }

    /// <summary>The place <paramref name="target"/> was last judged in.</summary>
    public SpawnPlace PlaceOf(IMobTarget target) => _clock.PlaceOf(target);

    /// <summary>Advances the boosts' clocks by <paramref name="deltaTime"/> and spawns every turn that came round.</summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        _chunks = chunks;
        _clock.Tick(deltaTime, targets, _caps.NaturalSpawns, _judge, _living, _turns);
        foreach (var (target, rule) in _turns)
        {
            bool Boosted(WildlifeKind kind) =>
                rule.Boosts(WildlifeSpecies.NameOf(kind)) && !WildlifeSpecies.IsCritter(kind) && _wildlife.Runs(kind);
            if (_wildlife.TrySpawnSea(chunks, target, rule.SpawnMinRadiusBlocks, rule.SpawnMaxRadiusBlocks,
                    rule.SpawnTries, kind => WildlifeSpecies.Swims(kind) && Boosted(kind), boosted: true))
                continue;
            TrySpawnOnLand(chunks, target, rule, kind => !WildlifeSpecies.Swims(kind) && Boosted(kind));
        }
    }

    // A land turn: the first column of the rule's ring whose land rules give one of its walkers (rolled before the
    // costly light test) takes a group of it (a miniboss alone), each mate on a dry floor near the first that the same
    // rules would give it
    private void TrySpawnOnLand(ChunkManager chunks, IMobTarget target, SpawnBoostRule rule,
        Func<WildlifeKind, bool> boosted)
    {
        var kind = default(WildlifeKind);
        bool Hosts(int cx, int cy, int cz)
        {
            if (_wildlife.PickLand(chunks, cx, cy, cz, boosted) is not { } picked) return false;
            kind = picked;
            return true;
        }

        if (!MobSpawner.TryFindSurfaceSpawn(chunks, SpawnOrigin.Of(target), rule.SpawnMinRadiusBlocks,
                rule.SpawnMaxRadiusBlocks, rule.SpawnTries, out var x, out var groundY, out var z, accepts: Hosts))
            return;
        if (_wildlife.Place(chunks, kind, x, groundY, z) is not { } first) return;
        first.IsBoosted = true;
        if (first.Type.IsMiniboss) return;

        var group = Random.Shared.Next(rule.GroupMin, rule.GroupMax + 1);
        var spread = WildlifeConfig.CompanySpreadBlocks;
        for (var i = 1; i < group; i++)
        {
            var nx = x + Random.Shared.Next(-spread, spread + 1);
            var nz = z + Random.Shared.Next(-spread, spread + 1);
            if (!MobSpawner.TryScanFloor(chunks, nx, groundY + 3, nz, 6, out var floorY)) continue;
            if (_wildlife.PickLand(chunks, nx, floorY, nz, other => other == kind) == null) continue;
            _wildlife.Place(chunks, kind, nx, floorY, nz)?.IsBoosted = true;
        }
    }
}
