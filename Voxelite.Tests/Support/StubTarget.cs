using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.Status;

namespace VoxelEngine.Tests.Support;

/// <summary>A test <see cref="IMobTarget"/>: a body at a settable eye that may fly, sneak or be dead, counting the
/// damage it takes.</summary>
internal sealed class StubTarget(Vector3 eye) : IMobTarget
{
    public Vector3 Eye { get; set; } = eye;

    /// <summary>The velocity the target reports; at rest unless a test sets it.</summary>
    public Vector3 Velocity { get; set; }
    public bool IsImmune => IsFlying || IsDead || InScene;

    /// <summary>Whether it watches a scene, as the side that decides scenes sets it.</summary>
    public bool InScene { get; set; }
    public bool IsFlying { get; set; }
    public bool IsSneaking { get; set; }

    /// <summary>Whether it stands on the ground; true unless a test lifts it into the air.</summary>
    public bool IsGrounded { get; set; } = true;
    public bool IsDead { get; set; }

    /// <summary>How much of its health it has left, 0..1; whole unless a test wounds it.</summary>
    public float HealthFraction { get; set; } = 1f;

    /// <summary>The speed the last hit that landed threw it back with.</summary>
    public float KnockbackTaken { get; private set; }

    /// <summary>Whether the fire wisps take it for one of their own (the wisp charm).</summary>
    public bool IsWispFriend { get; set; }

    /// <summary>Whether it wears boots.</summary>
    public bool FeetCovered { get; set; }

    /// <summary>The item it holds out (0 empty-handed).</summary>
    public ushort HeldItem { get; set; }

    /// <summary>The key a tamed animal knows it by (empty, as the local player's, unless a test names it).</summary>
    public string Name { get; set; } = "";

    /// <summary>Whether it swims in the water.</summary>
    public bool IsInWater { get; set; }

    /// <summary>The target's status effects; none (null) unless a test gives it a set.</summary>
    public StatusEffectSet? Effects { get; init; }

    /// <summary>The damage every hit that landed on this target dealt, summed.</summary>
    public int DamageTaken { get; private set; }

    /// <summary>The kind of blow it blocks, as a raised shield would (none unless a test sets it): such a hit deals
    /// nothing and reports that it did not land.</summary>
    public HitKind? Blocks { get; set; }

    /// <summary>How many hits it blocked.</summary>
    public int Blocked { get; private set; }

    /// <summary>How many hits landed on it, harmless ones (a push) included.</summary>
    public int HitsTaken { get; private set; }

    /// <summary>The greatest upward speed any hit, landed or blocked, asked for.</summary>
    public float MaxLift { get; private set; }

    /// <summary>The horizontal knockback of the last hit that landed: its direction scaled by its speed.</summary>
    public Vector3 LastKnockback { get; private set; }

    public bool TakeHit(int damage, HitKind kind, Vector3 awayHorizontal, float knockbackSpeed, float lift, string? attacker = null)
    {
        MaxLift = MathF.Max(MaxLift, lift);
        if (Blocks == kind)
        {
            Blocked++;
            return false;
        }
        DamageTaken += damage;
        KnockbackTaken = knockbackSpeed;
        HitsTaken++;
        var away = new Vector3(awayHorizontal.X, 0f, awayHorizontal.Z);
        LastKnockback = away.LengthSquared() > 1e-8f ? Vector3.Normalize(away) * knockbackSpeed : Vector3.Zero;
        return true;
    }

    /// <summary>The cold every frost mob's chill put on its gauge, summed.</summary>
    public float Chilled { get; private set; }

    public void Chill(float amount) => Chilled += amount;

    /// <summary>The eye of a body standing with its feet at <paramref name="feet"/>.</summary>
    public static Vector3 EyeAt(Vector3 feet) => feet + new Vector3(0f, Camera.EyeHeight, 0f);
}
