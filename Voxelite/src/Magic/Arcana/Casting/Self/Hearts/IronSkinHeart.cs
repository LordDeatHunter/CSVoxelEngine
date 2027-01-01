namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Metal on yourself: a short-lived armor of metal (<c>iron_skin</c>) that halves blows.</summary>
internal sealed class IronSkinHeart : ISelfHeart
{
    public string Id => "volley";

    public void Cast(SelfCast cast)
    {
        cast.Apply(SelfEffects.IronSkin, cast.HeartStrength);
    }
}
