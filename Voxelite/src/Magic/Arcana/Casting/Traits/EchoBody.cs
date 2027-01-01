using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// A repeat waiting to happen: a faint mark of the spell's strip at the spot it left from, which after its delay
/// delivers the echo (<paramref name="echo"/>, a <see cref="FormCast.Echo"/> copy of the delivery) through the spell's
/// form and its traits, and ends.
/// </summary>
internal sealed class EchoBody(FormCast echo, float delay) : SpellBody(echo, echo.Origin, Vector3.Zero, 0.16f)
{
    public override bool Update(float deltaTime)
    {
        if (Age < delay) return true;
        SpellForms.Of(Cast.Reading.Form.Form).Cast(Cast);
        Cast.Traits.Cast(Cast);
        return false;
    }
}
