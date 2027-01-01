namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Storm on yourself: a static crackle that shocks the next mob whose blow lands (<see cref="SelfWards"/>); standing in water or soaked, it shocks you as well.</summary>
internal sealed class StaticHeart : ISelfHeart
{
    public string Id => "chain";

    public void Cast(SelfCast cast)
    {
        SelfEffects.Charge(cast, cast.HeartStrength);
    }
}
