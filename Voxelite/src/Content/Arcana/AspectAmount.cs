namespace VoxelEngine.Content.Arcana;

/// <summary>An aspect a thing carries, at a tier, in a quantity (gas units an alembic would release from it).</summary>
/// <param name="Aspect">The aspect.</param>
/// <param name="Tier">1 for the normal aspect, 2 for the greater one.</param>
/// <param name="Amount">How much, 1 or more.</param>
public readonly record struct AspectAmount(ArcanaAspect Aspect, int Tier, int Amount)
{
    /// <summary>The data form of the aspect and tier: <c>fire</c>, or <c>fire+</c> for greater fire.</summary>
    public string Key => ArcanaKeys.AspectKey(Aspect, Tier);

    /// <summary>The order every list of amounts keeps: by aspect index, then tier.</summary>
    public static int Order(AspectAmount a, AspectAmount b) =>
        a.Aspect.Index != b.Aspect.Index ? a.Aspect.Index.CompareTo(b.Aspect.Index) : a.Tier.CompareTo(b.Tier);
}
