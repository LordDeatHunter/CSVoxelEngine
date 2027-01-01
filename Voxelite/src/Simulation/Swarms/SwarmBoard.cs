using System.Collections.Generic;

namespace VoxelEngine.Simulation.Swarms;

/// <summary>
/// The swarms there are to show right now, GL-free: the authoritative side posts its own every update, a client takes its
/// server's last list and moves each along its velocity until the next. One no longer listed is gone.
/// </summary>
public sealed class SwarmBoard
{
    private readonly List<SwarmView> _views = [];

    // Whether there is something new to send, and whether it is too much of a change to wait for the next turn
    private bool _dirty;
    private bool _urgent;
    private float _sinceSent;

    /// <summary>The swarms to show.</summary>
    public IReadOnlyList<SwarmView> Views => _views;

    internal void Post(IReadOnlyList<Swarm> swarms, float deltaTime)
    {
        _sinceSent += deltaTime;
        if (swarms.Count == 0 && _views.Count == 0) return;
        _urgent |= swarms.Count != _views.Count;
        for (var i = 0; i < swarms.Count && !_urgent; i++)
            _urgent = swarms[i].Id != _views[i].Id || swarms[i].Phase != _views[i].Phase;
        _views.Clear();
        foreach (var swarm in swarms) _views.Add(swarm.View);
        _dirty = true;
    }

    /// <summary>Replaces the list with a server's.</summary>
    public void Mirror(IReadOnlyList<SwarmView> views)
    {
        _views.Clear();
        _views.AddRange(views);
    }

    /// <summary>Moves every mirrored swarm along its velocity for <paramref name="deltaTime"/> seconds.</summary>
    public void Advance(float deltaTime)
    {
        for (var i = 0; i < _views.Count; i++)
            _views[i] = _views[i] with { Position = _views[i].Position + _views[i].Velocity * deltaTime };
    }

    /// <summary>Whether the list is to be sent now: at once when a swarm came, went or changed what it is about, else every
    /// <see cref="SwarmConfig.NetGapSeconds"/> while there are any. Asking clears it.</summary>
    public bool TakeDue()
    {
        if (!_urgent && !(_dirty && _sinceSent >= SwarmConfig.NetGapSeconds)) return false;
        (_dirty, _urgent, _sinceSent) = (false, false, 0f);
        return true;
    }
}
