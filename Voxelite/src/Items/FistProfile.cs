using System.Collections.Generic;

namespace VoxelEngine.Items;

/// <summary>
/// What a pair of gloves (an item's <c>equip.fists</c>, worn in the <see cref="GearSlot.Gloves"/> slot) adds to a bare
/// hand. <see cref="Damage"/> and <see cref="UndeadDamage"/> and the <see cref="OnHit"/> effects count only for a punch
/// with an empty main hand (<c>Interaction.Combat.PunchDamage</c>, <c>Interaction.MobStrikes.StrikeMob</c>);
/// <see cref="BlockDamage"/> counts on every block hit that mines like a hand, a wrong tool's and a held block's
/// included (<c>Interaction.Mining.BlockDamage(Item?, ushort, float)</c>), so "a wrong tool mines like a hand" stays
/// true.
/// </summary>
/// <param name="Damage">Flat hit points a bare punch deals on top of the hand's own, before the damage stat scales it.</param>
/// <param name="BlockDamage">Flat damage a hand-like hit removes from a block on top of
/// <c>Interaction.Mining.DefaultBlockDamage</c>.</param>
/// <param name="UndeadDamage">Flat hit points a bare punch adds against an undead mob.</param>
/// <param name="OnHit">Status effects a landed bare punch puts on the mob, each rolled on its own.</param>
public sealed record FistProfile(int Damage, float BlockDamage, int UndeadDamage, IReadOnlyList<GearPassive> OnHit);
