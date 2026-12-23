using System;
using VoxelEngine.Config;

namespace VoxelEngine.Player.Climate;

/// <summary>
/// The climate's two gauges on one player, GL-free: <see cref="Heat"/> and <see cref="Cold"/>, each 0..1.
/// <see cref="Step"/> advances them where the world is authoritative (singleplayer, the server): a hot place fills the
/// heat gauge (<see cref="ClimateConfig.ScorchFillSeconds"/>, <see cref="ClimateConfig.DeepHeatFillSeconds"/>) and,
/// once it is full, takes a point of health every <see cref="ClimateConfig.ScorchDrainSeconds"/> or
/// <see cref="ClimateConfig.DeepHeatDrainSeconds"/>; water or leaving the heat empties it. A cold place fills the cold
/// gauge (<see cref="ClimateConfig.TaigaFillSeconds"/>, <see cref="ClimateConfig.FrozenFillSeconds"/>, faster at night,
/// in falling snow under the open sky and in water) and, once it is full, keeps the <c>frostburn</c> effect up; a fire
/// or leaving the cold thaws it. Worn protection (<see cref="ClimateProtection"/>) slows both the fill and the harm by
/// its share and stops them at 1. A client never steps it: it mirrors the server's gauges (<see cref="SetNet"/>).
/// </summary>
public sealed class ClimateExposure
{
    private float _drainCarry;
    private float _frostburnTimer;

    /// <summary>The heat gauge, 0..1; at 1 the heat hurts.</summary>
    public float Heat { get; private set; }

    /// <summary>The cold gauge, 0..1; at 1 the frostburn is kept up.</summary>
    public float Cold { get; private set; }

    /// <summary>Whether the heat is draining health (its gauge is full).</summary>
    public bool HeatHurts => Heat >= 1f;

    /// <summary>Whether the cold is biting (its gauge is full).</summary>
    public bool ColdHurts => Cold >= 1f;

    /// <summary>The heat gauge in <see cref="ClimateConfig.NetSteps"/> wire steps.</summary>
    public byte NetHeat => ToNet(Heat);

    /// <summary>The cold gauge in <see cref="ClimateConfig.NetSteps"/> wire steps.</summary>
    public byte NetCold => ToNet(Cold);

    /// <summary>
    /// Advances both gauges by <paramref name="deltaTime"/> under <paramref name="conditions"/> and
    /// <paramref name="protection"/>. Returns the heat's damage this step (whole points, for the caller to bill) and
    /// whether the frostburn is due a renewal.
    /// </summary>
    public ClimateStep Step(float deltaTime, in ClimateConditions conditions, in ClimateProtection protection)
    {
        var dt = Math.Max(0f, deltaTime);
        var damage = StepHeat(dt, conditions, protection);
        var renew = StepCold(dt, conditions, protection);
        return new ClimateStep(damage, renew);
    }

    /// <summary>Empties both gauges at once (a respawn, creative, flight, a save restore).</summary>
    public void Clear()
    {
        Heat = 0f;
        Cold = 0f;
        _drainCarry = 0f;
        _frostburnTimer = 0f;
    }

    /// <summary>A client takes the server's gauges, in wire steps (an out-of-range step reads as full).</summary>
    public void SetNet(byte heat, byte cold)
    {
        Heat = FromNet(heat);
        Cold = FromNet(cold);
    }

    // The heat gauge's step: fill in a hot place by the unprotected share, empty in water or away from it, and bill a
    // point per drain interval (stretched by the protection) while it is full
    private int StepHeat(float dt, in ClimateConditions conditions, in ClimateProtection protection)
    {
        var exposed = 1f - protection.CoolingAgainst(conditions.Heat);
        if (conditions.Heat == HeatLevel.None || conditions.InWater || exposed <= 0f)
        {
            var coolSeconds = conditions.InWater ? ClimateConfig.HeatWaterCoolSeconds : ClimateConfig.HeatCoolSeconds;
            Heat = Math.Max(0f, Heat - dt / coolSeconds);
            _drainCarry = 0f;
            return 0;
        }

        var deep = conditions.Heat == HeatLevel.Deep;
        var fillRate = exposed / (deep ? ClimateConfig.DeepHeatFillSeconds : ClimateConfig.ScorchFillSeconds);
        // Only the time spent full drains: the step that tops the gauge up bills from that moment on
        var fullFor = Math.Max(0f, dt - (1f - Heat) / fillRate);
        Heat = Math.Min(1f, Heat + dt * fillRate);
        if (!HeatHurts)
            return 0;

        var drainSeconds = deep ? ClimateConfig.DeepHeatDrainSeconds : ClimateConfig.ScorchDrainSeconds;
        _drainCarry += fullFor * exposed / drainSeconds;
        var whole = (int)_drainCarry;
        _drainCarry -= whole;
        return whole;
    }

    // The cold gauge's step: thaw by a fire or out of the cold, else fill by the unprotected share, aggravated by
    // night, falling snow and water; while full, renew the frostburn every FrostburnRenewSeconds (the first at once)
    private bool StepCold(float dt, in ClimateConditions conditions, in ClimateProtection protection)
    {
        var exposed = 1f - protection.Warmth;
        if (conditions.Warmed || conditions.Cold == ColdLevel.None || exposed <= 0f)
        {
            var thawSeconds = conditions.Warmed ? ClimateConfig.ColdWarmSeconds : ClimateConfig.ColdThawSeconds;
            Cold = Math.Max(0f, Cold - dt / thawSeconds);
            _frostburnTimer = 0f;
            return false;
        }

        var fillSeconds = conditions.Cold == ColdLevel.Frozen ? ClimateConfig.FrozenFillSeconds : ClimateConfig.TaigaFillSeconds;
        var rate = exposed / fillSeconds * ColdFactor(conditions);
        Cold = Math.Min(1f, Cold + dt * rate);
        if (!ColdHurts)
        {
            _frostburnTimer = 0f;
            return false;
        }

        _frostburnTimer -= dt;
        if (_frostburnTimer > 0f)
            return false;
        _frostburnTimer = ClimateConfig.FrostburnRenewSeconds;
        return true;
    }

    /// <summary>How much faster than its base rate the cold fills under <paramref name="conditions"/>: night, the
    /// precipitation falling on the body and water each multiply it.</summary>
    public static float ColdFactor(in ClimateConditions conditions)
    {
        var factor = 1f;
        if (conditions.Night) factor *= ClimateConfig.NightColdFactor;
        factor *= 1f + (ClimateConfig.PrecipitationColdFactor - 1f) * Math.Clamp(conditions.Precipitation, 0f, 1f);
        if (conditions.InWater) factor *= ClimateConfig.WaterColdFactor;
        return factor;
    }

    // Floored, so a client sees a full gauge only once the server's is full
    private static byte ToNet(float gauge) => (byte)Math.Clamp((int)MathF.Floor(gauge * ClimateConfig.NetSteps), 0, ClimateConfig.NetSteps);

    private static float FromNet(byte step) => Math.Min((int)step, ClimateConfig.NetSteps) / (float)ClimateConfig.NetSteps;
}
