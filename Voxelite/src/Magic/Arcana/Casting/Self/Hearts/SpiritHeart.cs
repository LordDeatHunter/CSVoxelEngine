namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Soul on yourself: a small helper spirit stays near and strikes what hurts you (<see cref="WardSpiritBody"/>).</summary>
internal sealed class SpiritHeart : ISelfHeart
{
    public string Id => "spirit";

    public void Cast(SelfCast cast)
    {
        SelfEffects.CallSpirit(cast, cast.HeartStrength);
    }
}
