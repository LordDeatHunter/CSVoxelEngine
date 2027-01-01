namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Echo on yourself: a ping that briefly outlines ores and mobs behind stone (<see cref="SelfEffects.Ping"/>).</summary>
internal sealed class PingHeart : ISelfHeart
{
    public string Id => "pulse";

    public void Cast(SelfCast cast)
    {
        SelfEffects.Ping(cast, cast.HeartStrength);
    }
}
