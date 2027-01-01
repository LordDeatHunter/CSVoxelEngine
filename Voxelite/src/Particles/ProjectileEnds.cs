using System.Collections.Generic;
using VoxelEngine.Entities;

namespace VoxelEngine.Particles;

/// <summary>The projectiles of one item that ended since the last look, seen by their leaving the draw list
/// <paramref name="projectiles"/>, which the authoritative side and a client's mirror both have. Main thread only.</summary>
internal sealed class ProjectileEnds(ushort itemId, IReadOnlyList<ThrownProjectile> projectiles)
{
    private readonly List<ThrownProjectile> _ended = [];
    private List<ThrownProjectile> _flying = [];
    private List<ThrownProjectile> _stillFlying = [];

    /// <summary>The ones that ended since the last call; the list is reused by the next.</summary>
    internal IReadOnlyList<ThrownProjectile> Take()
    {
        _stillFlying.Clear();
        for (var i = 0; i < projectiles.Count; i++)
            if (projectiles[i].ItemId == itemId) _stillFlying.Add(projectiles[i]);
        _ended.Clear();
        for (var i = 0; i < _flying.Count; i++)
            if (!_stillFlying.Contains(_flying[i])) _ended.Add(_flying[i]);
        (_flying, _stillFlying) = (_stillFlying, _flying);
        return _ended;
    }
}
