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
/// of its staff, bending down as it goes, the strip flowing along it; drops fall off the arc as it goes (more of them
/// the longer it runs), and where it lands a crown of the spell's own splash rises again and again with spray thrown
/// up out of it. Every drop is a function of the world's clock and its place on the arc, so it keeps nothing between
/// frames and looks the same for every viewer of the same jet.
/// </summary>
internal sealed class ChannelJets
{
    private const float SplashBlocks = 1.1f;
    // The crown: the impact strip replayed while the jet lands (its 14 frames of 0.05 s)
    private const float CrownBlocks = 1.5f;
    private const float CrownSeconds = 0.7f;
    // Drops falling off the arc: one per stretch at a time, each living DropSeconds
    private const float DropSeconds = 0.5f;
    private const float DropBlocks = 0.16f;
    private const float DropGravity = 16f;
    private const float DropDrift = 1.2f;
    // Spray at the landing: drops thrown up and out of the crown
    private const int SprayDrops = 6;
    private const float SpraySeconds = 0.42f;
    private const float SprayUp = 5f;
    private const float SprayOut = 2.4f;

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
        foreach (var remote in _world.Others.Players)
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
        var now = (float)_world.Clock.Now;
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
        Drops(points[..count], tint, now, sprites);
        if (mob == null && cell == null) return;
        var end = points[count - 1];
        var splashTint = SpellLook.TintOf(look.Sprite, look.ColorSrgb);
        sprites.Add(new SpellSprite(end, SplashBlocks, look.Sprite, false, now, splashTint, 0.9f));
        // The impact strip stands on a ground line low in its frame, so its center sits above the landing
        sprites.Add(new SpellSprite(end + Vector3.UnitY * (CrownBlocks * 0.3f), CrownBlocks, look.Sprite, true,
            now % CrownSeconds, splashTint, 0.95f));
        Spray(end, tint, now, sprites);
    }

    // One drop per stretch of the arc at a time: it leaves the stream at a hashed point of the stretch with the
    // stream's own way and a little sideways drift, and falls
    private static void Drops(ReadOnlySpan<Vector3> points, Vector3 tint, float now, List<SpellSprite> sprites)
    {
        for (var i = 1; i < points.Length; i++)
        {
            var phase = Hash(i, 1);
            var age = Fract(now / DropSeconds + phase) * DropSeconds;
            var cycle = MathF.Floor(now / DropSeconds + phase);
            var along = points[i] - points[i - 1];
            var start = points[i - 1] + along * Hash(i, (int)cycle);
            var drift = new Vector3(Hash(i, (int)cycle + 7) - 0.5f, 0f, Hash(i, (int)cycle + 13) - 0.5f) * DropDrift;
            var velocity = along * 0.6f / MathF.Max(0.05f, along.Length()) + drift;
            var at = start + velocity * age - Vector3.UnitY * (0.5f * DropGravity * age * age);
            sprites.Add(new SpellSprite(at, DropBlocks, ShapeStrips.Orb, false, now, tint, 1f));
        }
    }

    // Drops thrown up and out of the landing on short arcs, each on its own clock so the spray never pulses as one
    private static void Spray(Vector3 end, Vector3 tint, float now, List<SpellSprite> sprites)
    {
        for (var k = 0; k < SprayDrops; k++)
        {
            var phase = Hash(k, 101);
            var age = Fract(now / SpraySeconds + phase) * SpraySeconds;
            var cycle = (int)MathF.Floor(now / SpraySeconds + phase);
            var angle = MathF.Tau * (k + Hash(k, cycle)) / SprayDrops;
            var outward = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle))
                          * (SprayOut * (0.6f + 0.4f * Hash(k, cycle + 3)));
            var up = SprayUp * (0.7f + 0.3f * Hash(k, cycle + 5));
            var at = end + outward * age + Vector3.UnitY * (up * age - 0.5f * DropGravity * age * age);
            sprites.Add(new SpellSprite(at, DropBlocks, ShapeStrips.Orb, false, now, tint, 1f));
        }
    }

    private static float Fract(float x) => x - MathF.Floor(x);

    // A fraction in [0, 1) of two integers, the same on every machine
    private static float Hash(int a, int b)
    {
        var h = (uint)(a * 73856093) ^ (uint)(b * 19349663);
        h ^= h >> 13;
        h *= 0x5bd1e995;
        h ^= h >> 15;
        return (h & 0xFFFFFF) / 16777216f;
    }
}
