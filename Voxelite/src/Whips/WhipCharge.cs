using System;

namespace VoxelEngine.Whips;

/// <summary>What one frame of the attack button did with a whip (<see cref="WhipCharge.Update"/>).</summary>
public enum WhipStep : byte
{
    /// <summary>Nothing new.</summary>
    None,

    /// <summary>The button went down: the whip is wound up.</summary>
    Raise,

    /// <summary>Let go before the wind-up was over: the whip comes down and strikes nothing.</summary>
    Cancel,

    /// <summary>Let go after it, or held to the full: the lash rolls out.</summary>
    Lash,

    /// <summary>The lash cracks: the blow lands, as strong as <see cref="WhipCharge.Share"/>.</summary>
    Land,
}

/// <summary>
/// The hold of a whip's attack, GL-free so the attack loop and the tests share it: the wind-up
/// (<see cref="WhipProfile.WindupSeconds"/>), in which letting go cancels; the charge up to
/// <see cref="WhipProfile.FullSeconds"/>, in which it lets the lash go; the lash itself, which nothing takes back; and a
/// short rest, after which a button still held winds the whip up again.
/// </summary>
public sealed class WhipCharge
{
    private enum Phase : byte { Idle, Raised, Lashing, Resting }

    private Phase _phase;
    private float _seconds;

    /// <summary>Whether the whip is held up.</summary>
    public bool IsRaised => _phase == Phase.Raised;

    /// <summary>Whether the lash is on its way out, its blow not landed yet.</summary>
    public bool IsLashing => _phase == Phase.Lashing;

    /// <summary>The share of a full hold, 0..1, the last lash was let go with.</summary>
    public float Share { get; private set; }

    /// <summary>Feeds one frame of the button's state (<paramref name="holding"/>) to the held <paramref name="whip"/>.</summary>
    public WhipStep Update(float deltaTime, bool holding, WhipProfile whip)
    {
        _seconds += MathF.Max(0f, deltaTime);
        switch (_phase)
        {
            case Phase.Idle when holding:
                Enter(Phase.Raised);
                return WhipStep.Raise;
            case Phase.Raised when !holding && _seconds < whip.WindupSeconds:
                Enter(Phase.Idle);
                return WhipStep.Cancel;
            case Phase.Raised when !holding || _seconds >= whip.FullSeconds:
                Share = whip.ShareOf(_seconds);
                Enter(Phase.Lashing);
                return WhipStep.Lash;
            case Phase.Lashing when _seconds >= WhipConfig.LashSeconds:
                Enter(Phase.Resting);
                return WhipStep.Land;
            case Phase.Resting when _seconds >= WhipConfig.RestSeconds:
                Enter(Phase.Idle);
                return WhipStep.None;
            default:
                return WhipStep.None;
        }
    }

    /// <summary>Drops the hold and any lash in flight (the item was switched away, a guard came up).</summary>
    public void Reset() => Enter(Phase.Idle);

    private void Enter(Phase phase)
    {
        _phase = phase;
        _seconds = 0f;
    }
}
