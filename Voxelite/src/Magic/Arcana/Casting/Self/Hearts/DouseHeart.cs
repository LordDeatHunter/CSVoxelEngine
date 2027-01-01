namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Water on yourself: puts out the flames on you and around your feet and wets you through (<c>soaked</c>).</summary>
internal sealed class DouseHeart : ISelfHeart
{
    public string Id => "jet";

    public void Cast(SelfCast cast)
    {
        SelfEffects.Soak(cast, cast.HeartStrength);
    }
}
