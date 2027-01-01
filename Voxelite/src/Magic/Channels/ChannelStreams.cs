using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Sprites;
using VoxelEngine.Magic.Tip;

namespace VoxelEngine.Magic.Channels;

/// <summary>
/// The held channels drawn as streams (a spray, a jet), a <see cref="World"/> component built only where frames are
/// drawn; main thread only and purely cosmetic, the stream twin of <see cref="ChannelBeams"/>. Every caster who holds
/// a <see cref="ChannelForm.Stream"/> channel (the local player's own, a remote player's as the server lists it)
/// sheds puffs of the spell's sprite from the drawn tip of its staff toward where it aims (<see cref="SpellAim"/>),
/// fanned over the channel's cone; a puff flies the channel's range in its life, grows as it goes and dies on the
/// first solid cell. What the stream does stays on the tick, on the authoritative side.
/// </summary>
internal sealed class ChannelStreams
{
    private struct Puff
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public float Age;
        public float EndSize;
        public byte Sprite;
        public Vector3 Tint;
    }

    private readonly World _world;
    private readonly ChunkManager _chunks;
    private readonly List<Puff> _puffs = [];
    private readonly Dictionary<int, float> _owed = [];
    private uint _seed = 0x9E3779B9;

    internal ChannelStreams(World world, ChunkManager chunks)
    {
        _world = world;
        _chunks = chunks;
    }

    /// <summary>How many puffs are in the air.</summary>
    internal int Count => _puffs.Count;

    /// <summary>One frame: every held stream sheds its puffs, and every puff flies on.</summary>
    internal void Update(float deltaTime)
    {
        var local = _world.LocalPlayer.LocalContext();
        if (local.Channel.Look.Form == ChannelForm.Stream && _world.StaffTips.Local() is { } localTip)
            Shed(-1, local.Channel.Look, local.Eye, local.Forward, localTip, deltaTime);
        foreach (var remote in _world.Others.Players)
            if (remote.Staff.Channel.Form == ChannelForm.Stream && StaffTips.Of(remote) is { } remoteTip)
                Shed(remote.Id, remote.Staff.Channel, remote.Eye, Vector3Utils.FromYawPitch(remote.Yaw, remote.Pitch),
                    remoteTip, deltaTime);

        for (var i = _puffs.Count - 1; i >= 0; i--)
        {
            var puff = _puffs[i];
            puff.Age += deltaTime;
            puff.Position += puff.Velocity * deltaTime;
            var solid = _chunks.TryGetCell(MathUtils.FloorToInt(puff.Position.X), MathUtils.FloorToInt(puff.Position.Y),
                MathUtils.FloorToInt(puff.Position.Z), out var id, out _) && BlockType.IsSolid(id);
            if (puff.Age >= CircleCastConfig.StreamPuffSeconds || solid) _puffs.RemoveAt(i);
            else _puffs[i] = puff;
        }
    }

    /// <summary>Adds this frame's puffs: each grows from its start size to the width of the cone where it is.</summary>
    internal void AppendTo(List<SpellSprite> sprites)
    {
        foreach (var puff in _puffs)
        {
            var t = puff.Age / CircleCastConfig.StreamPuffSeconds;
            sprites.Add(new SpellSprite(puff.Position, MathUtils.Lerp(CircleCastConfig.StreamPuffStartBlocks, puff.EndSize, t),
                puff.Sprite, false, puff.Age, puff.Tint, 1f - t * t * t));
        }
    }

    // The puffs one caster's stream owes this frame, each along a direction inside the cone
    private void Shed(int key, ChannelLook look, Vector3 eye, Vector3 forward, Vector3 tip, float deltaTime)
    {
        var aim = SpellAim.Resolve(eye, forward, tip, MathF.Max(look.Range, CircleCastConfig.MinAimBlocks), _chunks,
            _world.Mobs);
        aim.Direction.BillboardBasis(out var right, out var up);
        var owed = _owed.GetValueOrDefault(key) + deltaTime * CircleCastConfig.StreamPuffsPerSecond;
        var speed = look.Range / CircleCastConfig.StreamPuffSeconds;
        var tan = MathF.Tan(look.Spread);
        var tint = SpellLook.TintOf(look.Sprite, look.ColorSrgb);
        while (owed >= 1f)
        {
            owed -= 1f;
            if (_puffs.Count >= CircleCastConfig.MaxStreamPuffs) _puffs.RemoveAt(0);
            // A point in the unit disc: where in the cone this puff flies
            var angle = Next() * MathF.Tau;
            var radius = MathF.Sqrt(Next());
            var direction = Vector3.Normalize(aim.Direction
                                              + (right * MathF.Cos(angle) + up * MathF.Sin(angle)) * (radius * tan));
            _puffs.Add(new Puff
            {
                Position = aim.Origin + direction * (Next() * speed * deltaTime),
                Velocity = direction * (speed * (0.85f + 0.3f * Next())),
                Age = 0f,
                EndSize = MathF.Max(CircleCastConfig.StreamPuffStartBlocks, look.Range * tan * 1.1f),
                Sprite = look.Sprite,
                Tint = tint,
            });
        }
        _owed[key] = owed;
    }

    // A cosmetic 0..1 sequence of the stream's own (which way a puff goes changes nothing in the game)
    private float Next()
    {
        _seed ^= _seed << 13;
        _seed ^= _seed >> 17;
        _seed ^= _seed << 5;
        return (_seed & 0xFFFFFF) / (float)0x1000000;
    }
}
