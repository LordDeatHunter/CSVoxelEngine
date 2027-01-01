using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Status;

namespace VoxelEngine.Player.Grapple;

/// <summary>
/// The blow of a grappling hook whose tip strikes mobs (<see cref="GrappleProfile.Strike"/>): a little damage and a
/// status effect, dealt by whoever is the authority. In singleplayer that is the hook's own hit
/// (<see cref="GrappleHook.Struck"/>). A client only sparks the hit it saw and tells the server
/// (<see cref="NetIntentKind.HookStrike"/>), which finds the mob on that line itself and paces the blows
/// (<see cref="Networking.ServerSide.GrappleClaim.TryStrike"/>). Main thread only.
/// </summary>
internal static class HookStrikes
{
    /// <summary>The local player's <paramref name="hook"/> just struck a mob: deals the blow, or asks the server for it.</summary>
    internal static void Local(World world, GrappleHook hook)
    {
        if (hook.Struck is not { } mob || hook.Thrown?.Strike is not { } strike) return;
        var player = world.LocalPlayer.LocalContext();
        if (!world.IsClientMode)
        {
            Land(world, player, mob, strike);
            return;
        }
        world.Strikes.SpawnHitSparks(mob, player.Eye);
        var line = hook.Tip - GrappleRules.Hand(player.Eye);
        world.Intents.RaiseIntent(WorldIntent.HookStrike(player.Eye,
            line.LengthSquared() > 1e-4f ? Vector3.Normalize(line) : hook.Direction));
    }

    /// <summary>A server deals <paramref name="player"/>'s blow with <paramref name="hook"/> along its aim: to the first
    /// mob on the line from its hand within the hook's reach, short of the first cell the hook would bite. A mob that got
    /// out of the way is missed. False for a hook that strikes nothing.</summary>
    internal static bool ForPlayer(World world, PlayerContext player, GrappleProfile hook)
    {
        if (hook.Strike is not { } strike) return false;
        var hand = GrappleRules.Hand(player.Eye);
        var reach = hook.Reach + GrappleConfig.ServerReachSlackBlocks;
        if (GrappleRules.FirstBite(hand, player.ViewDirection, reach, world.GetChunkManager()) is { } wall)
            reach = Vector3.Distance(hand, wall);
        if (GrappleRules.FirstMob(hand, player.ViewDirection, reach, GrappleConfig.ServerTipHalfExtent, world.Mobs)
            is { } struck)
            Land(world, player, struck.Mob, strike);
        return true;
    }

    private static void Land(World world, PlayerContext player, Mob mob, HookStrike strike)
    {
        if (!world.Strikes.StrikeMob(mob, strike.Damage, player.Eye, player.Health, GrappleConfig.StrikeShoveSpeed)) return;
        var effect = StatusEffectRegistry.Require(strike.Effect);
        StatusEffects.Apply(mob, effect.Name, strike.Seconds / effect.DurationSeconds);
    }
}
