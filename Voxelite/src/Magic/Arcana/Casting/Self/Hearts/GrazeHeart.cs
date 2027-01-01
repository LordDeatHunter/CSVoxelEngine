namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Hunger on yourself: feeds a little from the wild plants around you; with none to eat it bites you (<see cref="SelfEffects.Graze"/>).</summary>
internal sealed class GrazeHeart : ISelfHeart
{
    public string Id => "maw";

    public void Cast(SelfCast cast)
    {
        SelfEffects.Graze(cast, cast.HeartStrength);
    }
}
