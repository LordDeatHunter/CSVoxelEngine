using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting;

namespace VoxelEngine.Magic.Sprites;

/// <summary>
/// The marks of the viewer's own echo ping (GL-free, main thread, cosmetic): when a ping of the viewer goes out, the
/// ores (the <c>ore</c> tag) and the mobs within its reach are found once and marked for
/// <see cref="SelfCastConfig.PingSeconds"/>, the mobs followed as they move. The marks are drawn through stone (the
/// depthless sprite pass), fading out as the ping ends. Anyone else's ping is only its ring going out.
/// </summary>
public sealed class EchoPings
{
    private const string OreTag = "ore";

    private readonly List<Vector3> _ores = [];
    private readonly List<Mob> _mobs = [];
    private readonly List<(Vector3 At, float Distance)> _found = [];
    private Vector3 _tint = Vector3.One;
    private byte _sprite;
    private float _age = float.MaxValue;

    /// <summary>Whether a ping's marks are showing.</summary>
    public bool Active => _age < SelfCastConfig.PingSeconds;

    /// <summary>The ore cells marked by the ping showing.</summary>
    public IReadOnlyList<Vector3> Ores => _ores;

    /// <summary>The mobs marked by the ping showing.</summary>
    public IReadOnlyList<Mob> Mobs => _mobs;

    /// <summary>
    /// A ping of the viewer from <paramref name="eye"/> reaching <paramref name="reach"/> blocks (capped at
    /// <see cref="SelfCastConfig.PingScanCap"/>): marks the nearest ores (at most <see cref="SelfCastConfig.PingMaxOres"/>)
    /// and every live mob within it.
    /// </summary>
    public void Start(Vector3 eye, float reach, byte sprite, Vector3 tintSrgb, ChunkManager chunks, IReadOnlyList<Mob> mobs)
    {
        _age = 0f;
        _sprite = sprite;
        _tint = tintSrgb;
        var range = Math.Clamp((int)reach, 1, SelfCastConfig.PingScanCap);
        FindOres(eye, range, chunks);
        _mobs.Clear();
        foreach (var mob in mobs)
            if (!mob.IsDead && !mob.IsAmbient && Vector3.DistanceSquared(mob.Position, eye) <= range * range) _mobs.Add(mob);
    }

    private void FindOres(Vector3 eye, int range, ChunkManager chunks)
    {
        _found.Clear();
        var (cx, cy, cz) = eye.BlockCell();
        for (var dx = -range; dx <= range; dx++)
        for (var dy = -range; dy <= range; dy++)
        for (var dz = -range; dz <= range; dz++)
        {
            var distance = dx * dx + dy * dy + dz * dz;
            if (distance > range * range) continue;
            if (!chunks.TryGetCell(cx + dx, cy + dy, cz + dz, out var id, out _) || id == 0
                || !ContentRegistry.IsInTag(OreTag, id)) continue;
            _found.Add((new Vector3(cx + dx + 0.5f, cy + dy + 0.5f, cz + dz + 0.5f), distance));
        }
        _found.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        _ores.Clear();
        for (var i = 0; i < _found.Count && i < SelfCastConfig.PingMaxOres; i++) _ores.Add(_found[i].At);
    }

    public void Update(float deltaTime)
    {
        if (!Active) return;
        _age += deltaTime;
        if (Active) return;
        _ores.Clear();
        _mobs.Clear();
    }

    /// <summary>How opaque the marks are now: full, fading out over the ping's last second.</summary>
    public float Alpha => Active ? MathUtils.Clamp01((SelfCastConfig.PingSeconds - _age) / 1f) * 0.85f : 0f;

    /// <summary>Adds this frame's marks, for the depthless pass.</summary>
    public void AppendTo(List<SpellSprite> sprites)
    {
        if (!Active || _sprite == 0) return;
        var alpha = Alpha;
        foreach (var ore in _ores)
            sprites.Add(new SpellSprite(ore, 0.9f, _sprite, false, _age, _tint, alpha));
        foreach (var mob in _mobs)
            if (!mob.IsDead)
                sprites.Add(new SpellSprite(mob.Position, MathF.Max(0.8f, mob.BodyHalfHeight * 2f), _sprite, false,
                    _age, new Vector3(1f, 0.45f, 0.4f), alpha));
    }
}
