using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.Railway.Carts;

namespace VoxelEngine.Railway;

/// <summary>
/// Carts and the bodies around them, on the authoritative side: a player who walks into a cart pushes it along (its
/// rider never does), and a cart running into a player or a mob shoves it aside, hurting it and losing some speed when
/// it comes faster than <see cref="RailConfig.HurtSpeed"/>. A server's players carry no velocity of their own, so theirs
/// is read off how far each moved since the last frame. Main thread only.
/// </summary>
internal sealed class CartBodies(World world, bool serverMode)
{
    private const float HurtCooldownSeconds = 0.6f;
    private const float BodyRadius = 0.3f;

    private readonly Dictionary<int, Vector3> _lastFeet = [];
    private readonly Dictionary<int, float> _cooldown = [];
    private readonly List<int> _keys = [];

    public void Update(float deltaTime, IReadOnlyList<Cart> carts)
    {
        if (deltaTime <= 0f) return;
        Cool(deltaTime);
        if (carts.Count == 0) return;
        foreach (var cart in carts)
        {
            if (serverMode)
                foreach (var player in world.ServerPlayers)
                {
                    if (player.IsDead || player.Riding) continue;
                    var feet = player.Position - new Vector3(0f, Camera.EyeHeight, 0f);
                    var velocity = _lastFeet.TryGetValue(player.Id, out var last) ? (feet - last) / deltaTime : Vector3.Zero;
                    Meet(cart, player, feet, velocity, deltaTime);
                }
            else if (cart.Rider != Cart.LocalRider && world.Camera is { } camera)
                Meet(cart, camera, camera.Position - new Vector3(0f, Camera.EyeHeight, 0f), camera.Velocity, deltaTime);
            foreach (var mob in world.Mobs)
            {
                if (mob.IsDead || mob.IsDying) continue;
                MeetMob(cart, mob);
            }
        }
        if (serverMode)
            foreach (var player in world.ServerPlayers)
                _lastFeet[player.Id] = player.Position - new Vector3(0f, Camera.EyeHeight, 0f);
    }

    // A player walking into a cart pushes it; a fast cart running into one knocks it aside and hurts it
    private void Meet(Cart cart, IMobTarget body, Vector3 feet, Vector3 velocity, float deltaTime)
    {
        if (!Touches(cart, feet, BodyRadius, out var along, out var side)) return;
        var toward = -MathF.Sign(along) * cart.Speed;
        if (toward > RailConfig.HurtSpeed && Ready(cart.Id))
        {
            var damage = (int)MathF.Round((toward - RailConfig.HurtSpeed) * RailConfig.HurtPerSpeed);
            body.TakeHit(Math.Max(1, damage), HitKind.Area, side, RailConfig.ShoveSpeed, 0.3f);
            cart.Speed *= 1f - RailConfig.HitBodySpeedLoss;
            return;
        }
        var walk = Vector3.Dot(velocity.FlattenY(), cart.Forward.FlattenY().NormalizeSafeOr(Vector3.Zero));
        // Only a walk into the cart pushes it (from behind it, toward it), up to the walk's own pace
        if (MathF.Sign(walk) != MathF.Sign(along) || MathF.Abs(walk) < 0.2f) return;
        var target = walk * RailConfig.WalkPushShare;
        if (MathF.Abs(cart.Speed) >= MathF.Abs(target) && MathF.Sign(cart.Speed) == MathF.Sign(target)) return;
        cart.Speed += (target - cart.Speed) * MathF.Min(1f, deltaTime * 8f);
    }

    // A moving cart shoves a mob in its way aside, and hurts it coming fast
    private void MeetMob(Cart cart, Mob mob)
    {
        var feet = mob.Position - new Vector3(0f, mob.BodyHalfHeight, 0f);
        if (!Touches(cart, feet, mob.BodyHalfExtent, out var along, out var side)) return;
        var toward = -MathF.Sign(along) * cart.Speed;
        if (toward <= 0.5f) return;
        mob.Shove(side, RailConfig.ShoveSpeed);
        if (toward <= RailConfig.HurtSpeed || !Ready(cart.Id)) return;
        mob.TakeDamage(Math.Max(1, (int)MathF.Round((toward - RailConfig.HurtSpeed) * RailConfig.HurtPerSpeed)));
        cart.Speed *= 1f - RailConfig.HitBodySpeedLoss;
    }

    // Whether a body standing at feet with radius overlaps the cart; along is its place along the cart's forward
    // (+ ahead of the cart toward its span's B) and side the unit way out of the cart's path toward it
    private static bool Touches(Cart cart, Vector3 feet, float radius, out float along, out Vector3 side)
    {
        var forward = cart.Forward.FlattenY().NormalizeSafeOr(Vector3.UnitX);
        var offset = (feet - cart.Position).FlattenY();
        along = Vector3.Dot(offset, forward);
        var lateral = offset - forward * along;
        side = lateral.LengthSquared() > 1e-6f ? Vector3.Normalize(lateral) : new Vector3(-forward.Z, 0f, forward.X);
        if (feet.Y < cart.Position.Y - 0.6f || feet.Y > cart.Position.Y + RailConfig.CartHeight) return false;
        return MathF.Abs(along) < RailConfig.CartLength * 0.5f + radius
               && lateral.Length() < RailConfig.CartHalfWidth + radius;
    }

    private bool Ready(int cartId)
    {
        if (_cooldown.ContainsKey(cartId)) return false;
        _cooldown[cartId] = HurtCooldownSeconds;
        return true;
    }

    private void Cool(float deltaTime)
    {
        _keys.Clear();
        _keys.AddRange(_cooldown.Keys);
        foreach (var id in _keys)
        {
            var left = _cooldown[id] - deltaTime;
            if (left <= 0f) _cooldown.Remove(id);
            else _cooldown[id] = left;
        }
    }
}
