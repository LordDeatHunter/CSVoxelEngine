namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Gravity on yourself: the body is light (<c>weightless</c>): higher jumps, slow falls, unhurt landings.</summary>
internal sealed class LightStepHeart : ISelfHeart
{
    public string Id => "slam";

    public void Cast(SelfCast cast)
    {
        cast.Apply(SelfEffects.Weightless, cast.HeartStrength);
    }
}
