namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A bolt in flight: straight from where the cast left, by the flight and stop rules every spell bolt has
/// (<see cref="SpellProjectile"/>: a solid cell, the first non-air cell its center enters, a mob's body, or its
/// range). Where it lands it deals the cast's damage and applies its traits.
/// </summary>
internal sealed class BoltBody : SpellBody
{
    private readonly SpellProjectile _flight;

    public BoltBody(FormCast cast, float range)
        : base(cast, cast.Origin, cast.Direction * SpellConfig.ProjectileSpeed, CircleCastConfig.PlainBoltRadius) =>
        _flight = new SpellProjectile(cast.Origin, cast.Direction, SpellConfig.ProjectileSpeed, range);

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        var flight = _flight.Update(deltaTime, world.Chunks, world.Mobs);
        Position = _flight.Position;
        switch (flight)
        {
            case SpellFlight.Flying:
                return true;
            case SpellFlight.HitMob:
                world.Hit(Cast, _flight.HitMob!, Cast.Damage, _flight.Origin, _flight.Direction);
                world.Impact(Cast, Position);
                return false;
            case SpellFlight.HitCell:
                world.Touch(Cast, _flight.ImpactCell);
                world.Impact(Cast, Position);
                return false;
            default:
                return false;
        }
    }
}
