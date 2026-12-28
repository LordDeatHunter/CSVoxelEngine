using System;
using System.Collections.Generic;

namespace VoxelEngine.Simulation.Traps;

/// <summary>
/// The clocks of one structure's dart rows, each named by a <typeparamref name="TRow"/>: a row somebody set off shoots after
/// <see cref="TrapConfig.DartTellSeconds"/>, then rests for <see cref="TrapConfig.DartRearmSeconds"/>.
/// </summary>
internal sealed class DartRows<TRow> where TRow : notnull
{
    // Above zero the tell runs down, under it the rest runs up
    private readonly Dictionary<TRow, float> _clocks = [];
    private readonly List<TRow> _rows = [];

    /// <summary>Sets the row off; false while it is under way or rests.</summary>
    internal bool TrySetOff(TRow row) => _clocks.TryAdd(row, TrapConfig.DartTellSeconds);

    /// <summary>Runs the clocks, calling <paramref name="fire"/> for each row whose tell is over.</summary>
    internal void Update(float deltaTime, Action<TRow> fire)
    {
        _rows.Clear();
        _rows.AddRange(_clocks.Keys);
        foreach (var row in _rows)
        {
            var before = _clocks[row];
            var after = before > 0f ? before - deltaTime : before + deltaTime;
            if (before > 0f && after <= 0f)
            {
                fire(row);
                after = -TrapConfig.DartRearmSeconds;
            }
            if (before < 0f && after >= 0f) _clocks.Remove(row);
            else _clocks[row] = after;
        }
    }
}
