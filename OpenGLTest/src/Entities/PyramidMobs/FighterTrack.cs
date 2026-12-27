using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>
/// What the pharaoh's fight remembers of one fighter: the ground they last stood on, how long they have kept out of his reach
/// without a move meant for them (<see cref="Neglect"/>) and how often he had to answer that lately, which shortens his
/// patience (<see cref="Patience"/>), and which of his blows spare them a moment longer.
/// </summary>
internal sealed class FighterTrack(IMobTarget target, float ground)
{
    private readonly List<(PharaohMarkKind Kind, float Left)> _spared = [];
    private float _close;
    private int _answers;

    /// <summary>The fighter.</summary>
    public IMobTarget Target => target;

    /// <summary>The height of what they last stood on: a mark meant for them lies there, even while they jump.</summary>
    public float GroundY { get; private set; } = ground;

    /// <summary>Seconds they have been out of his reach since a move was last meant for them.</summary>
    public float Neglect { get; private set; }

    /// <summary>Seconds nothing of his can strike them.</summary>
    public float Mercy { get; private set; }

    /// <summary>How long he lets them keep away now.</summary>
    public float Patience => MathF.Max(PharaohMovesConfig.LeastPatienceSeconds,
        PharaohMovesConfig.PatienceSeconds - PharaohMovesConfig.PatienceStep * _answers);

    /// <summary>Their feet.</summary>
    public Vector3 Feet => target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);

    /// <summary>The ground under them.</summary>
    public Vector3 Ground => new(target.Eye.X, GroundY, target.Eye.Z);

    /// <summary>One frame: <paramref name="floor"/> is the hall's own, <paramref name="inReach"/> whether he can reach
    /// them where he stands.</summary>
    public void Tick(float deltaTime, float floor, bool inReach)
    {
        var feet = Feet.Y;
        GroundY = target.IsGrounded ? MathF.Max(floor, feet) : MathF.Max(floor, MathF.Min(GroundY, feet));
        Neglect = inReach ? 0f : Neglect + deltaTime;
        _close = inReach ? _close + deltaTime : 0f;
        if (_close >= PharaohMovesConfig.ForgiveSeconds) _answers = 0;
        Mercy = MathF.Max(0f, Mercy - deltaTime);
        for (var i = _spared.Count - 1; i >= 0; i--)
        {
            var (kind, left) = _spared[i];
            if (left <= deltaTime) _spared.RemoveAt(i);
            else _spared[i] = (kind, left - deltaTime);
        }
    }

    /// <summary>A move was meant for them.</summary>
    public void Answered()
    {
        if (Neglect >= Patience) _answers++;
        Neglect = 0f;
    }

    /// <summary>Spares them everything for <paramref name="seconds"/>.</summary>
    public void Pity(float seconds) => Mercy = MathF.Max(Mercy, seconds);

    /// <summary>Spares them blows of <paramref name="kind"/> for <paramref name="seconds"/>.</summary>
    public void Spare(PharaohMarkKind kind, float seconds) => _spared.Add((kind, seconds));

    /// <summary>Whether a blow of <paramref name="kind"/> passes them by.</summary>
    public bool IsSpared(PharaohMarkKind kind)
    {
        if (Mercy > 0f) return true;
        foreach (var (spared, _) in _spared)
            if (spared == kind) return true;
        return false;
    }
}
