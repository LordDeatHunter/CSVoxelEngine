using System.Numerics;

namespace VoxelEngine.Content.StatusEffects;

/// <summary>
/// What an effect does to the body that carries it beyond damage and slowing: the lasting half of a self cast (a stone
/// skin, a light step, a static crackle). Every field is neutral by default, so an effect without a <c>ward</c> block
/// changes nothing here. Read by the player's damage, physics, the mobs' notice and the self wards
/// (<see cref="Magic.Arcana.Casting.Self.SelfWards"/>); a mob ignores it.
/// </summary>
/// <param name="DamageFactor">What a blow that is not magic, drowning or the weather is multiplied by (0..1).</param>
/// <param name="KnockbackFactor">What a hit's shove is multiplied by (0..1).</param>
/// <param name="JumpFactor">What a jump's speed is multiplied by (0..2; 0 allows no jump).</param>
/// <param name="GravityFactor">What gravity is multiplied by while airborne (above 0).</param>
/// <param name="SpeedFactor">How much faster the body walks (1..2).</param>
/// <param name="NoticeFactor">What the range mobs notice the body from is multiplied by (0..1).</param>
/// <param name="Light">Whether the body sheds light in the effect's tint.</param>
/// <param name="ShocksAttacker">Whether the next mob whose blow lands is shocked, which ends the effect.</param>
/// <param name="HealStillSeconds">Seconds standing still per point of health restored; 0 for none.</param>
/// <param name="HealSeconds">Seconds per point of health restored, moving or not; 0 for none.</param>
public sealed record StatusEffectWard(float DamageFactor = 1f, float KnockbackFactor = 1f, float JumpFactor = 1f,
    float GravityFactor = 1f, float SpeedFactor = 1f, float NoticeFactor = 1f, bool Light = false,
    bool ShocksAttacker = false, float HealStillSeconds = 0f, float HealSeconds = 0f)
{
    /// <summary>The ward of an effect with none: every field neutral.</summary>
    public static StatusEffectWard None { get; } = new();

    /// <summary>Whether any field is not neutral.</summary>
    public bool DoesSomething => this != None;

    /// <summary>The light a warded body sheds, in linear light; zero when it sheds none.</summary>
    public static Vector3 LightOf(StatusEffect effect) =>
        effect.Ward.Light ? effect.TintLinear ?? Vector3.One : Vector3.Zero;
}
