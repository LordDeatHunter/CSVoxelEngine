using System;
using VoxelEngine.Items;

namespace VoxelEngine.Interaction;

/// <summary>What one frame of the attack button did to a blade's charge (<see cref="HeavyCharge.Update"/>).</summary>
public enum HeavyChargeStep : byte
{
    /// <summary>Nothing new: waiting out the tap window, charging, or idle.</summary>
    None,

    /// <summary>The button was released inside the tap window: swing the ordinary chain.</summary>
    Tap,

    /// <summary>The button outlasted the tap window: raise the blade and start charging.</summary>
    BeginCharge,

    /// <summary>Released once fully charged: bring the heavy blow down.</summary>
    Heavy,

    /// <summary>Released before the charge was full: the charge drops and the ordinary chain swings.</summary>
    Early,
}

/// <summary>
/// Tells a tap from a hold on a blade that has a charged heavy attack, GL-free so the attack loop and the tests share it.
/// A press opens a short tap window (<see cref="CombatConfig.HeavyTapSeconds"/>): a release inside it is a
/// <see cref="HeavyChargeStep.Tap"/>; a hold past it begins the charge when the player can afford the blow (else it waits
/// for the release and taps), and a release then is the <see cref="HeavyChargeStep.Heavy"/> blow once
/// <see cref="HeavyProfile.ChargeSeconds"/> have charged, or an <see cref="HeavyChargeStep.Early"/> release before.
/// </summary>
public sealed class HeavyCharge
{
    private bool _pressed;
    private float _held;

    /// <summary>Whether the blade is raised and charging.</summary>
    public bool Charging { get; private set; }

    /// <summary>How full the charge is, 0..1 (0 when not charging).</summary>
    public float Charge { get; private set; }

    /// <summary>Whether a press is waiting to be told apart (inside the tap window or charging).</summary>
    public bool Pending => _pressed;

    /// <summary>
    /// Feeds one frame: <paramref name="justPressed"/> opens a press, <paramref name="holding"/> is the button's state,
    /// and <paramref name="canAfford"/> whether the player could pay <paramref name="profile"/>'s blow right now.
    /// </summary>
    public HeavyChargeStep Update(float deltaTime, bool justPressed, bool holding, HeavyProfile profile, bool canAfford)
    {
        if (justPressed && !_pressed)
        {
            _pressed = true;
            _held = 0f;
        }
        if (!_pressed) return HeavyChargeStep.None;

        if (!holding)
        {
            var step = !Charging ? HeavyChargeStep.Tap : Charge >= 1f ? HeavyChargeStep.Heavy : HeavyChargeStep.Early;
            Reset();
            return step;
        }

        _held += Math.Max(0f, deltaTime);
        if (!Charging)
        {
            if (_held < CombatConfig.HeavyTapSeconds || !canAfford) return HeavyChargeStep.None;
            Charging = true;
            return HeavyChargeStep.BeginCharge;
        }
        Charge = Math.Clamp((_held - CombatConfig.HeavyTapSeconds) / Math.Max(1e-3f, profile.ChargeSeconds), 0f, 1f);
        return HeavyChargeStep.None;
    }

    /// <summary>Drops any press and charge (the item was switched away, a guard came up).</summary>
    public void Reset()
    {
        _pressed = false;
        _held = 0f;
        Charging = false;
        Charge = 0f;
    }
}
