using System;
using System.Globalization;

namespace VoxelEngine.Entities.Dummies;

/// <summary>
/// Damage per second over a bout of blows: everything dealt since the bout's first hit, from anybody, over the time the
/// blows took. Each blow counts the wait to the next one, so a steady swing reads its true rate from the second blow on,
/// and nothing is spread over less than <see cref="DummyConfig.MinBoutSeconds"/>, so a first blow reads its own damage. The
/// number moves only with a hit: it is held when the blows stop, and a hit after
/// <see cref="DummyConfig.BoutGapSeconds"/> of quiet starts a new bout.
/// </summary>
public sealed class DamageMeter
{
    private double _clock;
    private double _firstBlow;
    private double _lastBlow;
    private double _lastHit;
    private long _dealt;
    private int _blows;

    /// <summary>The newest number: this bout's, or the last one's while nobody strikes.</summary>
    public float Dps { get; private set; }

    /// <summary>Whether a hit now would still count into the running bout.</summary>
    public bool InBout => _blows > 0 && _clock - _lastHit < DummyConfig.BoutGapSeconds;

    /// <summary>Lets time pass.</summary>
    public void Tick(float deltaTime) => _clock += deltaTime;

    /// <summary>Counts one hit of <paramref name="amount"/> and moves the number.</summary>
    public void Add(int amount)
    {
        if (!InBout)
        {
            _dealt = 0;
            _blows = 0;
        }

        if (_blows == 0) _firstBlow = _lastBlow = _clock;
        if (_blows == 0 || _clock - _lastBlow >= DummyConfig.SameBlowSeconds)
        {
            _blows++;
            _lastBlow = _clock;
        }
        _lastHit = _clock;
        _dealt += amount;

        var seconds = _blows > 1 ? (_lastBlow - _firstBlow) * _blows / (_blows - 1) : 0.0;
        Dps = (float)(_dealt / Math.Max(DummyConfig.MinBoutSeconds, seconds));
    }

    /// <summary>Shows a number counted elsewhere (a save's, a server's) with no bout running.</summary>
    public void Hold(float dps)
    {
        Dps = float.IsFinite(dps) ? MathF.Max(0f, dps) : 0f;
        _blows = 0;
    }

    /// <summary>A number as the sign writes it: a decimal while it is small, thousands and millions shortened.</summary>
    public static string Format(float dps)
    {
        var text = dps switch
        {
            <= 0f => "0",
            < 99.95f => dps.ToString("0.0", CultureInfo.InvariantCulture),
            < 9999.5f => dps.ToString("0", CultureInfo.InvariantCulture),
            < 999_950f => (dps / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + "k",
            _ => (dps / 1_000_000f).ToString("0.0", CultureInfo.InvariantCulture) + "M",
        };
        return text;
    }
}
