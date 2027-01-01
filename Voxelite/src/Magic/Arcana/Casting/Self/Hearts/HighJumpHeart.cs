namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Air on yourself: a high jump, a gust that throws the body up (and a little along the look), with a breath of featherfall so the landing does not hurt.</summary>
internal sealed class HighJumpHeart : ISelfHeart
{
    public string Id => "gust";

    public void Cast(SelfCast cast)
    {
        var strength = cast.HeartStrength;
        cast.Throw(cast.FlatForward, SelfCastConfig.AirForwardSpeed,
            SelfCastConfig.AirLiftSpeed + SelfCastConfig.AirLiftPerStrength * (strength - 1));
        cast.Apply(SelfEffects.Featherfall, strength, SelfCastConfig.AirFeatherShare);
    }
}
