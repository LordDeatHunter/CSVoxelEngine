namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Light on yourself: a glow around the body (<c>radiant</c>) for its duration.</summary>
internal sealed class RadiantHeart : ISelfHeart
{
    public string Id => "beam";

    public void Cast(SelfCast cast)
    {
        cast.Apply(SelfEffects.Radiant, cast.HeartStrength);
    }
}
