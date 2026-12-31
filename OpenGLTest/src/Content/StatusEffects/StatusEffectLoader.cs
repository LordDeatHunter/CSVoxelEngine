using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Particles;

namespace VoxelEngine.Content.StatusEffects;

/// <summary>
/// Loads <c>data/effects/&lt;name&gt;.json</c> into <see cref="StatusEffectRegistry"/>. A missing folder is
/// no effects; ids are positions in file-name order, at most <see cref="StatusEffect.MaxKinds"/> of them,
/// and every effect error names its file. <see cref="ReadEffects"/> and <see cref="Compile"/> touch no
/// static state, so tests call them directly instead of replacing the published registry. Runs before the
/// spell parts, whose element <c>effect</c> field names an effect.
/// </summary>
internal static class StatusEffectLoader
{
    internal static void LoadEffects(string folder) => StatusEffectRegistry.Publish(ReadEffects(folder));

    /// <summary>Every effect under <paramref name="folder"/> in id order; empty when the folder is missing.</summary>
    internal static List<StatusEffect> ReadEffects(string folder)
    {
        var effects = new List<StatusEffect>();
        if (!Directory.Exists(folder)) return effects;

        var files = ContentFiles.JsonFilesIn(folder);
        if (files.Count > StatusEffect.MaxKinds)
            throw new InvalidOperationException(
                $"Status effect folder '{folder}' holds {files.Count} effects; at most {StatusEffect.MaxKinds} fit the four-byte effect masks.");

        for (var i = 0; i < files.Count; i++)
        {
            var (name, path) = files[i];
            effects.Add(Compile(name, ContentFiles.ReadJson<StatusEffectDefinition>(path), path, (byte)i));
        }
        return effects;
    }

    /// <summary>Compiles one effect, throwing an error that names <paramref name="path"/> on any bad field.</summary>
    internal static StatusEffect Compile(string name, StatusEffectDefinition definition, string path, byte id)
    {
        if (definition.DurationSeconds is not { } duration || !float.IsFinite(duration) || duration <= 0f)
            throw new InvalidOperationException(
                $"Status effect '{path}' has durationSeconds {definition.DurationSeconds}; expected more than 0.");

        var damageShare = 0f;
        if (definition.DamageShare is { } share)
        {
            if (!float.IsFinite(share) || share <= 0f || share > 1f)
                throw new InvalidOperationException(
                    $"Status effect '{path}' has damageShare {share}; expected a share of full health in 0..1, exclusive of 0.");
            damageShare = share;
        }
        if (definition.MaxTickDamage is { } most && (most < 1 || damageShare <= 0f))
            throw new InvalidOperationException(
                $"Status effect '{path}' has maxTickDamage {most}; expected 1 or more, beside a damageShare.");

        var moveFactor = CheckFactor(definition.MoveFactor, "moveFactor", path);
        var attackFactor = CheckFactor(definition.AttackFactor, "attackFactor", path);

        var blocks = StatusEffectBlockAction.None;
        if (definition.Blocks is { } b)
        {
            if (b.Ignite == true) blocks |= StatusEffectBlockAction.Ignite;
            if (b.Freeze == true) blocks |= StatusEffectBlockAction.Freeze;
            if (b.Thaw == true) blocks |= StatusEffectBlockAction.Thaw;
        }

        // A tick only exists to deal damage or to act on blocks, so its interval is required exactly then
        var ticks = damageShare > 0f || blocks != StatusEffectBlockAction.None;
        var tickSeconds = 0f;
        if (ticks)
        {
            if (definition.TickSeconds is not { } tick || !float.IsFinite(tick) || tick <= 0f)
                throw new InvalidOperationException(
                    $"Status effect '{path}' has tickSeconds {definition.TickSeconds}; an effect that deals damage or acts on blocks needs more than 0.");
            tickSeconds = tick;
        }
        else if (definition.TickSeconds != null)
        {
            throw new InvalidOperationException(
                $"Status effect '{path}' sets tickSeconds but deals no damage and acts on no blocks.");
        }

        var fallImmune = definition.FallImmune == true;
        var ward = Ward(definition.Ward, path);
        if (!ticks && moveFactor >= 1f && attackFactor >= 1f && !fallImmune && !ward.DoesSomething
            && definition.Marker != true)
            throw new InvalidOperationException(
                $"Status effect '{path}' does nothing; it needs damage, a moveFactor or attackFactor below 1, a block action, fallImmune, a ward or marker.");

        Vector3? tint = null;
        if (definition.Tint != null)
        {
            if (definition.Tint is not { Length: 3 } color || color.Any(c => c is < 0 or > 255))
                throw new InvalidOperationException(
                    $"Status effect '{path}' has a tint that is not three integers in 0..255.");
            tint = ColorSpace.SrgbToLinear(new Vector3(color[0], color[1], color[2]) / 255f);
        }

        ParticleLook? particle = null;
        if (definition.Particle != null)
        {
            if (!ParticleLook.TryParse(definition.Particle, out var look))
                throw new InvalidOperationException(
                    $"Status effect '{path}' has particle '{definition.Particle}'; expected one of {ParticleLook.KnownNames}.");
            particle = look;
        }

        if (definition.Icon != null
            && (string.IsNullOrWhiteSpace(definition.Icon)
                || !definition.Icon.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(
                $"Status effect '{path}' has icon '{definition.Icon}'; expected a .png texture path.");

        if (definition.DeathMessage != null && string.IsNullOrWhiteSpace(definition.DeathMessage))
            throw new InvalidOperationException($"Status effect '{path}' has a blank deathMessage.");

        return new StatusEffect(id, name, definition.Name ?? name, duration, tickSeconds, damageShare,
            moveFactor, attackFactor, blocks, tint, particle, definition.Icon, definition.DeathMessage, fallImmune, ward,
            definition.MaxTickDamage ?? int.MaxValue, damageShare > 0f ? definition.TickSfx ?? SfxLibrary.EffectTickGroup : null);
    }

    // The ward block, each field in its range (see StatusEffectWard); none when absent
    private static StatusEffectWard Ward(StatusEffectDefinition.WardDefinition? ward, string path)
    {
        if (ward == null) return StatusEffectWard.None;
        return new StatusEffectWard(
            Ranged(ward.DamageFactor, 1f, 0f, 1f, "ward.damageFactor", path),
            Ranged(ward.KnockbackFactor, 1f, 0f, 1f, "ward.knockbackFactor", path),
            Ranged(ward.JumpFactor, 1f, 0f, 2f, "ward.jumpFactor", path),
            Ranged(ward.GravityFactor, 1f, 0.05f, 3f, "ward.gravityFactor", path),
            Ranged(ward.SpeedFactor, 1f, 1f, 2f, "ward.speedFactor", path),
            Ranged(ward.NoticeFactor, 1f, 0f, 1f, "ward.noticeFactor", path),
            ward.Light == true,
            ward.ShocksAttacker == true,
            Ranged(ward.HealStillSeconds, 0f, 0f, 60f, "ward.healStillSeconds", path),
            Ranged(ward.HealSeconds, 0f, 0f, 60f, "ward.healSeconds", path));
    }

    private static float Ranged(float? value, float neutral, float min, float max, string field, string path)
    {
        if (value is not { } v) return neutral;
        if (!float.IsFinite(v) || v < min || v > max)
            throw new InvalidOperationException($"Status effect '{path}' has {field} {v}; expected {min}..{max}.");
        return v;
    }

    /// <summary>A slowing factor: 1 when unset; otherwise finite and in 0..1, exclusive of 0.</summary>
    private static float CheckFactor(float? factor, string field, string path)
    {
        if (factor is not { } value) return 1f;
        if (!float.IsFinite(value) || value <= 0f || value > 1f)
            throw new InvalidOperationException(
                $"Status effect '{path}' has {field} {value}; expected a slowing factor in 0..1, exclusive of 0.");
        return value;
    }
}
