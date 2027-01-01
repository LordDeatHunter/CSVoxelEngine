using System;
using VoxelEngine.Config;

namespace VoxelEngine.Player;

/// <summary>
/// Turns a steady burn into whole points of damage (GL-free): one blow every <see cref="HeatConfig.BurnTickSeconds"/>, and
/// what protection leaves of a point adds up until it makes a whole one. A moment without burning clears it.
/// </summary>
public struct BurnClock
{
    private float _timer;
    private float _debt;

    /// <summary>Advances a burn of <paramref name="damagePerSecond"/> (0 for none) and returns the points due now;
    /// <paramref name="begins"/> is true on the step the burning starts.</summary>
    public int Step(float deltaTime, float damagePerSecond, out bool begins)
    {
        begins = false;
        if (damagePerSecond <= 0f)
        {
            Clear();
            return 0;
        }

        begins = _timer == 0f && _debt == 0f;
        var elapsed = Math.Max(0f, deltaTime);
        _timer += elapsed;
        _debt += damagePerSecond * elapsed;
        if (_timer < HeatConfig.BurnTickSeconds) return 0;
        _timer -= HeatConfig.BurnTickSeconds;
        var points = (int)MathF.Floor(_debt + 1e-3f);
        if (points <= 0) return 0;
        _debt = MathF.Max(0f, _debt - points);
        return points;
    }

    /// <summary>Forgets the burn so far.</summary>
    public void Clear() => _timer = _debt = 0f;
}
