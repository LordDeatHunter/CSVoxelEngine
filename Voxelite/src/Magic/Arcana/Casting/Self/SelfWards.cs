using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;
using VoxelEngine.Player;

namespace VoxelEngine.Magic.Arcana.Casting.Self;

/// <summary>
/// What a self cast's lasting effects do between casts, on the authoritative side, once a frame: a verdant body that
/// stands still heals a point every <see cref="StatusEffectWard.HealStillSeconds"/>, one that ate honey every
/// <see cref="StatusEffectWard.HealSeconds"/> whatever it does; a mob blow that lands on a body
/// (its pool's <see cref="PlayerHealth.MobBlows"/> moved) marks it struck for this frame (<see cref="WasStruck"/>, which
/// the helper spirit answers) and, with a static crackle on, shocks the nearest hostile mob and ends the crackle. The
/// rest of a ward (less damage, no knockback, a light step) is read where it applies: the pool, the physics, the
/// mobs' notice.
/// </summary>
internal sealed class SelfWards(FormWorld world)
{
    // Per body: the blows counted so far, where it stood last frame and how long it has stood still, and the way to its
    // next point of steady healing
    private sealed class Watch
    {
        public int Blows;
        public Vector3 Last;
        public float Still;
        public float Mending;
    }

    private readonly ConditionalWeakTable<PlayerContext, Watch> _watch = new();
    private readonly List<(PlayerContext Player, IMobTarget? Body)> _players = [];
    private readonly HashSet<PlayerContext> _struck = [];

    /// <summary>Whether a mob's blow landed on <paramref name="player"/> this frame.</summary>
    public bool WasStruck(PlayerContext player) => _struck.Contains(player);

    /// <summary>One frame of every watched body.</summary>
    public void Update(float deltaTime)
    {
        _struck.Clear();
        world.Players(_players);
        foreach (var (player, body) in _players)
        {
            if (player.Health is not { } health) continue;
            var watch = _watch.GetOrCreateValue(player);
            var blows = health.MobBlows;
            var struck = blows > watch.Blows;
            watch.Blows = blows;
            if (body == null)
            {
                watch.Still = 0f;
                continue;
            }
            if (struck)
            {
                _struck.Add(player);
                if (health.Effects.Ward.ShocksAttacker) Discharge(player, body);
            }
            HealStill(player, body, health, watch, deltaTime);
            HealSteadily(player, health, watch, deltaTime);
        }
    }

    // The crackle answers the blow: the nearest hostile mob is shocked, and the crackle is spent
    private void Discharge(PlayerContext player, IMobTarget body)
    {
        var effect = StatusEffectRegistry.Require(SelfEffects.StaticCharge);
        var mob = Seeking.Nearest(world.Mobs, body.Eye, SelfCastConfig.StaticReach, hostileOnly: true);
        if (mob != null)
            world.Shock(player, mob, SelfCastConfig.StaticDamage, body.Eye - Vector3.UnitY * 0.6f,
                effect.TintLinear is { } tint ? ColorSpace.LinearToSrgb(tint) : Vector3.One);
        player.Health!.Effects.Remove(effect);
        world.MarkStatus(player);
    }

    // Honeyed: a point of health every so often, moving or not
    private void HealSteadily(PlayerContext player, PlayerHealth health, Watch watch, float deltaTime)
    {
        var pace = health.Effects.Ward.HealSeconds;
        if (pace <= 0f)
        {
            watch.Mending = 0f;
            return;
        }
        watch.Mending += deltaTime;
        if (watch.Mending < pace) return;
        watch.Mending -= pace;
        world.Heal(player, 1);
    }

    // Verdant: a point of health every so often while the body stands still
    private void HealStill(PlayerContext player, IMobTarget body, PlayerHealth health, Watch watch, float deltaTime)
    {
        var moved = Vector3.DistanceSquared(body.Eye, watch.Last) > 0.0025f;
        watch.Last = body.Eye;
        var pace = health.Effects.Ward.HealStillSeconds;
        if (pace <= 0f || moved)
        {
            watch.Still = 0f;
            return;
        }
        watch.Still += deltaTime;
        if (watch.Still < pace) return;
        watch.Still -= pace;
        world.Heal(player, 1);
    }
}
