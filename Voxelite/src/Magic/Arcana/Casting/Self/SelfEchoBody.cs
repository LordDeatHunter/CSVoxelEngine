using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Self;

/// <summary>
/// The repeat trait on yourself: a faint mark of the spell's strip at the target that, after its delay, delivers the
/// self cast again (<see cref="SelfCast.AsEcho"/>, which does not repeat once more) and ends.
/// </summary>
internal sealed class SelfEchoBody(SelfCast echo, float delay) : SpellBody(echo.Form, echo.Eye, Vector3.Zero, 0.16f)
{
    public override bool Update(float deltaTime)
    {
        Position = echo.Eye - Vector3.UnitY * 0.4f;
        if (Age < delay) return true;
        SelfDelivery.Deliver(echo);
        return false;
    }
}
