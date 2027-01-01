namespace VoxelEngine.Magic.Book;

/// <summary>
/// One scanner's hold on the authoritative side, GL-free: which thing the scan was begun on and when, so its
/// completion counts only for that thing and only once the hold lasted <see cref="BookConfig.ScanSeconds"/> on the
/// judge's own clock (less the slack it forgives). The twin of a client's fill; any completion ends it.
/// </summary>
public sealed class ScanProgress
{
    private string? _thing;
    private double _startedAt;

    /// <summary>Whether a hold is under way.</summary>
    public bool IsActive => _thing != null;

    /// <summary>Begins (or restarts) the hold on <paramref name="thing"/> at <paramref name="now"/>; a hold already on
    /// that thing keeps its start, so repeating the start never shortens the wait.</summary>
    public void Start(string thing, double now)
    {
        if (_thing == thing) return;
        _thing = thing;
        _startedAt = now;
    }

    /// <summary>Ends the hold on <paramref name="thing"/> at <paramref name="now"/>, whatever it answers: true when it
    /// was begun on that thing and lasted long enough, <paramref name="slack"/> seconds forgiven.</summary>
    public bool Complete(string thing, double now, double slack)
    {
        var held = _thing == thing && now - _startedAt >= BookConfig.ScanSeconds - slack;
        _thing = null;
        return held;
    }

    /// <summary>Drops the hold (the button was let go, the look left).</summary>
    public void Reset() => _thing = null;
}
