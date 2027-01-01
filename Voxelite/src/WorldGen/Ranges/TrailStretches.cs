using System;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// The kinds a trail runs through as it climbs: carved into the wall under hanging rock, standing out on a shoulder, and
/// plain ledge between two of them, each stretch of its own length. Walked once from the foot up by
/// <see cref="TrailTracer"/>; the steepness of the face along a stretch (<paramref name="slopes"/>, one a stride) decides
/// whether the wall can carry a roof.
/// </summary>
internal sealed class TrailStretches(ulong hash, float[] slopes)
{
    private int _index = -1;
    private float _start;
    private float _end;
    private int _kind;
    private int _last;
    private int _run;

    /// <summary>How much of the trail is carved and how much extrudes at <paramref name="along"/> blocks up it, which only
    /// ever grows from call to call.</summary>
    internal (float Carve, float Extrude) At(float along)
    {
        if (along >= _end) Next(along);
        if (_kind == 0) return (0f, 0f);
        const float ease = TrailRangeConfig.StretchEase;
        var share = MathUtils.SmoothStep(0f, ease, along - _start) * MathUtils.SmoothStep(0f, ease, _end - along);
        // The face may ease off along the stretch: too gentle a slope has no rock to hang over the trail
        if (_kind > 0)
            share *= MathUtils.SmoothStep(TrailRangeConfig.CarveMinSlope - 0.3f, TrailRangeConfig.CarveMinSlope,
                slopes[(int)(along / TrailWalk.Step)]);
        return _kind > 0 ? (share, 0f) : (0f, share);
    }

    // Every other stretch is plain; between them the trail goes into the wall and out of it in turn, as the face allows
    private void Next(float along)
    {
        _index++;
        _start = along;
        var length = SplitMix64.Unit(hash, 2 * _index);
        if ((_index & 1) == 0)
        {
            _kind = 0;
            _end = along + MathUtils.Lerp(TrailRangeConfig.MinPlain, TrailRangeConfig.MaxPlain, length);
            return;
        }
        _end = along + MathUtils.Lerp(TrailRangeConfig.MinStretch, TrailRangeConfig.MaxStretch, length);
        var slope = MeanSlope(along, _end);
        var wanted = SplitMix64.Unit(hash, 2 * _index + 1) < TrailRangeConfig.CarveShare ? 1 : -1;
        // Never a third of a kind in a row
        if (wanted == _last && _run >= 2) wanted = -wanted;
        _kind = wanted > 0 && slope >= TrailRangeConfig.CarveMinSlope ? 1 : slope >= TrailRangeConfig.ExtrudeMinSlope ? -1 : 0;
        _run = _kind == _last ? _run + 1 : 1;
        _last = _kind;
    }

    private float MeanSlope(float from, float to)
    {
        var first = (int)(from / TrailWalk.Step);
        var last = Math.Min((int)(to / TrailWalk.Step), slopes.Length - 1);
        var sum = 0f;
        for (var i = first; i <= last; i++) sum += slopes[i];
        return sum / (last - first + 1);
    }

    /// <summary>Whether a run of broken rim stands on the drop side at <paramref name="along"/> blocks up the trail.</summary>
    internal bool HasRim(float along) =>
        SplitMix64.Unit(SplitMix64.Mix(hash + (ulong)(along / TrailRangeConfig.RimRunBlocks)), 3) < TrailRangeConfig.RimShare;
}
