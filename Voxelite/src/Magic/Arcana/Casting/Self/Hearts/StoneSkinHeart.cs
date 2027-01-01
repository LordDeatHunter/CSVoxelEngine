namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Earth on yourself: the skin turns to stone (<c>stone_skin</c>): blows hurt less and shove less, and the body is slow.</summary>
internal sealed class StoneSkinHeart : ISelfHeart
{
    public string Id => "boulder";

    public void Cast(SelfCast cast)
    {
        cast.Apply(SelfEffects.StoneSkin, cast.HeartStrength);
    }
}
