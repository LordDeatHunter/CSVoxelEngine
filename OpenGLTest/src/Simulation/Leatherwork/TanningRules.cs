using VoxelEngine.Content.Stations;

namespace VoxelEngine.Simulation.Leatherwork;

/// <summary>
/// The tanning vat's rules, GL-free: a batch of inputs tans while the vat holds water and its bath's tannin for every
/// input (<see cref="TanningBath.TanninPerInput"/>), and pauses (keeping its progress) whenever either runs short. The
/// batch finishes after its bath's seconds: every input becomes <see cref="TanningBath.ResultPerInput"/> of the result,
/// its tannin is spent and the water is used up. Nothing is ever lost to a pause.
/// </summary>
public static class TanningRules
{
    /// <summary>Whether the vat's batch is tanning now: inputs in it, water, and its bath's tannin for each input.</summary>
    public static bool CanTan(TanningVatManager.VatState state) =>
        state.Hides > 0 && state.Water && state.Bath is { } bath && state.Bark >= TanninNeeded(state, bath);

    /// <summary>The tannin units the batch in the vat needs and spends.</summary>
    public static int TanninNeeded(TanningVatManager.VatState state, TanningBath bath) => state.Hides * bath.TanninPerInput;

    /// <summary>How far the batch is, 0..1.</summary>
    public static float Progress01(TanningVatManager.VatState state, TanningBath bath) =>
        state.Progress >= bath.Seconds ? 1f : state.Progress / bath.Seconds;

    /// <summary>
    /// Runs the batch for <paramref name="deltaTime"/> seconds when it can tan (<see cref="CanTan"/>), else leaves it
    /// paused. Returns whether the batch finished: its inputs became the result waiting to be collected, its tannin and
    /// water were spent and the progress starts over.
    /// </summary>
    public static bool Step(TanningVatManager.VatState state, float deltaTime)
    {
        if (deltaTime <= 0f || !CanTan(state) || state.Bath is not { } bath) return false;
        state.Progress += deltaTime;
        if (state.Progress < bath.Seconds) return false;

        state.Leather += state.Hides * bath.ResultPerInput;
        state.Bark -= TanninNeeded(state, bath);
        state.Hides = 0;
        state.Water = false;
        state.Progress = 0f;
        return true;
    }
}
