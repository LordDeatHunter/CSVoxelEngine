namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Fire on yourself: warms and dries, against the frostburn and the cold, at the price of a little heat and health (<see cref="SelfEffects.Warm"/>).</summary>
internal sealed class WarmHeart : ISelfHeart
{
    public string Id => "spray";

    public void Cast(SelfCast cast)
    {
        SelfEffects.Warm(cast);
    }
}
