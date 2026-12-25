using VoxelEngine.Content.StatusEffects;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// What a block does to a body that touches it, from its JSON <c>contactDamage</c>: <see cref="Damage"/> every
/// <see cref="Seconds"/>, to a body merely touching it (a cactus) or, with <see cref="WhileMoving"/>, only to one that moves
/// inside it (thorns); to players only unless <see cref="HurtsMobs"/>. Each prick may apply <see cref="Effect"/>.
/// <see cref="Entities.ContactDamage"/> finds the profiles a body touches and <see cref="Entities.ContactTicker"/> bills them.
/// </summary>
public sealed record ContactProfile(
    int Damage, float Seconds, bool WhileMoving = false, bool HurtsMobs = false, string? Effect = null,
    float? EffectSeconds = null)
{
    /// <summary>The share of <see cref="Effect"/>'s own duration a prick applies it for (what
    /// <see cref="Status.StatusEffects"/> takes); 1 when the file names no <c>effectSeconds</c>.</summary>
    public float EffectScale => Effect != null && EffectSeconds is { } seconds
        ? seconds / StatusEffectRegistry.Require(Effect).DurationSeconds
        : 1f;
}
