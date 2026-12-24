using System;
using VoxelEngine.Content.StatusEffects;

namespace VoxelEngine.Player.Climate;

/// <summary>
/// What the frost crystals on screen show, GL-free (<c>FrostVignetteRenderer</c> draws it). It follows the cold gauge
/// it is fed once a frame: the shown gauge settles on it over <see cref="ClimateConfig.FrostSmoothSeconds"/> (a
/// client's gauge arrives in <see cref="ClimateConfig.NetSteps"/> steps) and never falls faster than
/// <see cref="ClimateConfig.FrostMeltPerSecond"/>, so the crystals melt back rather than vanish; the crystals grow along
/// <see cref="ClimateTint.Frost"/> of it. A frostburned body with no cold around (a frost spell, a frost mob) shows at
/// least <see cref="ClimateConfig.FrostEffectGauge"/>. Each new cold hit (a changed
/// <see cref="ClimateExposure.ColdHits"/>) flashes the crystals red for <see cref="ClimateConfig.FrostFlashSeconds"/>.
/// </summary>
public sealed class FrostVignette
{
    private float _shown;
    private byte _hits;
    private bool _seenHits;

    /// <summary>The status effect a frost spell or a frost mob leaves, which shows the crystals faintly.</summary>
    public const string FrostburnEffect = "frostburn";

    /// <summary>Whether <paramref name="effectMask"/> (a player's <c>StatusEffect.Bit</c>s) holds the frostburn.</summary>
    public static bool IsFrostburned(ushort effectMask) =>
        StatusEffectRegistry.TryGet(FrostburnEffect, out var effect) && (effectMask & effect.Bit) != 0;

    /// <summary>The 0..1 crystal growth to draw; 0 draws nothing.</summary>
    public float Intensity { get; private set; }

    /// <summary>The 0..1 red flash of the latest cold hit, fading out.</summary>
    public float Flash { get; private set; }

    /// <summary>Advances the look by <paramref name="deltaTime"/> toward a cold gauge of <paramref name="cold"/> with
    /// <paramref name="coldHits"/> hits landed so far; <paramref name="frostburned"/> is whether the frostburn effect is
    /// on the body.</summary>
    public void Update(float deltaTime, float cold, byte coldHits, bool frostburned)
    {
        var dt = Math.Max(0f, deltaTime);
        var target = Math.Clamp(frostburned ? Math.Max(cold, ClimateConfig.FrostEffectGauge) : cold, 0f, 1f);
        var eased = _shown + (target - _shown) * (1f - MathF.Exp(-dt / ClimateConfig.FrostSmoothSeconds));
        _shown = eased < _shown ? Math.Max(eased, _shown - ClimateConfig.FrostMeltPerSecond * dt) : eased;
        // Melted down to nothing: settle at 0 so the pass stops drawing
        if (_shown < 1e-4f && target <= 0f)
            _shown = 0f;
        Intensity = ClimateTint.Frost(_shown);

        // The first frame only learns the count; a later change is a hit
        if (_seenHits && coldHits != _hits)
            Flash = 1f;
        else
            Flash = Math.Max(0f, Flash - dt / ClimateConfig.FrostFlashSeconds);
        _hits = coldHits;
        _seenHits = true;
    }
}
