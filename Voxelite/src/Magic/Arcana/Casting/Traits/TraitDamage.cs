namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>The one measure of a spell's strength the things a trait leaves behind share (a patch, a cloud, a bolt
/// from the sky), whatever form cast it.</summary>
internal static class TraitDamage
{
    /// <summary>The damage a second <paramref name="cast"/>'s spell stands for: a held form's own, and for a form
    /// cast once <see cref="TraitEffectConfig.CastOncePowerPerSecond"/> of its power.</summary>
    public static float PerSecond(FormCast cast) => cast.PowerScale * cast.Reading.Power
        * (cast.Reading.Held ? CircleCastConfig.HeldDamagePerPower : TraitEffectConfig.CastOncePowerPerSecond);
}
