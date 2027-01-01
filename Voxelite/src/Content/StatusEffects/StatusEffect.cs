using System.Numerics;
using VoxelEngine.Particles;

namespace VoxelEngine.Content.StatusEffects;

/// <summary>
/// One compiled status effect from <c>assets/data/effects/&lt;name&gt;.json</c>, immutable after
/// <see cref="StatusEffectLoader"/> builds it. Its <see cref="Id"/> is its position in file-name order,
/// and <see cref="Bit"/> is what every wire mask carries.
/// </summary>
public sealed class StatusEffect
{
    /// <summary>How many effect kinds may exist: the entity and player status wire masks are four bytes.</summary>
    public const int MaxKinds = 32;

    internal StatusEffect(byte id, string name, string displayName, float durationSeconds, float tickSeconds,
        float damageShare, float moveFactor, float attackFactor, StatusEffectBlockAction blockActions,
        Vector3? tintLinear, ParticleLook? particle, string? iconPath, string? deathMessage, bool fallImmune,
        StatusEffectWard? ward = null, int maxTickDamage = int.MaxValue, string? tickSfx = null)
    {
        Ward = ward ?? StatusEffectWard.None;
        FallImmune = fallImmune;
        Id = id;
        Name = name;
        DisplayName = displayName;
        DurationSeconds = durationSeconds;
        TickSeconds = tickSeconds;
        DamageShare = damageShare;
        MaxTickDamage = maxTickDamage;
        MoveFactor = moveFactor;
        AttackFactor = attackFactor;
        BlockActions = blockActions;
        TintLinear = tintLinear;
        Particle = particle;
        IconPath = iconPath;
        DeathMessage = deathMessage;
        TickSfx = tickSfx;
    }

    /// <summary>The effect's index in file-name order, below <see cref="MaxKinds"/>.</summary>
    public byte Id { get; }

    /// <summary>The JSON file name.</summary>
    public string Name { get; }

    public string DisplayName { get; }

    /// <summary>How long one application lasts, in seconds.</summary>
    public float DurationSeconds { get; }

    /// <summary>Seconds between two ticks; 0 when the effect never ticks.</summary>
    public float TickSeconds { get; }

    /// <summary>The share of the target's full health one tick deals; 0 for none.</summary>
    public float DamageShare { get; }

    /// <summary>The most points one tick deals, however great the target's health.</summary>
    public int MaxTickDamage { get; }

    /// <summary>The movement speed factor; 1 when the effect does not slow movement.</summary>
    public float MoveFactor { get; }

    /// <summary>The attack pace factor; 1 when the effect does not slow attacks.</summary>
    public float AttackFactor { get; }

    /// <summary>Whether a fall landed while the effect is active bills no damage (a boon, not a harm).</summary>
    public bool FallImmune { get; }

    /// <summary>What the effect does to the body that carries it (a self cast's lasting half); neutral for most.</summary>
    public StatusEffectWard Ward { get; }

    /// <summary>What each tick does to the cells around the target.</summary>
    public StatusEffectBlockAction BlockActions { get; }

    /// <summary>The mob tint in linear light, or null for none.</summary>
    public Vector3? TintLinear { get; }

    /// <summary>Whether the effect harms its target: it deals damage or slows it, and is no ward of a self cast (a stone
    /// skin's slowness is the skin's own).</summary>
    public bool Harms => !Ward.DoesSomething && (DamageShare > 0f || MoveFactor < 1f || AttackFactor < 1f);

    /// <summary>Whether the effect does its target good: a ward, or a soft landing.</summary>
    public bool IsBoon => Ward.DoesSomething || FallImmune;

    /// <summary>The sound group of a tick that hurts, or null for an effect that deals no damage.</summary>
    public string? TickSfx { get; }

    /// <summary>How far the tint is mixed into a body's albedo: a harm shows plainly, a boon only faintly.</summary>
    public float TintStrength => Harms ? StatusEffectConfig.MobTintStrength : StatusEffectConfig.BoonTintStrength;

    /// <summary>The particle an affected mob gives off, or null for none.</summary>
    public ParticleLook? Particle { get; }

    /// <summary>The HUD icon texture path, or null for none.</summary>
    public string? IconPath { get; }

    /// <summary>The death phrase after the player's name, or null for the generic magic line.</summary>
    public string? DeathMessage { get; }

    /// <summary>This effect's bit in a four-byte effect mask.</summary>
    public uint Bit => 1u << Id;
}
