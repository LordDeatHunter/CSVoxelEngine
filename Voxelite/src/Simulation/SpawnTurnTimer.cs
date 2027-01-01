using System.Collections.Generic;
using VoxelEngine.Entities;

namespace VoxelEngine.Simulation;

/// <summary>
/// One ring spawner's clock: it comes round every so many seconds (sooner under a haste above 1) while its cap
/// allows, and hands out the targets in turn (round-robin), so each player's surroundings are searched as often as
/// any other's. Main thread only.
/// </summary>
public sealed class SpawnTurnTimer
{
    private float _timer;
    private int _cursor;

    /// <summary>
    /// True once per <paramref name="intervalSeconds"/> (the clock runs <paramref name="haste"/> times as fast)
    /// while <paramref name="allowed"/>, with the next of <paramref name="targets"/> in turn; a turn that comes
    /// round with nobody in play is spent.
    /// </summary>
    public bool TryTake(float deltaTime, IReadOnlyList<IMobTarget> targets, float intervalSeconds, bool allowed,
        float haste, out IMobTarget target)
    {
        target = null!;
        if (!allowed) return false;

        _timer += deltaTime * haste;
        if (_timer < intervalSeconds) return false;
        _timer = 0f;

        if (targets.Count == 0) return false;
        var index = _cursor % targets.Count;
        _cursor = index + 1;
        target = targets[index];
        return true;
    }
}
