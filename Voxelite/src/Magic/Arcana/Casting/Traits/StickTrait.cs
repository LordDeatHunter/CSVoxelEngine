using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Stick: shards stay in the mob for a while, longer the stronger the trait. While they do the mob bleeds a little
/// (<see cref="StuckBody"/>) and is marked in <see cref="StuckMetal"/>, which is what draws storm and gravity spells
/// to it. A hit on a mob that already carries shards only keeps them in for longer.
/// </summary>
internal sealed class StickTrait : ISpellTrait
{
    public string Id => "stick";

    /// <summary>On yourself: a short-lived armor of metal (<c>iron_skin</c>).</summary>
    public void OnSelf(SelfCast cast, int strength) => cast.Apply(SelfEffects.IronSkin, strength);

    public void OnMob(in TraitHit hit)
    {
        var seconds = TraitEffectConfig.StickSecondsBase + TraitEffectConfig.StickSecondsPerStrength * hit.Strength;
        var fresh = !StuckMetal.Has(hit.Mob);
        StuckMetal.Mark(hit.Mob, seconds);
        if (fresh) hit.Cast.World.Launch(new StuckBody(hit.Cast, hit.Mob));
    }
}
