using System.Numerics;

namespace VoxelEngine.UI.Widgets;

/// <summary>Tells a double click from two clicks: the second must come soon after the first and close to it
/// (<see cref="WaypointConfig.DoubleClickSeconds"/>, <see cref="WaypointConfig.DoubleClickDistance"/>). A third click starts
/// over. GL-free.</summary>
public sealed class DoubleClick
{
    private Vector2 _at;
    private double _time;
    private bool _armed;

    /// <summary>One click at a canvas point, at a time in seconds; true when it completes a double click.</summary>
    public bool Click(Vector2 at, double time)
    {
        var second = _armed && time - _time <= WaypointConfig.DoubleClickSeconds
                            && Vector2.Distance(at, _at) <= WaypointConfig.DoubleClickDistance;
        _armed = !second;
        _at = at;
        _time = time;
        return second;
    }

    /// <summary>Something came between: the next click is a first one.</summary>
    public void Reset() => _armed = false;
}
