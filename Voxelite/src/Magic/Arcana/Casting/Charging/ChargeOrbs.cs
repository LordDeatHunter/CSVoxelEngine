using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Shapes;
using VoxelEngine.Magic.Sprites;
using VoxelEngine.Magic.Tip;

namespace VoxelEngine.Magic.Arcana.Casting.Charging;

/// <summary>
/// The orbs of a spell being charged, a <see cref="World"/> component built only where frames are drawn; main thread
/// only and purely cosmetic. Every caster who holds a charge (the local player's own, a remote player's as the server
/// lists it in its <see cref="Channels.StaffLook"/>) shows the charge's orbs circling the drawn tip of its staff, in
/// the spell's two colors by turns: the circle tightens, the orbs grow and they turn faster the fuller the charge.
/// </summary>
internal sealed class ChargeOrbs(World world)
{
    // How far round each caster's orbs have turned, in turns; -1 is the local player
    private readonly Dictionary<int, float> _turns = [];
    private readonly List<int> _gone = [];

    /// <summary>One frame: every held charge's orbs turn on, faster the fuller it is.</summary>
    internal void Update(float deltaTime)
    {
        Turn(-1, world.LocalPlayer.LocalContext().Charge.Look(world.Clock.Now), deltaTime);
        foreach (var remote in world.Others.Players)
            Turn(remote.Id, remote.Staff.Charge, deltaTime);
        // A caster who left takes its phase along
        _gone.Clear();
        foreach (var id in _turns.Keys)
            if (id != -1 && !Listed(id))
                _gone.Add(id);
        foreach (var id in _gone) _turns.Remove(id);
    }

    /// <summary>Adds this frame's orbs.</summary>
    internal void AppendTo(List<SpellSprite> sprites)
    {
        var local = world.LocalPlayer.LocalContext();
        if (local.Charge.Look(world.Clock.Now) is { IsHeld: true } own && world.StaffTips.Local() is { } localTip)
            Draw(own, localTip, local.Forward, _turns.GetValueOrDefault(-1), sprites);
        foreach (var remote in world.Others.Players)
            if (remote.Staff.Charge.IsHeld && StaffTips.Of(remote) is { } remoteTip)
                Draw(remote.Staff.Charge, remoteTip, Vector3Utils.FromYawPitch(remote.Yaw, remote.Pitch),
                    _turns.GetValueOrDefault(remote.Id), sprites);
    }

    /// <summary>Turns a second the orbs of a charge at <paramref name="level"/> make: more the fuller it is.</summary>
    internal static float TurnsPerSecond(float level) =>
        MathUtils.Lerp(SpellChargeConfig.OrbTurnsStart, SpellChargeConfig.OrbTurnsFull, MathUtils.Clamp01(level));

    private void Turn(int key, ChargeLook look, float deltaTime)
    {
        if (!look.IsHeld)
        {
            _turns.Remove(key);
            return;
        }
        _turns[key] = (_turns.GetValueOrDefault(key) + TurnsPerSecond(look.Level) * deltaTime) % 1f;
    }

    private bool Listed(int id)
    {
        foreach (var remote in world.Others.Players)
            if (remote.Id == id)
                return true;
        return false;
    }

    // The orbs stand evenly on a circle about the tip, square to the way the caster faces
    private static void Draw(ChargeLook look, Vector3 tip, Vector3 forward, float turns, List<SpellSprite> sprites)
    {
        forward.BillboardBasis(out var right, out var up);
        var circle = MathUtils.Lerp(SpellChargeConfig.OrbCircleStart, SpellChargeConfig.OrbCircleFull, look.Level);
        var size = MathUtils.Lerp(SpellChargeConfig.OrbSizeStart, SpellChargeConfig.OrbSizeFull, look.Level);
        for (var i = 0; i < look.Orbs; i++)
        {
            var angle = (turns + i / (float)look.Orbs) * MathF.Tau;
            var color = i % 2 == 0 ? look.ColorSrgb : look.AccentSrgb;
            sprites.Add(new SpellSprite(tip + (right * MathF.Cos(angle) + up * MathF.Sin(angle)) * circle, size,
                ShapeStrips.Orb, false, 0f, ShapeStrips.Tint(color), 1f));
        }
    }
}
