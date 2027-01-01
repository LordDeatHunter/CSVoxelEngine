using System;

namespace VoxelEngine.WorldGen.Alps;

/// <summary>
/// The cross section of one flank of an alpine mountain, from its crest out to its foot, in shares of the mountain's own
/// rise: a few stretches of even grade, gentle foothills first, then the long slope, then the rock, joined softly. Scaled by
/// the rise, a lower mountain is narrower and never steeper.
/// </summary>
internal sealed class AlpineProfile
{
    // How far (shares of the rise) a joint between two stretches is rounded to both sides
    private const float Round = 0.07f;

    private readonly float[] _out;
    private readonly float[] _height;

    /// <summary>The stretches from the crest down: each one's grade (blocks per block) and the height share (1..0) it ends
    /// at; the last ends at 0.</summary>
    internal AlpineProfile(params (float Grade, float EndsAt)[] stretches)
    {
        _out = new float[stretches.Length + 1];
        _height = new float[stretches.Length + 1];
        _height[0] = 1f;
        for (var i = 0; i < stretches.Length; i++)
        {
            _height[i + 1] = stretches[i].EndsAt;
            _out[i + 1] = _out[i] + (_height[i] - stretches[i].EndsAt) / stretches[i].Grade;
        }
    }

    /// <summary>How far out the foot lies, in shares of the rise.</summary>
    internal float Reach => _out[^1];

    /// <summary>The height share <paramref name="distance"/> shares of the rise out from the crest.</summary>
    internal float At(float distance)
    {
        if (distance >= Reach + Round) return 0f;
        var round = MathF.Min(Round, distance);
        return 0.25f * (Sharp(distance - round) + Sharp(distance + round)) + 0.5f * Sharp(distance);
    }

    private float Sharp(float distance)
    {
        for (var i = 1; i < _out.Length; i++)
            if (distance < _out[i])
                return MathUtils.Lerp(_height[i - 1], _height[i], (distance - _out[i - 1]) / (_out[i] - _out[i - 1]));
        return 0f;
    }
}
