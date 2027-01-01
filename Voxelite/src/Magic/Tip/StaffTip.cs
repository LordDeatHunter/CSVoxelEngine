using System;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Magic.Tip;

/// <summary>
/// Where the magic leaves a held staff, GL-free: the point its held model names (<see cref="HeldModel.Tip"/>, a
/// <c>tip</c> locator or the model's highest point) carried through the one matrix the staff is drawn with
/// (<see cref="HeldItemPose.SpriteMatrix"/>), so an effect placed there sits on the drawn staff. <see cref="Drawn"/>
/// is that point for a posed body (the local player in first person and over the shoulder, a remote player);
/// <see cref="Rest"/> is its twin for a side that draws no body (a server): the same staff in the hand of a body
/// standing at rest with the caster's eye and look, which is where the drawn one is but for the gesture and the stride.
/// </summary>
internal static class StaffTip
{
    // One body per hand and per pose (at rest, holding a channel), each posed once
    [ThreadStatic] private static PlayerModel?[]? _rest;

    /// <summary>The staff's tip in the space its held shape is drawn in; its grip for a staff without a held model.</summary>
    public static Vector3 InSpriteSpace(Item staff) => staff.HeldModel?.TipInSpriteSpace ?? Vector3.Zero;

    /// <summary>The tip of <paramref name="staff"/> in the hand of <paramref name="model"/> (the left one when
    /// <paramref name="offhand"/>), posed as it is drawn from <paramref name="eye"/> with the given look and
    /// first-person back offset.</summary>
    public static Vector3 Drawn(PlayerModel model, Item staff, Vector3 eye, float yawDeg, float pitchDeg,
        float backOffset, bool offhand) =>
        Vector3.Transform(InSpriteSpace(staff),
            HeldItemPose.SpriteMatrix(model, staff, eye, yawDeg, pitchDeg, backOffset, offhand));

    /// <summary>The tip of <paramref name="staff"/> held by a body at rest whose eye is at <paramref name="eye"/>
    /// looking along <paramref name="forward"/>, its arm in a held channel's pose when <paramref name="channeling"/>:
    /// what the authoritative side sends a spell from.</summary>
    public static Vector3 Rest(Item staff, Vector3 eye, Vector3 forward, bool offhand, bool channeling = false)
    {
        var bodies = _rest ??= new PlayerModel?[4];
        var model = bodies[(offhand ? 1 : 0) + (channeling ? 2 : 0)] ??= Settled(offhand, channeling);
        var (yaw, pitch) = Look(forward);
        return Drawn(model, staff, eye, yaw, pitch, 0f, offhand);
    }

    // A body standing still long enough for its carrying arm (and a held channel's pose) to have settled
    private static PlayerModel Settled(bool offhand, bool channeling)
    {
        var model = new PlayerModel { HoldingItem = !offhand, HoldingOffhand = offhand, Channeling = channeling };
        for (var i = 0; i < 20; i++)
            model.Update(0.1f, 0f);
        return model;
    }

    /// <summary>The yaw and pitch in degrees of a view direction, the inverse of <see cref="Vector3Utils.FromYawPitch"/>.</summary>
    internal static (float Yaw, float Pitch) Look(Vector3 forward)
    {
        if (forward.LengthSquared() < 1e-8f) return (-90f, 0f);
        var aim = Vector3.Normalize(forward);
        return (MathUtils.ToDegrees(MathF.Atan2(aim.Z, aim.X)),
            MathUtils.ToDegrees(MathF.Asin(Math.Clamp(aim.Y, -1f, 1f))));
    }
}
