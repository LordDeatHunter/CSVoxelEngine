using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>A smaller copy of a spell that split: a short bolt of its sprite that passes the mob it split off and
/// lands as any bolt does, with the share of the damage its cast carries.</summary>
internal sealed class SplinterBody : SpellBody
{
    private readonly SpellProjectile _flight;

    public SplinterBody(FormCast sent, Mob? passes)
        : base(sent, sent.Origin, sent.Direction * SpellConfig.ProjectileSpeed, CircleCastConfig.PlainBoltRadius * 0.65f) =>
        _flight = new SpellProjectile(sent.Origin, sent.Direction, SpellConfig.ProjectileSpeed,
            TraitEffectConfig.SplitRangeBlocks) { Ignore = passes };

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
                world.Impact(Cast, Position, 0.6f);
                return false;
            case SpellFlight.HitCell:
                world.Touch(Cast, _flight.ImpactCell);
                world.Impact(Cast, Position, 0.6f);
                return false;
            default:
                return false;
        }
    }
}
