namespace VoxelEngine.Content.Arcana;

/// <summary>
/// The family an aspect belongs to (an aspect file's <c>group</c>), which a staff's limits allow or refuse. A fused
/// aspect has none of its own: it is <see cref="Fusion"/>, and a staff allows it when it allows both its parents.
/// </summary>
public enum AspectGroup : byte
{
    /// <summary>Fire, frost, water, earth, air, growth: learned on the first day.</summary>
    Everyday,

    /// <summary>Storm, void, light, blood: learned from the realms, moments and deep caves.</summary>
    Force,

    /// <summary>Time, gravity, mirror, hunger.</summary>
    Oddity,

    /// <summary>Echo, metal, soul.</summary>
    Worldly,

    /// <summary>Two neighbors fused into one (steam, magma, ...): no group of its own.</summary>
    Fusion,
}
