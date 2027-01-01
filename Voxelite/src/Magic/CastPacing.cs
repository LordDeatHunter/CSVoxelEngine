namespace VoxelEngine.Magic;

/// <summary>
/// One caster's cast pace: two deliveries are at least the spell's interval apart
/// (<see cref="Arcana.Casting.CircleCastRules.IntervalSeconds"/>: the cast cooldown, or the tick of a channeled
/// spell). The clock is passed in (the world's update time, or a server's elapsed time), so the rule needs no
/// wall clock. A server forgives a little network jitter through the slack; the local player passes none.
/// It also remembers whether the last delivery continued a held channel.
/// </summary>
public sealed class CastPacing
{
    private double _lastCastAt = double.NegativeInfinity;
    private bool _lastChanneled;

    /// <summary>
    /// Whether a delivery at <paramref name="now"/> keeps <paramref name="intervalSeconds"/> since the last
    /// one, less <paramref name="slackSeconds"/>. Only asks: it never records the cast.
    /// </summary>
    public bool IsReady(double now, double slackSeconds, double intervalSeconds) =>
        now - _lastCastAt + slackSeconds >= intervalSeconds;

    /// <summary>
    /// Whether the last recorded delivery continued a channel rather than starting a cast: it was channeled
    /// and so was the one before it, no more than <see cref="SpellConfig.ChannelLapseSeconds"/> earlier.
    /// </summary>
    public bool Continued { get; private set; }

    /// <summary>Records a delivery at <paramref name="now"/>, which the next one is measured from.</summary>
    public void Mark(double now, bool channeled = false)
    {
        Continued = channeled && _lastChanneled && now - _lastCastAt <= SpellConfig.ChannelLapseSeconds;
        _lastChanneled = channeled;
        _lastCastAt = now;
    }
}
