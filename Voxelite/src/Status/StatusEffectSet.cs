using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;

namespace VoxelEngine.Status;

/// <summary>
/// The status effects active on one target (a mob, the player's pool), GL-free and main thread only. An
/// application refreshes an effect's remaining time to the longer of the two and never stacks its damage;
/// <see cref="Tick"/> runs the damage-over-time and gathers the block actions, and only the authoritative
/// simulation calls it. A client's mirror takes the server's mask through <see cref="SetMirrorMask"/>
/// and never ticks. The arrays are allocated on the first <see cref="Apply"/> (or a non-empty mirror
/// mask), so an untouched target costs nothing and nothing allocates afterwards.
/// </summary>
public sealed class StatusEffectSet
{
    private StatusEffect?[]? _active;
    private float[]? _remaining;
    private float[]? _tickTimer;
    private StatusEffectBlockAction _pending;

    // Set by SetMirrorMask: a mirror has no timers, so Tick must leave it alone
    private bool _isMirror;

    /// <summary>The active effects as a four-byte mask of their <see cref="StatusEffect.Bit"/>s.</summary>
    public uint Mask { get; private set; }

    /// <summary>The movement speed factor: the lowest of the active effects', 1 when none slows.</summary>
    public float MoveFactor { get; private set; } = 1f;

    /// <summary>The attack pace factor: the lowest of the active effects', 1 when none slows.</summary>
    public float AttackFactor { get; private set; } = 1f;

    /// <summary>Whether any active effect is <see cref="StatusEffect.FallImmune"/>, so a landing bills no damage.</summary>
    public bool FallImmune { get; private set; }

    /// <summary>What the active effects' wards make of the body (<see cref="StatusEffectWard"/>): the lowest damage,
    /// knockback and notice factors, the product of the jump and gravity factors, the highest speed factor, the
    /// shortest still-healing pace, and whether any sheds light or shocks an attacker.</summary>
    public StatusEffectWard Ward { get; private set; } = StatusEffectWard.None;

    /// <summary>The light the active effects shed around the body, in linear light (the brightest tint of those whose
    /// ward sheds light); zero when none does.</summary>
    public Vector3 LightLinear { get; private set; }

    /// <summary>
    /// Asks whether the owner is immune to an effect by its file name (worn gear that blocks it); an immune
    /// effect never applies. Null means no immunity. Only the authoritative side ever applies effects, so a
    /// client's mirror needs none.
    /// </summary>
    public Func<string, bool>? ImmunityCheck { get; set; }

    /// <summary>The effect whose tick last dealt damage, for the death message; null until one has.</summary>
    public StatusEffect? LastDamageEffect { get; private set; }

    /// <summary>
    /// Applies <paramref name="effect"/> for its duration times <paramref name="durationScale"/> (clamped
    /// to 0..<see cref="StatusEffectConfig.MaxDurationScale"/>). An effect already active keeps its tick
    /// clock and takes the longer of the two remaining times, so re-applying refreshes rather than stacks.
    /// False when the scaled duration is not positive.
    /// </summary>
    public bool Apply(StatusEffect effect, float durationScale)
    {
        if (ImmunityCheck?.Invoke(effect.Name) == true)
            return false;
        var duration = effect.DurationSeconds * Math.Clamp(durationScale, 0f, StatusEffectConfig.MaxDurationScale);
        if (!(duration > 0f))
            return false;
        EnsureArrays();
        _isMirror = false;
        var id = effect.Id;
        if (_active![id] == null)
        {
            _active[id] = effect;
            _remaining![id] = 0f;
            _tickTimer![id] = 0f;
        }
        _remaining![id] = Math.Max(_remaining[id], duration);
        Recompute();
        return true;
    }

    /// <summary>
    /// Advances every active effect by <paramref name="deltaTime"/>: a tick lands each time its clock
    /// passes the effect's <see cref="StatusEffect.TickSeconds"/>, but only inside the remaining duration;
    /// a tick ORs the effect's block actions into the pending set and, for a damaging effect, adds
    /// <see cref="DamagePerTick"/> of <paramref name="maxHealth"/>. An effect whose time runs out is
    /// removed with its partial tick. A tick of an effect named in <paramref name="weakTo"/> (a mob kind's
    /// <c>weakTo</c>) bites <see cref="MobConfig.WeaknessDamageFactor"/> times as hard. Returns the damage dealt this
    /// call. A mirror never ticks.
    /// </summary>
    public int Tick(float deltaTime, int maxHealth, IReadOnlySet<string>? weakTo = null)
    {
        if (_isMirror || Mask == 0 || _active == null || _remaining == null || _tickTimer == null)
            return 0;
        var dt = Math.Max(0f, deltaTime);
        var damage = 0;
        var changed = false;
        for (var id = 0; id < StatusEffect.MaxKinds; id++)
        {
            var effect = _active[id];
            if (effect == null)
                continue;

            _tickTimer[id] += Math.Min(dt, _remaining[id]);
            if (effect.TickSeconds > 0f)
            {
                while (_tickTimer[id] >= effect.TickSeconds)
                {
                    _tickTimer[id] -= effect.TickSeconds;
                    _pending |= effect.BlockActions;
                    if (effect.DamageShare <= 0f)
                        continue;
                    var tick = Math.Min(DamagePerTick(effect.DamageShare, maxHealth), effect.MaxTickDamage);
                    damage += weakTo != null && weakTo.Contains(effect.Name)
                        ? (int)MathF.Round(tick * MobConfig.WeaknessDamageFactor)
                        : tick;
                    LastDamageEffect = effect;
                }
            }

            _remaining[id] -= dt;
            if (_remaining[id] > 0f)
                continue;
            _active[id] = null;
            _remaining[id] = 0f;
            _tickTimer[id] = 0f;
            changed = true;
        }
        if (changed)
            Recompute();
        return damage;
    }

    /// <summary>One tick's damage: <paramref name="share"/> of <paramref name="maxHealth"/>, rounded, at least 1.</summary>
    public static int DamagePerTick(float share, int maxHealth) =>
        Math.Max(1, (int)MathF.Round(share * maxHealth));

    /// <summary>The block actions gathered by the ticks since the last call, cleared.</summary>
    public StatusEffectBlockAction TakeBlockActions()
    {
        var pending = _pending;
        _pending = StatusEffectBlockAction.None;
        return pending;
    }

    /// <summary>Ends <paramref name="effect"/> now (water puts out a fire); false when it was not active.</summary>
    public bool Remove(StatusEffect effect)
    {
        if (_active == null || _active[effect.Id] == null) return false;
        _active[effect.Id] = null;
        _remaining![effect.Id] = 0f;
        _tickTimer![effect.Id] = 0f;
        Recompute();
        return true;
    }

    /// <summary>Removes every effect, its timers and the pending block actions.</summary>
    public void Clear()
    {
        if (_active != null)
        {
            Array.Clear(_active);
            Array.Clear(_remaining!);
            Array.Clear(_tickTimer!);
        }
        _pending = StatusEffectBlockAction.None;
        LastDamageEffect = null;
        Recompute();
    }

    /// <summary>
    /// A client mirror's update: the active set becomes the registered effects in
    /// <paramref name="mask"/> (an unknown bit is dropped). No timer runs on a mirror: <see cref="Tick"/>
    /// leaves it alone until an <see cref="Apply"/> makes it authoritative again.
    /// </summary>
    public void SetMirrorMask(uint mask)
    {
        _isMirror = true;
        mask &= StatusEffectRegistry.KnownMask;
        if (mask == Mask)
            return;
        if (mask != 0)
            EnsureArrays();
        if (_active != null)
        {
            for (var id = 0; id < StatusEffect.MaxKinds; id++)
                _active[id] = (mask & (1u << id)) != 0 ? StatusEffectRegistry.ById(id) : null;
        }
        Recompute();
    }

    /// <summary>The body tint to draw (the shader's <c>uStatusTint</c>: linear color, mix weight): the first tinted harm,
    /// else the first tinted boon at its faint weight, else zero.</summary>
    public Vector4 TintLook()
    {
        StatusEffect? boon = null;
        for (var id = 0; _active != null && id < StatusEffect.MaxKinds; id++)
        {
            if (_active[id] is not { TintLinear: { } tint } effect) continue;
            if (effect.Harms) return new Vector4(tint, effect.TintStrength);
            boon ??= effect;
        }
        return boon is { TintLinear: { } faint } ? new Vector4(faint, boon.TintStrength) : Vector4.Zero;
    }

    /// <summary>Whether <paramref name="effect"/> is active.</summary>
    public bool IsActive(StatusEffect effect) => (Mask & effect.Bit) != 0;

    /// <summary>The seconds <paramref name="effect"/> has left; 0 when inactive (and on a mirror).</summary>
    public float RemainingSeconds(StatusEffect effect) =>
        IsActive(effect) && _remaining != null ? Math.Max(0f, _remaining[effect.Id]) : 0f;

    // Two wards at once: each slowing or softening factor keeps the stronger, the jump and gravity multiply
    private static StatusEffectWard Combine(StatusEffectWard a, StatusEffectWard b) => new(
        Math.Min(a.DamageFactor, b.DamageFactor),
        Math.Min(a.KnockbackFactor, b.KnockbackFactor),
        a.JumpFactor * b.JumpFactor,
        a.GravityFactor * b.GravityFactor,
        Math.Max(a.SpeedFactor, b.SpeedFactor),
        Math.Min(a.NoticeFactor, b.NoticeFactor),
        a.Light || b.Light,
        a.ShocksAttacker || b.ShocksAttacker,
        FasterPace(a.HealStillSeconds, b.HealStillSeconds),
        FasterPace(a.HealSeconds, b.HealSeconds));

    // The shorter of two seconds-per-point paces, 0 being none
    private static float FasterPace(float a, float b) => a <= 0f ? b : b <= 0f ? a : Math.Min(a, b);

    private void EnsureArrays()
    {
        if (_active != null)
            return;
        _active = new StatusEffect?[StatusEffect.MaxKinds];
        _remaining = new float[StatusEffect.MaxKinds];
        _tickTimer = new float[StatusEffect.MaxKinds];
    }

    private void Recompute()
    {
        uint mask = 0;
        var move = 1f;
        var attack = 1f;
        var fallImmune = false;
        var ward = StatusEffectWard.None;
        var light = Vector3.Zero;
        if (_active != null)
        {
            foreach (var effect in _active)
            {
                if (effect == null)
                    continue;
                mask |= effect.Bit;
                move = Math.Min(move, effect.MoveFactor);
                attack = Math.Min(attack, effect.AttackFactor);
                fallImmune |= effect.FallImmune;
                if (effect.Ward.DoesSomething) ward = Combine(ward, effect.Ward);
                light = Vector3.Max(light, StatusEffectWard.LightOf(effect));
            }
        }
        Ward = ward;
        LightLinear = light;
        Mask = mask;
        MoveFactor = move;
        AttackFactor = attack;
        FallImmune = fallImmune;
    }
}
