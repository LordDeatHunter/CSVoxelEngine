using System.Numerics;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The shardling: a crystal caster of the crystal caves, a <see cref="CaveCaster"/> whose shard the manager launches as
/// a chilling projectile. Main thread only.
/// </summary>
public sealed class Shardling : CaveCaster
{
    /// <summary>The entity file name (<c>assets/data/entities/shardling.json</c>).</summary>
    public const string EntityName = "shardling";

    private static readonly CasterTuning Tune = new(MobConfig.CaveShardlingHeight, MobConfig.CaveShardlingHalfExtent,
        MobConfig.CaveShardlingWalkSpeed, MobConfig.CaveShardlingJumpSpeed, MobConfig.CaveShardlingShoveSpeed,
        MobConfig.CaveShardlingMinRange, MobConfig.CaveShardlingMaxRange, MobConfig.CaveShardlingFirstCastDelaySeconds,
        MobConfig.CaveShardlingCooldownSeconds, MobConfig.CaveShardlingCooldownJitter, MobConfig.CaveShardSpeed,
        MobConfig.CaveShardDamage);

    public Shardling(EntityType type, Vector3 position, int tier, bool spawnIn = true)
        : base(type, position, tier, Tune.WalkSpeed, Tune.FirstCastDelaySeconds, spawnIn)
    {
    }

    /// <inheritdoc />
    public override CasterTuning Tuning => Tune;

    /// <summary>Throws, naming the model file, unless the model is a humanoid rig with idle, walk and a cast clip
    /// carrying the release event.</summary>
    public static void ValidateContent(EntityType type) => ValidateRig(type, "Shardling");
}
