using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting.Self;

/// <summary>
/// One self cast as its heart and traits receive it (sneak + right-click: <see cref="CircleCaster"/>), on the
/// authoritative side: who cast it, on whom it lands (the caster, or the ally a split copy reached), what the circle
/// reads as on yourself, and the <see cref="FormCast"/> the bodies it leaves belong to. Every effect lands through
/// <see cref="Apply"/>, so a lasting one refreshes and never stacks, lasts longer with strength and a charge, and
/// reaches nobody a hit cannot reach (creative, flying, dead).
/// </summary>
internal sealed class SelfCast
{
    /// <summary>Who cast it.</summary>
    public required PlayerContext Caster { get; init; }

    /// <summary>On whom it lands: the caster, or the ally a split copy reached.</summary>
    public required PlayerContext Target { get; init; }

    /// <summary>What the circle compiled to (a charge already in it).</summary>
    public required SpellReading Reading { get; init; }

    /// <summary>What the circle does on yourself.</summary>
    public required SelfReading Self { get; init; }

    /// <summary>The cast the bodies it leaves belong to: from the staff's tip along the caster's look.</summary>
    public required FormCast Form { get; init; }

    /// <summary>Whether this is the repeat trait's second delivery: it does not repeat again.</summary>
    public bool Echo { get; init; }

    /// <summary>Whether a split copy brought it to an ally: it does not split again.</summary>
    public bool Secondary { get; init; }

    /// <summary>The world it acts on.</summary>
    public FormWorld World => Form.World;

    /// <summary>The heart effect's strength.</summary>
    public int HeartStrength => Self.HeartStrength;

    /// <summary>Whether the heart's form is held (a held heart on yourself is one cast, not a stream).</summary>
    public bool Held => Reading.Held;

    /// <summary>The target's body as the mobs see it, or null while no hit can reach it (creative, flying, dead).</summary>
    public IMobTarget? Body => World.TargetOf(Target);

    /// <summary>The target's eye.</summary>
    public Vector3 Eye => Body?.Eye ?? Target.Eye;

    /// <summary>The target's feet.</summary>
    public Vector3 Feet => Eye - Vector3.UnitY * Camera.EyeHeight;

    /// <summary>What a lasting effect's duration is multiplied by at <paramref name="strength"/>: each point past the
    /// first and a charge make it last longer.</summary>
    public float DurationScale(int strength) =>
        (1f + SelfCastConfig.ChargeDurationShare * Form.Charge)
        * (1f + SelfCastConfig.DurationPerStrength * (strength - 1));

    /// <summary>Puts <paramref name="effect"/> on the target at <paramref name="strength"/> (refreshing it, never
    /// stacking), times <paramref name="share"/> of its duration; false when it cannot land.</summary>
    public bool Apply(string effect, int strength, float share = 1f)
    {
        if (Target.Health is not { } health || Body == null) return false;
        if (!StatusEffects.Apply(health, immune: false, effect, DurationScale(strength) * share)) return false;
        World.MarkStatus(Target);
        return true;
    }

    /// <summary>Ends <paramref name="effect"/> on the target; false when it was not on.</summary>
    public bool Remove(string effect)
    {
        if (Target.Health is not { } health || !health.Effects.Remove(StatusEffectRegistry.Require(effect))) return false;
        World.MarkStatus(Target);
        return true;
    }

    /// <summary>Whether <paramref name="effect"/> is on the target.</summary>
    public bool Has(string effect) =>
        Target.Health?.Effects.IsActive(StatusEffectRegistry.Require(effect)) == true;

    /// <summary>Throws the target along <paramref name="horizontal"/> at <paramref name="speed"/> blocks a second with
    /// an upward <paramref name="lift"/>, the way a blow's shove does (planted feet take none of the shove).</summary>
    public void Throw(Vector3 horizontal, float speed, float lift) =>
        Body?.TakeHit(0, HitKind.Area, horizontal with { Y = 0f }, speed, lift);

    /// <summary>The way the target looks, on the ground plane.</summary>
    public Vector3 FlatForward
    {
        get
        {
            var flat = Target.Forward with { Y = 0f };
            return flat.LengthSquared() > 1e-4f ? Vector3.Normalize(flat) : -Vector3.UnitZ;
        }
    }

    /// <summary>The same cast landing on <paramref name="ally"/>, as a split copy.</summary>
    public SelfCast For(PlayerContext ally) => new()
    {
        Caster = Caster, Target = ally, Reading = Reading, Self = Self, Form = Form, Echo = Echo, Secondary = true,
    };

    /// <summary>The same cast fired again by the repeat trait.</summary>
    public SelfCast AsEcho() => new()
    {
        Caster = Caster, Target = Target, Reading = Reading, Self = Self, Form = Form, Echo = true, Secondary = Secondary,
    };
}
