using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.Status;

namespace VoxelEngine.Entities;

/// <summary>
/// A player a hostile mob can chase and hurt: the local <see cref="Camera"/> in singleplayer, or a
/// connected <c>ServerPlayer</c> on a dedicated server. The mob managers pick the nearest one per
/// mob (<see cref="MobTargets.Nearest"/>) and bill a landed hit through <see cref="TakeHit"/>.
/// </summary>
public interface IMobTarget
{
    /// <summary>The player's eye; the body box hangs <see cref="Camera.EyeHeight"/> below it.</summary>
    Vector3 Eye { get; }

    /// <summary>How fast and which way the player moves, in blocks per second: the ring spawners lead a
    /// moving player (<see cref="Simulation.SpawnOrigin"/>) and drop the mobs it leaves far behind
    /// (<see cref="MobTargets.OutOfPlay"/>). Zero for a target that does not report it.</summary>
    Vector3 Velocity => Vector3.Zero;

    /// <summary>The way the player looks, a unit vector (zero for a target that does not report it): a mob with a
    /// guard raises it against a target facing it (<see cref="Guarding.MobGuard"/>).</summary>
    Vector3 Facing => Vector3.Zero;

    /// <summary>Whether no mob hit can hurt this player right now (creative or flying). Mobs still
    /// chase an immune player when no other is in play, so a hovering camera can film them.</summary>
    bool IsImmune { get; }

    /// <summary>Whether the player sneaks, which halves the range a mob notices it from
    /// (<see cref="MobTargets.NoticeRadius"/>): the camera's own crouch, or a connected player's
    /// cosmetic flag, which is untrusted but can only ever help the one who claims it.</summary>
    bool IsSneaking => false;

    /// <summary>Whether the player stands on the ground: a target in the air at a shockwave's impact (it jumped it) is
    /// spared. The camera's own, or a connected player's last accepted state's.</summary>
    bool IsGrounded => true;

    /// <summary>Whether the player flies (noclip): a flying body is noclip. The camera's own flight flag, or a connected player's server-owned one.</summary>
    bool IsFlying => false;

    /// <summary>Whether fire wisps take the player for one of their own (worn gear with
    /// <see cref="Items.GearAbility.WispFriend"/>, the wisp charm): a wisp leaves it be until it is hurt.</summary>
    bool IsWispFriend => false;

    /// <summary>Whether the player wears something on its feet (boots in the <see cref="Items.GearSlot.Feet"/> slot),
    /// which keeps a touch effect underfoot off its skin (a dart frog it steps on).</summary>
    bool FeetCovered => false;

    /// <summary>Whether the player's body is in the water deep enough to swim: a swimmer's splashing alarms fish from
    /// further off (<see cref="Config.WildlifeConfig.FishSwimmerAlertFactor"/>).</summary>
    bool IsInWater => false;

    /// <summary>The item the player holds out (its selected slot; 0 empty-handed): a wild animal shown its own food
    /// (<see cref="EntityType.Tame"/>) may be lured by it rather than attack.</summary>
    ushort HeldItem => 0;

    /// <summary>The key a tamed animal knows its owner by (<see cref="Taming.TameBond.IsOwnedBy"/>): a connected player's
    /// name, empty for the local player.</summary>
    string Name => "";

    /// <summary>The server's id of a connected player, 0 for the local player.</summary>
    int PlayerId => 0;

    /// <summary>Whether the player is dead: a dead body pushes nothing. A connected player
    /// reports its server-owned death here, the local camera its health pool's. Mobs lose interest in a dead player.</summary>
    bool IsDead => false;

    /// <summary>Whether the player watches a scene (<see cref="Player.Scenes.SceneCamera"/>): nothing hurts or moves them and no
    /// mob minds them meanwhile. Set by the side that decides scenes; a target that is no player never is in one.</summary>
    bool InScene
    {
        get => false;
        set { }
    }

    /// <summary>How much of its health pool the player has left, 0..1: a scavenger circles over a weakened one and
    /// goes for one badly hurt (<see cref="Wildlife.Vulture"/>). 1 for a target that does not report it.</summary>
    float HealthFraction => 1f;

    /// <summary>The target's status effects, null where nothing may apply them (a stand-in target, a
    /// server's camera). <see cref="StatusEffects.Apply(IMobTarget, string, float)"/> applies through it.</summary>
    StatusEffectSet? Effects => null;

    /// <summary>A mob hit reached the player: take <paramref name="damage"/> and a knockback shove along the
    /// horizontal <paramref name="awayHorizontal"/> (from the attacker toward the player) at
    /// <paramref name="knockbackSpeed"/> plus an upward <paramref name="lift"/>. <paramref name="kind"/> decides
    /// whether a raised guard can turn it. <paramref name="attacker"/> is the mob's display name, which a death
    /// names in its message. Returns whether the hit landed; a blocked one deals no damage, and the caller bills
    /// and applies on-hit effects only for a landed one.</summary>
    bool TakeHit(int damage, HitKind kind, Vector3 awayHorizontal, float knockbackSpeed, float lift,
        string? attacker = null);

    /// <summary>A frost mob's cold lands on the player (a yeti's roar, a frost wisp's touch): its cold gauge rises by
    /// <paramref name="amount"/> (0..1 of the gauge), less what its warm clothes hold off
    /// (<see cref="Player.Climate.ClimateExposure.Chill"/>); a target with no gauge of its own ignores it.</summary>
    void Chill(float amount) { }

    /// <summary>Restores up to <paramref name="amount"/> HP (a conquered tower floor's reward); a target with no
    /// health pool of its own ignores it.</summary>
    void Heal(int amount) { }
}
