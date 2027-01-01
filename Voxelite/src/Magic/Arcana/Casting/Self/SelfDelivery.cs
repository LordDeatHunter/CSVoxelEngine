using System;

namespace VoxelEngine.Magic.Arcana.Casting.Self;

/// <summary>
/// Delivers one self cast: the heart's effect (<see cref="SelfHearts"/>), then every ring trait's
/// (<see cref="ISpellTrait.OnSelf"/>), then the wrap of the heart's strip around the target that every side draws.
/// Authoritative side only; <see cref="CircleCaster"/> calls it once per accepted self cast, and the repeat and split
/// traits call it again for their copies.
/// </summary>
internal static class SelfDelivery
{
    /// <summary>Delivers <paramref name="cast"/>.</summary>
    public static void Deliver(SelfCast cast)
    {
        SelfHearts.Of(cast.Reading.Form.Form)?.Cast(cast);
        foreach (var amount in cast.Self.Traits)
            SpellTraits.Find(amount.Trait.Id)?.OnSelf(cast, amount.Strength);
        cast.World.Show(SpellFx.Wrap(cast.Feet, SpellLook.ColorOf(cast.Reading), SpellLook.SpriteOf(cast.Reading),
            cast.Target.PlayerId, Math.Min(cast.HeartStrength, 4)));
    }
}
