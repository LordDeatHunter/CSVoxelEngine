namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Growth on yourself: the body heals slowly while it stands still (<c>verdant</c>, <see cref="SelfWards"/>).</summary>
internal sealed class VerdantHeart : ISelfHeart
{
    public string Id => "vines";

    public void Cast(SelfCast cast)
    {
        cast.Apply(SelfEffects.Verdant, cast.HeartStrength);
    }
}
