using System;

namespace VoxelEngine.Entities.TowerMobs;

/// <summary>
/// The Skeleton King's decisions, GL-free (plans/COMBAT.md CB-8): its phase by health share (phase 1 bludgeons,
/// volleys and block rises, one line per phase; phase 2 adds summon waves, the grave charge and the bone cage; phase 3, the second form,
/// opens with a roar and adds the bone rain and the whirlwind, with shorter cooldowns and a faster walk), its attack
/// cooldowns, and a weighted pick among the attacks its range, sight and cooldowns allow, so the fight never settles
/// into one move: the last attack weighs less (<see cref="MobConfig.SkeletonKingRepeatWeightFactor"/>) and none runs
/// three times in a row. Entering a phase owes one summon (and entering phase 3 a roar first), taken before anything
/// else; the first health observation is silent, so a king restored from a save at low health sets its phase without
/// either. The phase only rises until <see cref="Reset"/> (a king that heals back to full). The roll source is
/// injected, so a test can drive every pick.
/// </summary>
public sealed class SkeletonKingBrain
{
    private readonly Func<float> _roll;
    private readonly float[] _cooldowns = new float[AttackCount];
    private bool _observed;
    private bool _summonOwed;
    private bool _roarOwed;
    private SkeletonKingAttack _last = SkeletonKingAttack.None;
    private int _repeats;

    // One cooldown and one weight slot per attack, None included
    private const int AttackCount = (int)SkeletonKingAttack.Roar + 1;

    /// <summary>A fresh brain (see <see cref="Reset"/>).</summary>
    /// <param name="roll">A uniform roll in 0..1, read for the weighted pick.</param>
    public SkeletonKingBrain(Func<float> roll)
    {
        _roll = roll;
        Reset();
    }

    /// <summary>The fight's phase, 1..3.</summary>
    public int Phase { get; private set; } = 1;

    /// <summary>Whether the king is in its second form (phase 3).</summary>
    public bool IsEnraged => Phase >= 3;

    /// <summary>The factor every chosen attack's cooldown is multiplied by: shorter while enraged.</summary>
    public float CooldownScale => IsEnraged ? MobConfig.SkeletonKingEnrageCooldownFactor : 1f;

    /// <summary>The factor on the king's walk: faster while enraged.</summary>
    public float SpeedFactor => IsEnraged ? MobConfig.SkeletonKingEnrageSpeedFactor : 1f;

    /// <summary>The attack picked last (<see cref="SkeletonKingAttack.None"/> before the first).</summary>
    public SkeletonKingAttack Last => _last;

    /// <summary>The phase a health share (0..1) puts the king in.</summary>
    public static int PhaseOf(float healthShare) =>
        healthShare <= MobConfig.SkeletonKingPhase3Share ? 3
        : healthShare <= MobConfig.SkeletonKingPhase2Share ? 2
        : 1;

    /// <summary>
    /// Takes the king's current health share: the phase rises to the one it names (never falls); a rise after the
    /// first observation owes one summon, and the rise into phase 3 a roar as well, while the first observation only
    /// sets the phase.
    /// </summary>
    public void Observe(float healthShare)
    {
        var phase = PhaseOf(healthShare);
        if (phase > Phase)
        {
            if (_observed)
            {
                _summonOwed = true;
                if (phase >= 3) _roarOwed = true;
            }
            Phase = phase;
        }

        _observed = true;
    }

    /// <summary>Counts the attack cooldowns down by <paramref name="dt"/> seconds.</summary>
    public void Tick(float dt)
    {
        for (var i = 0; i < _cooldowns.Length; i++)
            _cooldowns[i] = MathF.Max(0f, _cooldowns[i] - dt);
    }

    /// <summary>
    /// Picks one attack: an owed roar, then an owed summon; otherwise a weighted pick among every attack the moment
    /// allows (<see cref="Eligible"/>), the last one down-weighted and a third in a row ruled out. The chosen attack's
    /// cooldown restarts, scaled by <see cref="CooldownScale"/>. None when nothing is allowed.
    /// </summary>
    /// <param name="distance">The horizontal distance to the target.</param>
    /// <param name="inSlamReach">Whether the target is in bludgeon reach.</param>
    /// <param name="seesTarget">Whether the line to the target's chest is clear.</param>
    /// <param name="grounded">Whether the king stands on the ground.</param>
    public SkeletonKingAttack Choose(float distance, bool inSlamReach, bool seesTarget, bool grounded)
    {
        if (_roarOwed)
        {
            _roarOwed = false;
            return Pick(SkeletonKingAttack.Roar);
        }
        if (_summonOwed && Phase >= 2)
        {
            _summonOwed = false;
            return Pick(SkeletonKingAttack.Summon);
        }

        Span<float> weights = stackalloc float[AttackCount];
        var total = 0f;
        for (var i = 1; i < AttackCount; i++)
        {
            var attack = (SkeletonKingAttack)i;
            if (attack == SkeletonKingAttack.Roar || _cooldowns[i] > 0f) continue;
            if (!Eligible(attack, Phase, distance, inSlamReach, seesTarget, grounded)) continue;
            var weight = WeightOf(attack);
            if (attack == _last) weight = _repeats >= 1 ? 0f : weight * MobConfig.SkeletonKingRepeatWeightFactor;
            weights[i] = weight;
            total += weight;
        }
        if (total <= 0f) return SkeletonKingAttack.None;

        var pick = _roll() * total;
        for (var i = 1; i < AttackCount; i++)
        {
            if (weights[i] <= 0f) continue;
            pick -= weights[i];
            if (pick < 0f) return Pick((SkeletonKingAttack)i);
        }
        // A roll of exactly 1: the last weighted attack
        for (var i = AttackCount - 1; i > 0; i--)
            if (weights[i] > 0f) return Pick((SkeletonKingAttack)i);
        return SkeletonKingAttack.None;
    }

    /// <summary>
    /// Whether <paramref name="attack"/> may be picked in <paramref name="phase"/> at this range: the bludgeon with the
    /// target in reach; the volley at a seen target in its band from the ground; the block rise (the eruption) in its
    /// band from the ground; from phase 2 the summon and the cage in their bands and the charge in its band from the
    /// ground; from phase 3 the rain anywhere and the whirlwind with the target close. The roar is never picked, only owed.
    /// </summary>
    public static bool Eligible(SkeletonKingAttack attack, int phase, float distance, bool inSlamReach, bool seesTarget,
        bool grounded) => attack switch
    {
        SkeletonKingAttack.Slam => inSlamReach,
        SkeletonKingAttack.Volley => seesTarget && grounded && InBand(distance, MobConfig.SkeletonKingVolleyMinRange,
            MobConfig.SkeletonKingVolleyMaxRange),
        SkeletonKingAttack.Summon => phase >= 2,
        SkeletonKingAttack.Eruption => grounded
                                       && InBand(distance, MobConfig.SkeletonKingEruptionMinRange,
                                           MobConfig.SkeletonKingEruptionMaxRange),
        SkeletonKingAttack.Charge => phase >= 2 && grounded && seesTarget
                                     && InBand(distance, MobConfig.SkeletonKingChargeMinRange,
                                         MobConfig.SkeletonKingChargeMaxRange),
        SkeletonKingAttack.Cage => phase >= 2 && InBand(distance, MobConfig.SkeletonKingCageMinRange,
            MobConfig.SkeletonKingCageMaxRange),
        SkeletonKingAttack.Rain => phase >= 3,
        SkeletonKingAttack.Whirl => phase >= 3 && distance <= MobConfig.SkeletonKingWhirlTriggerReach,
        _ => false,
    };

    /// <summary>How likely <paramref name="attack"/> is against the others the moment allows.</summary>
    public static float WeightOf(SkeletonKingAttack attack) => attack switch
    {
        SkeletonKingAttack.Slam => MobConfig.SkeletonKingSlamWeight,
        SkeletonKingAttack.Volley => MobConfig.SkeletonKingVolleyWeight,
        SkeletonKingAttack.Summon => MobConfig.SkeletonKingSummonWeight,
        SkeletonKingAttack.Eruption => MobConfig.SkeletonKingEruptionWeight,
        SkeletonKingAttack.Charge => MobConfig.SkeletonKingChargeWeight,
        SkeletonKingAttack.Cage => MobConfig.SkeletonKingCageWeight,
        SkeletonKingAttack.Rain => MobConfig.SkeletonKingRainWeight,
        SkeletonKingAttack.Whirl => MobConfig.SkeletonKingWhirlWeight,
        _ => 0f,
    };

    /// <summary>The cooldown <paramref name="attack"/> restarts when picked, before <see cref="CooldownScale"/>.</summary>
    public static float CooldownOf(SkeletonKingAttack attack) => attack switch
    {
        SkeletonKingAttack.Slam => MobConfig.SkeletonKingSlamCooldownSeconds,
        SkeletonKingAttack.Volley => MobConfig.SkeletonKingVolleyCooldownSeconds,
        SkeletonKingAttack.Summon => MobConfig.SkeletonKingSummonCooldownSeconds,
        SkeletonKingAttack.Eruption => MobConfig.SkeletonKingEruptionCooldownSeconds,
        SkeletonKingAttack.Charge => MobConfig.SkeletonKingChargeCooldownSeconds,
        SkeletonKingAttack.Cage => MobConfig.SkeletonKingCageCooldownSeconds,
        SkeletonKingAttack.Rain => MobConfig.SkeletonKingRainCooldownSeconds,
        SkeletonKingAttack.Whirl => MobConfig.SkeletonKingWhirlCooldownSeconds,
        _ => 0f,
    };

    private static bool InBand(float distance, float min, float max) => distance >= min && distance <= max;

    // Restarts the attack's cooldown and remembers it for the repeat rule
    private SkeletonKingAttack Pick(SkeletonKingAttack attack)
    {
        _cooldowns[(int)attack] = CooldownOf(attack) * CooldownScale;
        _repeats = attack == _last ? _repeats + 1 : 0;
        _last = attack;
        return attack;
    }

    /// <summary>A fresh fight: phase 1, the first volley a beat away, nothing owed or remembered.</summary>
    public void Reset()
    {
        Phase = 1;
        Array.Clear(_cooldowns);
        _cooldowns[(int)SkeletonKingAttack.Volley] = MobConfig.SkeletonKingFirstVolleyDelaySeconds;
        _cooldowns[(int)SkeletonKingAttack.Summon] = MobConfig.SkeletonKingSummonCooldownSeconds;
        _observed = false;
        _summonOwed = false;
        _roarOwed = false;
        _last = SkeletonKingAttack.None;
        _repeats = 0;
    }

    /// <summary>A client's mirror takes the server's phase.</summary>
    public void SetPhase(int phase) => Phase = Math.Clamp(phase, 1, 3);
}
