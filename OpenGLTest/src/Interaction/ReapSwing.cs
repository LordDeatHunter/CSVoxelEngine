using VoxelEngine.Player;

namespace VoxelEngine.Interaction;

/// <summary>
/// A scythe's one swing (<see cref="SwordSwing.ScytheReap"/>), as the left click drives it: a press (or a held
/// button) with no swing in flight starts one; the blade strikes once, at the swing's impact; and the harvest
/// (<see cref="ScytheSweep"/>) is cut only when the whole swing has played out, its slow pull-back included, so a swing
/// cut short reaps nothing. No second swing starts before the first is over, which is what makes the scythe slow.
/// GL-free: the caller owns the model and tells this where the swing is.
/// </summary>
public sealed class ReapSwing
{
    private bool _struck;

    /// <summary>Whether a swing is in flight (from its start until its harvest).</summary>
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
            _struck = false;
            return ReapStep.Start;
        }

        if (!_struck && (!swinging || progress >= PlayerModel.SwordImpactProgress(SwordSwing.ScytheReap)))
        {
            _struck = true;
            return ReapStep.Strike;
        }

        if (swinging) return ReapStep.None;
        InFlight = false;
        return ReapStep.Harvest;
    }

    /// <summary>Abandons the swing in flight: it strikes nothing more and reaps nothing.</summary>
    public void Cancel() => InFlight = false;
}
