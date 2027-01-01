using System;

namespace VoxelEngine.Mires;

/// <summary>
/// The one rule of every mire, for players and mobs alike, GL-free and state-free: a body sinks as fast as it works
/// (<see cref="MireEffort"/>). Calm, it stops at <see cref="CalmDepth"/>, its head out; struggling, it goes on down until
/// the bottom stops it. Pushing slowly against solid ground lifts it at <see cref="MireConfig.ClimbSpeed"/> until an
/// ordinary step takes it out, from any depth, so nobody is held for good.
/// </summary>
public static class MireRules
{
    /// <summary>How deep a body of <paramref name="bodyHeight"/> goes while it does not struggle.</summary>
    public static float CalmDepth(MireProfile profile, float bodyHeight) =>
        MathF.Min(profile.Depth, bodyHeight * MireConfig.CalmBodyShare);

    /// <summary>Whether a jump can start from here: only with the feet still near the surface.</summary>
    public static bool CanJump(in MireContact contact) => contact.Depth <= MireConfig.JumpDepth;

    /// <summary><see cref="CanJump(in MireContact)"/> for a body moving at <paramref name="velocity"/>: one that falls in or
    /// struggles is going down faster than a walk sinks and finds nothing to push off, so holding the key never hops along the
    /// surface.</summary>
    public static bool CanJump(in MireContact contact, float velocity) =>
        CanJump(contact) && velocity > -(contact.Profile.Walk + contact.Profile.Struggle) / 2f;

    /// <summary>The body's vertical speed after a frame in the mire, from <paramref name="velocity"/>. A body on its way up
    /// from the surface (a jump) falls back under <paramref name="gravity"/> as in the air.</summary>
    public static float VerticalSpeed(in MireContact contact, MireEffort effort, float bodyHeight, float velocity,
        float gravity, float deltaTime)
    {
        if (velocity > 0f && effort != MireEffort.Climb && CanJump(contact)) return velocity - gravity * deltaTime;

        var target = effort switch
        {
            MireEffort.Climb => contact.Depth > MireConfig.ClimbTopDepth ? MireConfig.ClimbSpeed : 0f,
            MireEffort.Struggle => -contact.Profile.Struggle,
            _ when contact.Depth >= CalmDepth(contact.Profile, bodyHeight) => 0f,
            MireEffort.Walk => -contact.Profile.Walk,
            _ => -contact.Profile.Rest,
        };
        return MathUtils.Damp(MathF.Max(velocity, -MireConfig.EntrySpeed), target, MireConfig.DragRate, deltaTime);
    }
}
