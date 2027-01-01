using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// Something a form sends out that lives on after the cast: a boulder in flight, a bolt, later a spirit or a pane.
/// It is simulated on the authoritative side only (<see cref="CircleCaster.Update"/>) and shown everywhere as its
/// <see cref="SpellBodyView"/>, which a server sends the players near it, so a form's body needs no wire work of its
/// own: subclass it, move <see cref="Position"/> in <see cref="Update"/> and return false when it is over.
/// </summary>
internal abstract class SpellBody(FormCast cast, Vector3 position, Vector3 velocity, float radius)
{
    /// <summary>The cast it belongs to.</summary>
    public FormCast Cast { get; } = cast;

    /// <summary>Its id among the live bodies, given when it is launched.</summary>
    public int Id { get; internal set; }

    /// <summary>Its center.</summary>
    public Vector3 Position { get; protected set; } = position;

    /// <summary>Its velocity in blocks a second.</summary>
    public Vector3 Velocity { get; protected set; } = velocity;

    /// <summary>Its radius in blocks.</summary>
    public float Radius { get; protected set; } = radius;

    /// <summary>Seconds since it was launched.</summary>
    public float Age { get; private set; }

    /// <summary>The sprite it is drawn with; the cast's by default.</summary>
    public virtual byte Sprite => Cast.Sprite;

    /// <summary>Its sRGB color (its trail and the tint of its sprite); the cast's by default.</summary>
    public virtual Vector3 ColorSrgb => Cast.ColorSrgb;

    /// <summary>What it is drawn as; the spell's sprite by default.</summary>
    public virtual SpellBodyShape Shape => SpellBodyShape.Sprite;

    /// <summary>What its view sends as its velocity: the velocity by default; an anchored shape's own meaning (a
    /// pane's facing) otherwise (<see cref="Shapes.ISpellShape.Anchored"/>).</summary>
    protected virtual Vector3 ShownVelocity => Velocity;

    /// <summary>The longest it may live, in seconds, whatever its <see cref="Update"/> says; a body that lasts by
    /// design (a patch, a cloud, a spirit) asks for more.</summary>
    public virtual float MaxLifeSeconds => CircleCastConfig.BodyLifeSeconds;

    /// <summary>Simulates <paramref name="deltaTime"/> seconds; false once it is over.</summary>
    public abstract bool Update(float deltaTime);

    private bool _expired;

    /// <summary>What every side draws of it.</summary>
    public SpellBodyView View => new(Id, Sprite, Position, ShownVelocity, Radius, ColorSrgb, Shape);

    /// <summary>Ends the body at its next step without a landing: a caster's oldest, when a new one would pass
    /// the cap.</summary>
    internal void Expire() => _expired = true;

    /// <summary>Whether it was told to end.</summary>
    internal bool Expired => _expired;

    internal bool Step(float deltaTime)
    {
        Age += deltaTime;
        return !_expired && Age < MaxLifeSeconds && Update(deltaTime);
    }
}
