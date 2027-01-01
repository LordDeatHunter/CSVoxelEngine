namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Time on yourself: a breath of quickened steps (<c>quickened</c>).</summary>
internal sealed class QuickenHeart : ISelfHeart
{
    public string Id => "bubble";

    public void Cast(SelfCast cast)
    {
        cast.Apply(SelfEffects.Quickened, cast.HeartStrength);
    }
}
