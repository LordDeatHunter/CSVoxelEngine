namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Void on yourself: the drops around you are drawn to your feet (<see cref="DropDrawBody"/>).</summary>
internal sealed class DrawHeart : ISelfHeart
{
    public string Id => "singularity";

    public void Cast(SelfCast cast)
    {
        SelfEffects.DrawDrops(cast, cast.HeartStrength);
    }
}
