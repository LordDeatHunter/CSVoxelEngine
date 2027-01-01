using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>One body as its shape draws it.</summary>
/// <param name="View">What the authoritative side posted of it.</param>
/// <param name="Age">Seconds since this side first saw it: what a shape grows in by.</param>
/// <param name="Now">The world's clock, for what flickers or flows.</param>
/// <param name="Eye">Where the viewer's eye is: what a shape that would fill a close view thins out by.</param>
internal readonly record struct ShapeBody(SpellBodyView View, float Age, float Now, Vector3 Eye)
{
    /// <summary>What the neutral shape art is multiplied by: the spell's color at full brightness.</summary>
    public Vector3 Tint => ShapeStrips.Tint(View.ColorSrgb);

    /// <summary>What the spell's own strip is multiplied by (<see cref="SpellLook.TintOf"/>).</summary>
    public Vector3 StripTint => SpellLook.TintOf(View.Sprite, View.ColorSrgb);

    /// <summary>The unit heading the view's velocity carries; up for a body with none.</summary>
    public Vector3 Heading => View.Velocity.LengthSquared() > 1e-12f ? Vector3.Normalize(View.Velocity) : Vector3.UnitY;

    /// <summary>A number in 0..1 that is this body's own and never changes: what varies one spike from the next
    /// without a dice roll (<paramref name="salt"/> picks another one of the same body).</summary>
    public float Unit(int salt = 0)
    {
        var h = (uint)(View.Id * 374761393 + salt * 668265263);
        h = (h ^ (h >> 13)) * 1274126177;
        return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
    }
}
