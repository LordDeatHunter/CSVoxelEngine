using System;
using System.Numerics;
using VoxelEngine.Entities.Guarding;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Player;

namespace VoxelEngine.Whips;

/// <summary>
/// The left click with a whip in hand: the local player's hold (<see cref="WhipCharge"/>) with what it shows on the body
/// (<see cref="WhipPose"/>), and the blow of any player's lash (<see cref="StrikeFor"/>), which the server runs too. A
/// connected client strikes nothing itself: it tells the server when the whip went up, was lowered or let go, which times
/// the hold (<see cref="WhipClock"/>), and then that the lash landed. Owned by <see cref="LeftClickAction"/>; main thread
/// only.
/// </summary>
internal sealed class WhipAttack(World world, LeftClickAction leftClick, bool clientMode)
{
    private readonly WhipCharge _press = new();
    // The whip the hold belongs to: another one in hand starts over
    private ushort _whipId;

    private Camera Camera => world.Camera;
    private PlayerModel Player => world.Player;

    /// <summary>Whether a lash is on its way out: the hotbar is locked until its blow has landed.</summary>
    internal bool IsLashing => _press.IsLashing;

    /// <summary>The unit way the local player's lash with <paramref name="item"/>, a <paramref name="whip"/>, is sent now:
    /// from the eye to what the crosshair rests on.</summary>
    internal Vector3 AimWith(Item item, WhipProfile whip)
    {
        var (from, way) = Camera.CrosshairRay;
        return WhipAim.WayTo(world.Mobs, Camera.AimEye, from, way, whip.Range, world.GetChunkManager(), item);
    }

    /// <summary>Advances the held <paramref name="item"/>, a whip, by one frame of the attack button.</summary>
    internal void Update(Item item, WhipProfile whip, bool isHolding, float deltaTime, PlayerContext player)
    {
        if (item.Id != _whipId)
        {
            Reset();
            _whipId = item.Id;
        }

        switch (_press.Update(deltaTime, isHolding, whip))
        {
            case WhipStep.Raise:
                Player.Whip.Raise(whip);
                Tell(WorldIntent.HeavyCharge(Camera.AimEye, Camera.LastAimDirection, lowered: false));
                break;
            case WhipStep.Cancel:
                Lower();
                break;
            case WhipStep.Lash:
                Player.Whip.Lash(whip);
                Tell(WorldIntent.WhipLetGo(Camera.AimEye, AimWith(item, whip)));
                break;
            case WhipStep.Land:
                Land(item, whip, player);
                break;
        }
        Camera.ChargingHeavy = _press.IsRaised;
    }

    /// <summary>Drops the hold: a raised whip comes down unstruck and a lash not landed yet strikes nothing (the item was
    /// switched away, a guard came up, the player went down).</summary>
    internal void Reset()
    {
        if (_whipId == 0) return;
        if (_press.IsRaised || _press.IsLashing) Lower();
        _press.Reset();
        Camera.ChargingHeavy = false;
        _whipId = 0;
    }

    /// <summary>
    /// Lands the lash of the whip in <paramref name="player"/>'s hand along the unit <paramref name="direction"/>, let go at
    /// <paramref name="share"/> of its full hold: the one mob it ends on (<see cref="WhipAim"/>) takes its damage, its on-hit
    /// effects and a light tug. Returns whether it struck one.
    /// </summary>
    internal bool StrikeFor(PlayerContext player, Vector3 direction, float share)
    {
        if (player.Inventory.HeldItem is not { Whip: { } whip } held) return false;
        var end = WhipAim.Find(world.Mobs, player.Eye, direction, whip.Range, world.GetChunkManager(), held);
        if (end.Mob == null) return false;
        var damage = (int)MathF.Round(whip.DamageAt(share) * player.Inventory.Equipment.Stats.DamageFactor,
            MidpointRounding.AwayFromZero);
        world.Strikes.StrikeMob(end.Mob, damage, player.Eye, player.Health,
            MobConfig.SlimePunchShoveSpeed * WhipConfig.ShoveShare, LeftClickAction.ShrapnelFor(held, player.Health), held,
            MobBlow.Melee, tool: held, at: end.Point);
        return true;
    }

    private void Land(Item item, WhipProfile whip, PlayerContext player)
    {
        var direction = AimWith(item, whip);
        bool struck;
        if (clientMode)
        {
            Tell(WorldIntent.AttackWith(player.Eye, direction, NetAttackKind.WhipLash, _press.Share));
            var end = WhipAim.Find(world.Mobs, player.Eye, direction, whip.Range, world.GetChunkManager(), item);
            struck = end.Mob != null;
            if (end.Mob != null) world.Strikes.SpawnHitSparks(end.Mob, player.Eye, item, end.Point);
        }
        else
        {
            struck = StrikeFor(player, direction, _press.Share);
        }

        if (!struck) return;
        Player.Whip.HitStop(WhipConfig.HitStopSeconds);
        leftClick.ShowHitMarker();
    }

    private void Lower()
    {
        Player.Whip.Lower();
        Tell(WorldIntent.HeavyCharge(Camera.AimEye, Camera.LastAimDirection, lowered: true));
    }

    // A connected client tells the server what became of the hold: the others see it, and the server times it
    private void Tell(in WorldIntent intent)
    {
        if (clientMode) world.Intents.RaiseIntent(intent);
    }
}
