namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Blood on yourself: the health the cast was paid with comes back as mana.</summary>
internal sealed class BloodTradeHeart : ISelfHeart
{
    public string Id => "lance";

    public void Cast(SelfCast cast)
    {
        if (cast.Target.Health is not { } health || cast.Body == null) return;
        // Added to what the pool holds, never past its max (Restore clamps)
        health.Mana.Restore(health.Mana.Current + SelfCastConfig.BloodManaPerStrength * cast.HeartStrength);
        cast.World.MarkStatus(cast.Target);
    }
}
