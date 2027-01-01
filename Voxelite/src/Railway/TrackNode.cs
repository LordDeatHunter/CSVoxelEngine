using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Railway;

/// <summary>
/// One point of the track graph: a position and a direction through it (a yaw and a grade, the rise per block run).
/// Spans hang off its two sides: on <see cref="Plus"/> those leaving along <see cref="Direction"/>, on
/// <see cref="Minus"/> those leaving against it. A cart that arrives on one side goes on along a span of the other;
/// a side with two or more spans is a switch, and <see cref="Selected"/> names the one it is set to. GL-free.
/// </summary>
public sealed class TrackNode(int id, Vector3 position, float yaw, float grade)
{
    public int Id { get; } = id;

    /// <summary>Where it is: the top of the rails' bed, on which the sleepers lie.</summary>
    public Vector3 Position { get; } = position;

    /// <summary>Its heading, in radians (<see cref="TrackHeading"/>).</summary>
    public float Yaw { get; } = yaw;

    /// <summary>How much the track rises per block along <see cref="Direction"/>.</summary>
    public float Grade { get; } = grade;

    /// <summary>The spans leaving along <see cref="Direction"/>.</summary>
    public List<int> Plus { get; } = [];

    /// <summary>The spans leaving against <see cref="Direction"/>.</summary>
    public List<int> Minus { get; } = [];

    /// <summary>The unit direction of its <see cref="Plus"/> side.</summary>
    public Vector3 Direction => Vector3.Normalize(TrackHeading.Horizontal(Yaw) + new Vector3(0f, Grade, 0f));

    /// <summary>The unit direction a span leaves this node in on side <paramref name="sign"/> (+1 or -1).</summary>
    public Vector3 Outward(int sign) => Direction * sign;

    /// <summary>The spans of side <paramref name="sign"/>.</summary>
    public List<int> Side(int sign) => sign > 0 ? Plus : Minus;

    /// <summary>The span a switch on side <paramref name="sign"/> is set to (0 when the side has none); a side with one
    /// span is always set to it.</summary>
    public int Selected(int sign)
    {
        var side = Side(sign);
        if (side.Count == 0) return 0;
        var chosen = sign > 0 ? _selectedPlus : _selectedMinus;
        return side.Contains(chosen) ? chosen : side[0];
    }

    /// <summary>Sets the switch of side <paramref name="sign"/> to <paramref name="spanId"/> (ignored for a span not on that side).</summary>
    public void Select(int sign, int spanId)
    {
        if (!Side(sign).Contains(spanId)) return;
        if (sign > 0) _selectedPlus = spanId;
        else _selectedMinus = spanId;
    }

    /// <summary>Whether either side is a switch.</summary>
    public bool IsSwitch => Plus.Count > 1 || Minus.Count > 1;

    /// <summary>Whether no span hangs off it any more.</summary>
    public bool IsBare => Plus.Count == 0 && Minus.Count == 0;

    private int _selectedPlus;
    private int _selectedMinus;
}
