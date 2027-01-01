using System;
using VoxelEngine.Config;

namespace VoxelEngine.Player.Climate;

/// <summary>
/// The climate's two gauges on one player, GL-free: <see cref="Heat"/> and <see cref="Cold"/>, each 0..1.
/// <see cref="Step"/> advances them where the world is authoritative (singleplayer, the server): a hot place fills the
/// heat gauge (<see cref="ClimateConfig.ScorchFillSeconds"/>, <see cref="ClimateConfig.DeepHeatFillSeconds"/>, faster in
/// a storm) and, from
/// <see cref="ClimateConfig.HurtThreshold"/> on, takes a point of health every
/// <see cref="ClimateConfig.ScorchDrainSeconds"/> or <see cref="ClimateConfig.DeepHeatDrainSeconds"/>; water or leaving
/// the heat empties it. A cold place fills the cold gauge (<see cref="ClimateConfig.TaigaFillSeconds"/>,
/// <see cref="ClimateConfig.FrozenFillSeconds"/>, faster at night, in falling snow and storms under the open sky and in
/// water; the taiga's only up to <see cref="ColdCeiling"/>) and,
/// from the threshold on, lands separate hits (<see cref="ClimateConfig.ColdHitDamage"/>), rare at the threshold and
/// closer together toward full, each counted in <see cref="ColdHits"/>; a fire or leaving the cold thaws it. Below the
/// threshold a gauge only shows. Worn protection (<see cref="ClimateProtection"/>) slows both the fill and the harm by
/// its share and stops them at 1. A client never steps it: it mirrors the server's gauges (<see cref="SetNet"/>).
/// </summary>
public sealed class ClimateExposure
{
    private float _drainCarry;
    private float _coldHitTimer;

    /// <summary>The heat gauge, 0..1.</summary>
    public float Heat { get; private set; }

    /// <summary>The cold gauge, 0..1.</summary>
    public float Cold { get; private set; }

    /// <summary>How many hits the cold has landed, wrapping: a changed count is a fresh hit (the crystals' red flash), on
    /// a client too.</summary>
    public byte ColdHits { get; private set; }

    /// <summary>Whether the heat is draining health (its gauge at <see cref="ClimateConfig.HurtThreshold"/> or over).</summary>
    public bool HeatHurts => Heat >= ClimateConfig.HurtThreshold;

    /// <summary>Whether the cold is hitting (its gauge at <see cref="ClimateConfig.HurtThreshold"/> or over).</summary>
    public bool ColdHurts => Cold >= ClimateConfig.HurtThreshold;

    /// <summary>The heat gauge in <see cref="ClimateConfig.NetSteps"/> wire steps.</summary>
    public byte NetHeat => ToNet(Heat);

    /// <summary>The cold gauge in <see cref="ClimateConfig.NetSteps"/> wire steps.</summary>
    public byte NetCold => ToNet(Cold);

    /// <summary>The walk-speed factor the cold leaves a body: 1 until the crystals show, easing down to
    /// <see cref="ClimateConfig.ColdMoveFactorAtFull"/> along their curve. Read off the wire-step gauge, so the server's
    /// move check and its client's prediction agree.</summary>
    public float MoveFactor =>
        1f - (1f - ClimateConfig.ColdMoveFactorAtFull) * ClimateTint.Frost(FromNet(NetCold));

    /// <summary>
    /// Advances both gauges by <paramref name="deltaTime"/> under <paramref name="conditions"/> and
    /// <paramref name="protection"/>. Returns the heat's drain and the cold's hit this step (whole points, for the caller
    /// to bill).
    /// </summary>
    public ClimateStep Step(float deltaTime, in ClimateConditions conditions, in ClimateProtection protection)
    {
        var dt = Math.Max(0f, deltaTime);
        return new ClimateStep(StepHeat(dt, conditions, protection), StepCold(dt, conditions, protection));
    }

    /// <summary>
    /// A frost mob's cold lands on the body (a yeti's roar, a frost wisp's touch): the cold gauge rises by
    /// <paramref name="amount"/> at once, wherever the body stands. Worn warmth holds off its share of it, but never more
    /// than all but <see cref="ClimateConfig.ChillFloorShare"/>: such cold gets through any coat. The gauge thaws again
    /// by its own rules (<see cref="Step"/>), so a single chill only shows and several close together hurt.
    /// </summary>
    public void Chill(float amount, in ClimateProtection protection)
    {
        var exposed = Math.Max(ClimateConfig.ChillFloorShare, 1f - protection.Warmth);
        Cold = Math.Clamp(Cold + Math.Max(0f, amount) * exposed, 0f, 1f);
    }

    /// <summary>Empties both gauges at once (a respawn, creative, flight, a save restore).</summary>
    public void Clear() => Set(0f, 0f);

    /// <summary>Sets both gauges outright, the hit clock restarting (a scenario filming a gauge level).</summary>
    public void Set(float heat, float cold)
    {
        Heat = Math.Clamp(heat, 0f, 1f);
        Cold = Math.Clamp(cold, 0f, 1f);
        _drainCarry = 0f;
        _coldHitTimer = 0f;
    }

    /// <summary>A client takes the server's gauges, in wire steps (an out-of-range step reads as full), and its count
    /// of cold hits; true when that count moved (a hit landed since the last status).</summary>
    public bool SetNet(byte heat, byte cold, byte coldHits)
    {
        Heat = FromNet(heat);
        Cold = FromNet(cold);
        var hit = coldHits != ColdHits;
        ColdHits = coldHits;
        return hit;
    }

    // The heat gauge's step: fill in a hot place by the unprotected share, empty in water or away from it, and bill a
    // point per drain interval (stretched by the protection) from the threshold on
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
        Heat = Math.Min(1f, Heat + dt * exposed * StormFactor(ClimateConfig.StormHeatFactor, conditions)
            / (deep ? ClimateConfig.DeepHeatFillSeconds : ClimateConfig.ScorchFillSeconds));
        if (!HeatHurts)
            return 0;

        _drainCarry += dt * exposed / (deep ? ClimateConfig.DeepHeatDrainSeconds : ClimateConfig.ScorchDrainSeconds);
        var whole = (int)_drainCarry;
        _drainCarry -= whole;
        return whole;
    }

    // The cold gauge's step: thaw by a fire or out of the cold (or down to what a milder cold holds), else fill by the
    // unprotected share, aggravated by night, falling snow, storms and water; from the threshold on, land a hit each
    // time the hit clock runs past the interval
    // the gauge sets (long at the threshold, short at full)
    private int StepCold(float dt, in ClimateConditions conditions, in ClimateProtection protection)
    {
        var exposed = 1f - protection.Warmth;
        if (conditions.Warmed || conditions.Cold == ColdLevel.None || exposed <= 0f)
        {
            var thawSeconds = conditions.Warmed ? ClimateConfig.ColdWarmSeconds : ClimateConfig.ColdThawSeconds;
            Cold = Math.Max(0f, Cold - dt / thawSeconds);
        }
        else
        {
            var ceiling = ColdCeiling(conditions);
            var fillSeconds = conditions.Cold == ColdLevel.Frozen ? ClimateConfig.FrozenFillSeconds : ClimateConfig.TaigaFillSeconds;
            Cold = Cold > ceiling
                ? Math.Max(ceiling, Cold - dt / ClimateConfig.ColdThawSeconds)
                : Math.Min(ceiling, Cold + dt * exposed / fillSeconds * ColdFactor(conditions));
        }

        if (!ColdHurts)
        {
            _coldHitTimer = 0f;
            return 0;
        }

        _coldHitTimer += dt;
        var interval = HitInterval(Cold);
        if (_coldHitTimer < interval)
            return 0;
        _coldHitTimer -= interval;
        ColdHits++;
        return ClimateConfig.ColdHitDamage;
    }

    /// <summary>Seconds between the cold's hits with its gauge at <paramref name="cold"/> (at or over the threshold):
    /// <see cref="ClimateConfig.ColdHitSecondsAtThreshold"/> there, shrinking to
    /// <see cref="ClimateConfig.ColdHitSecondsAtFull"/> at full.</summary>
    public static float HitInterval(float cold)
    {
        var t = Math.Clamp((cold - ClimateConfig.HurtThreshold) / (1f - ClimateConfig.HurtThreshold), 0f, 1f);
        return ClimateConfig.ColdHitSecondsAtThreshold
               + (ClimateConfig.ColdHitSecondsAtFull - ClimateConfig.ColdHitSecondsAtThreshold) * t;
    }

    /// <summary>The gauge the cold of <paramref name="conditions"/> fills to: full in the frozen wasteland; in the taiga
    /// <see cref="ClimateConfig.TaigaCalmCeiling"/>, raised by what makes the cold worse to at most
    /// <see cref="ClimateConfig.TaigaCeiling"/>.</summary>
    public static float ColdCeiling(in ClimateConditions conditions) => conditions.Cold == ColdLevel.Frozen
        ? 1f
        : Math.Min(ClimateConfig.TaigaCeiling, ClimateConfig.TaigaCalmCeiling * ColdFactor(conditions));

    /// <summary>How much faster than its base rate the cold fills under <paramref name="conditions"/>: night, the
    /// precipitation falling on the body, a storm and water each multiply it.</summary>
    public static float ColdFactor(in ClimateConditions conditions)
    {
        var factor = 1f;
        if (conditions.Night) factor *= ClimateConfig.NightColdFactor;
        factor *= 1f + (ClimateConfig.PrecipitationColdFactor - 1f) * Math.Clamp(conditions.Precipitation, 0f, 1f);
        factor *= StormFactor(ClimateConfig.StormColdFactor, conditions);
        if (conditions.InWater) factor *= ClimateConfig.WaterColdFactor;
        return factor;
    }

    // `atFull` in a full storm over the body, easing to 1 without one
    private static float StormFactor(float atFull, in ClimateConditions conditions) =>
        1f + (atFull - 1f) * Math.Clamp(conditions.Storm, 0f, 1f);

    // Floored, so a client sees a gauge past the threshold only once the server's is
    private static byte ToNet(float gauge) => (byte)Math.Clamp((int)MathF.Floor(gauge * ClimateConfig.NetSteps), 0, ClimateConfig.NetSteps);

    private static float FromNet(byte step) => Math.Min((int)step, ClimateConfig.NetSteps) / (float)ClimateConfig.NetSteps;
}
