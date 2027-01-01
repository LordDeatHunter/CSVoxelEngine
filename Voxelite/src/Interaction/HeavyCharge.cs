using System;
using VoxelEngine.Items;

namespace VoxelEngine.Interaction;

/// <summary>What one frame of the attack button did to a blade's press (<see cref="HeavyCharge.Update"/>).</summary>
public enum HeavyChargeStep : byte
{
    /// <summary>Nothing new: waiting out the tap window, waiting to charge, charging, or idle.</summary>
    None,

    /// <summary>The button was released inside the tap window: a click, which the combo answers.</summary>
    Tap,

    /// <summary>The button outlasted the tap window and may charge: raise the blade.</summary>
    BeginCharge,

    /// <summary>Released with the blade up: bring the heavy blow down, as strong as <see cref="HeavyCharge.Share"/> of
    /// the charge makes it.</summary>
    Heavy,

    /// <summary>Released too late for a tap with the blade never raised: the press is no click, so it never continues a
    /// combo.</summary>
    Late,
}

/// <summary>
/// Tells a click from a hold on a blade, GL-free so the attack loop and the tests share it. A press opens a short tap
/// window (<see cref="CombatConfig.HeavyTapSeconds"/>): a release inside it is a <see cref="HeavyChargeStep.Tap"/>, the
/// only thing a combo goes on with. A hold past it begins the charge of a blade that has a heavy blow as soon as it may
/// (no swing still playing, the player can pay), and a release then is the <see cref="HeavyChargeStep.Heavy"/> blow, whose
/// <see cref="Share"/> grows until <see cref="HeavyProfile.ChargeSeconds"/> have passed since the blade went up; a late
/// release before it ever did is <see cref="HeavyChargeStep.Late"/>.
/// </summary>
public sealed class HeavyCharge
{
    private bool _pressed;
    private float _held;
    private float _charged;

    /// <summary>Whether the blade is raised and charging.</summary>
    public bool Charging { get; private set; }

    /// <summary>Whether a press is waiting to be told apart (inside the tap window, waiting to charge or charging).</summary>
    public bool Pending => _pressed;

    /// <summary>The share of a full charge, 0..1, the last <see cref="HeavyChargeStep.Heavy"/> blow was released with.</summary>
    public float Share { get; private set; }

    /// <summary>
    /// Feeds one frame: <paramref name="justPressed"/> opens a press, <paramref name="holding"/> is the button's state,
    /// <paramref name="heavy"/> the blade's heavy blow (null for a blade without one, which never charges) and
    /// <paramref name="canCharge"/> whether the blade could go up right now.
    /// </summary>
    public HeavyChargeStep Update(float deltaTime, bool justPressed, bool holding, HeavyProfile? heavy, bool canCharge)
    {
        if (justPressed && !_pressed)
        {
            _pressed = true;
            _held = 0f;
        }
        if (!_pressed) return HeavyChargeStep.None;

        if (!holding)
        {
            var step = Charging && heavy != null ? HeavyChargeStep.Heavy
                : _held < CombatConfig.HeavyTapSeconds ? HeavyChargeStep.Tap
                : HeavyChargeStep.Late;
            Share = heavy?.ShareOf(_charged) ?? 0f;
            Reset();
            return step;
        }

        _held += Math.Max(0f, deltaTime);
        if (Charging)
        {
            _charged += Math.Max(0f, deltaTime);
            return HeavyChargeStep.None;
        }

        if (heavy == null || !canCharge || _held < CombatConfig.HeavyTapSeconds) return HeavyChargeStep.None;
        Charging = true;
        return HeavyChargeStep.BeginCharge;
    }

    /// <summary>Drops any press and charge (the item was switched away, a guard came up).</summary>
    public void Reset()
    {
        _pressed = false;
        _held = 0f;
        _charged = 0f;
        Charging = false;
    }
}
