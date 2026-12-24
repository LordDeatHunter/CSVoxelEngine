using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Forms;
using VoxelEngine.Magic.Arcana.Casting.Shapes;
using VoxelEngine.Magic.Sprites;
using VoxelEngine.Magic.Tip;

namespace VoxelEngine.Magic.Channels;

/// <summary>
/// The held channels drawn as a jet, a <see cref="World"/> component built only where frames are drawn; main thread
/// only and purely cosmetic, the jet twin of <see cref="ChannelStreams"/>. Every caster who holds a
/// <see cref="ChannelForm.Jet"/> channel (the local player's own, a remote player's as the server lists it) shows one
/// unbroken ribbon along the very path the authoritative side delivers on (<see cref="JetArc"/>), from the drawn tip
/// of its staff, bending down as it goes, the strip flowing along it, with a burst of the spell's own strip where it
/// lands. It keeps nothing between frames.
/// </summary>
internal sealed class ChannelJets
{
    private const float SplashBlocks = 1.1f;

    private readonly World _world;
    private readonly ChunkManager _chunks;

    internal ChannelJets(World world, ChunkManager chunks)
    {
        _world = world;
        _chunks = chunks;
    }

    /// <summary>Adds this frame's stretches of every held jet.</summary>
    internal void AppendTo(List<SpellSprite> sprites)
    {
        var local = _world.LocalPlayer.LocalContext();
        if (local.Channel.Look.Form == ChannelForm.Jet && _world.StaffTips.Local() is { } localTip)
            Draw(local.Channel.Look, local.Eye, local.Forward, localTip, sprites);
        foreach (var remote in _world.RemotePlayers)
            if (remote.Staff.Channel.Form == ChannelForm.Jet && StaffTips.Of(remote) is { } remoteTip)
                Draw(remote.Staff.Channel, remote.Eye, Vector3Utils.FromYawPitch(remote.Yaw, remote.Pitch), remoteTip,
                    sprites);
    }

    private void Draw(ChannelLook look, Vector3 eye, Vector3 forward, Vector3 tip, List<SpellSprite> sprites)
    {
        var aim = SpellAim.Resolve(eye, forward, tip, MathF.Max(look.Range, CircleCastConfig.MinAimBlocks), _chunks,
            _world.Mobs);
        Span<Vector3> points = stackalloc Vector3[JetArc.MaxPoints];
        var direction = FormSight.Aim(eye, forward, aim.Origin, MathF.Max(look.Range, CircleCastConfig.MinAimBlocks),
            _chunks, _world.Mobs);
        var count = JetArc.Trace(aim.Origin, direction, look.Range, look.Spread, _chunks, _world.Mobs, points,
            out var mob, out var cell);
        var tint = ShapeStrips.Tint(look.ColorSrgb);
        var now = (float)_world.Now;
        var width = look.Spread * 2f;
        for (var i = 1; i < count; i++)
        {
            var half = (points[i] - points[i - 1]) * 0.5f;
            // Every stretch shows the same frame of a strip that tiles along itself, so the ribbon has no seams
            sprites.Add(new SpellSprite(points[i - 1] + half, width, ShapeStrips.Jet, false, now, tint, 1f)
            {
                Axis = half * 1.04f,
            });
        }
        if (mob == null && cell == null) return;
        sprites.Add(new SpellSprite(points[count - 1], SplashBlocks, look.Sprite, false, now,
            SpellLook.TintOf(look.Sprite, look.ColorSrgb), 0.9f));
    }
}
