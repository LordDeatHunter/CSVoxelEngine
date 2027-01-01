using System;
using System.Numerics;

namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>Which blow a <see cref="TRex"/> strikes next, and when it may: every one waits out its own cooldown, and all of them
/// the pause after the last. Its actions are the <see cref="TRex"/>'s own numbers.</summary>
internal sealed class TRexBlows
{
    private float _pause;
    private float _biteIn;
    private float _grabIn;
    private float _tailIn;
    private float _stompIn;
    private float _roarIn;
    private float _chargeIn;
    private float _ramIn;

    /// <summary>Whether it gets its breath back from the last blow.</summary>
    public bool IsPausing => _pause > 0f;

    /// <summary>Whether it may ram the rock.</summary>
    public bool MayRam => _ramIn <= 0f;

    /// <summary>Counts <paramref name="deltaTime"/> down; <paramref name="striking"/>, a blow's own clip is no pause.</summary>
    public void Tick(float deltaTime, bool striking)
    {
        Count(ref _biteIn);
        Count(ref _grabIn);
        Count(ref _tailIn);
        Count(ref _stompIn);
        Count(ref _roarIn);
        Count(ref _chargeIn);
        Count(ref _ramIn);
        if (!striking) Count(ref _pause);

        void Count(ref float left) => left = MathF.Max(0f, left - deltaTime);
    }

    /// <summary>It just got up with a roar: neither another nor the worst of the rest at once.</summary>
    public void OnWoken()
    {
        _roarIn = TRexConfig.RoarCooldownSeconds;
        _grabIn = TRexConfig.GrabCooldownSeconds * 0.4f;
        _chargeIn = TRexConfig.ChargeCooldownSeconds * 0.3f;
    }

    /// <summary>It rams the rock now.</summary>
    public void OnRam() => _ramIn = TRexConfig.RamCooldownSeconds;

    /// <summary>The first due blow that would land, by its action, or null: on a target <paramref name="dist"/> away whose eye
    /// is at <paramref name="eye"/> beside a body standing at <paramref name="feet"/> and facing <paramref name="facing"/>;
    /// <paramref name="sees"/> whether nothing stands between.</summary>
    public int? Choose(Vector3 feet, Vector3 facing, Vector3 eye, float dist, bool sees)
    {
        if (IsPausing) return null;
        var (ahead, across, rise) = TRexBody.Local(eye - feet, facing);
        var before = ahead > 0f && across < ahead * 0.55f;

        if (dist <= TRexConfig.StompTriggerBlocks && MathF.Abs(rise) <= TRexConfig.StompHeightBlocks && _stompIn <= 0f)
            return Begin(TRex.StompAction, ref _stompIn, TRexConfig.StompCooldownSeconds);
        if (ahead < 0f && _tailIn <= 0f && TRexBody.Reaches(TRexBlow.Tail, feet, facing, eye))
            return Begin(TRex.TailAction, ref _tailIn, TRexConfig.TailCooldownSeconds);
        if (!sees) return null;

        var lungeFrom = TRexConfig.BiteFarBlocks + TRexConfig.LungeBlocks;
        if (before && ahead >= TRexConfig.BiteNearBlocks && ahead <= lungeFrom && rise >= -TRexConfig.LowBlocks)
        {
            if (ahead >= TRexConfig.GrabNearBlocks && rise <= TRexConfig.GrabHighBlocks && _grabIn <= 0f)
                return Begin(TRex.GrabAction, ref _grabIn, TRexConfig.GrabCooldownSeconds);
            if (rise <= TRexConfig.BiteHighBlocks && _biteIn <= 0f)
                return Begin(TRex.BiteAction, ref _biteIn, TRexConfig.BiteCooldownSeconds);
        }
        if (_roarIn <= 0f && dist >= TRexConfig.RoarNearBlocks && dist <= TRexConfig.RoarRadiusBlocks)
            return Begin(TRex.RoarAction, ref _roarIn, TRexConfig.RoarCooldownSeconds);
        if (before && _chargeIn <= 0f && dist is >= TRexConfig.ChargeMinRangeBlocks and <= TRexConfig.ChargeMaxRangeBlocks
            && MathF.Abs(rise) <= TRexConfig.LowBlocks)
            return Begin(TRex.WindupAction, ref _chargeIn, TRexConfig.ChargeCooldownSeconds);
        return null;
    }

    private int Begin(int action, ref float cooldown, float seconds)
    {
        cooldown = seconds;
        _pause = TRexConfig.PauseSeconds;
        return action;
    }
}
