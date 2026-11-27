using VoxelEngine.Player;

namespace VoxelEngine.Interaction;

/// <summary>
/// A scythe's one swing (<see cref="SwordSwing.ScytheReap"/>), as the left click drives it: a press (or a held
/// button) with no swing in flight starts one; the blade lands once, at the swing's impact, halfway through its sweep
/// from the right across to the left: the mobs it reaches are struck and its harvest (<see cref="ScytheSweep"/>) is cut
/// there, so a swing cut short before it reaps nothing. No second swing starts before the first is over, its slow
/// pull-back included, which is what makes the scythe slow.
/// GL-free: the caller owns the model and tells this where the swing is.
/// </summary>
public sealed class ReapSwing
{
    private bool _landed;

    /// <summary>Whether a swing is in flight (from its start until its pull-back is over).</summary>
    public bool InFlight { get; private set; }

    /// <summary>
    /// Advances the swing. <paramref name="wanted"/> is whether the button is down, <paramref name="swinging"/> and
    /// <paramref name="progress"/> the model's own swing clock (<see cref="PlayerModel.IsSwordSwinging"/>,
    /// <see cref="PlayerModel.SwordProgress"/>). At most one step comes back per update.
    /// </summary>
    public ReapStep Update(bool wanted, bool swinging, float progress)
    {
        if (!InFlight)
        {
            if (!wanted) return ReapStep.None;
            InFlight = true;
            _landed = false;
            return ReapStep.Start;
        }

        if (!_landed && (!swinging || progress >= PlayerModel.SwordImpactProgress(SwordSwing.ScytheReap)))
        {
            _landed = true;
            return ReapStep.Land;
        }

        if (!swinging) InFlight = false;
        return ReapStep.None;
    }

    /// <summary>Abandons the swing in flight: a blade that has not landed yet strikes and reaps nothing.</summary>
    public void Cancel() => InFlight = false;
}
