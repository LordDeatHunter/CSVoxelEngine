using System;
using VoxelEngine.Items;

namespace VoxelEngine.Whips;

/// <summary>
/// The server's own clock of a player's whip, which decides whether its lash may land and how strong it is: it starts when
/// the client raises the whip and stops when it lets the lash go. A lash let go before the wind-up was over never lands,
/// each hold is good for one blow, and the client's claim counts only as far as this clock had time for it. GL-free.
/// </summary>
public sealed class WhipClock
{
    private double _raisedAt;
    private double _letGoAt = double.NaN;
    // The raised whip's item, 0 with none up
    private ushort _whipId;

    /// <summary>The player wound <paramref name="whip"/> up at <paramref name="now"/>; doing it again starts over.</summary>
    public void Raise(Item whip, double now)
    {
        _whipId = whip.Id;
        _raisedAt = now;
        _letGoAt = double.NaN;
    }

    /// <summary>The whip came down unstruck.</summary>
    public void Drop() => _whipId = 0;

    /// <summary>The player let the lash of <paramref name="held"/> go at <paramref name="now"/>. False, and nothing to land,
    /// when it was not wound up long enough, <paramref name="slackSeconds"/> of network jitter forgiven.</summary>
    public bool LetGo(Item? held, double now, double slackSeconds)
    {
        if (held?.Whip is not { } whip || held.Id != _whipId || !double.IsNaN(_letGoAt)) return false;
        if (now - _raisedAt + slackSeconds < whip.WindupSeconds) return false;
        _letGoAt = now;
        return true;
    }

    /// <summary>The share of a full hold the landing lash of <paramref name="held"/> has: the <paramref name="claimed"/> one,
    /// at most what the time it was held up allows. Null when no lash was let go. The hold is spent either way.</summary>
    public float? Land(Item? held, float claimed, double slackSeconds)
    {
        var letGo = _whipId != 0 && held?.Id == _whipId && !double.IsNaN(_letGoAt);
        Drop();
        if (!letGo || held?.Whip is not { } whip) return null;
        return Math.Clamp(claimed, 0f, whip.ShareOf((float)(_letGoAt - _raisedAt + slackSeconds)));
    }
}
