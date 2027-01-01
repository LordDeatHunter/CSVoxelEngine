using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>A smaller copy of a spell that split: a short bolt of its sprite that passes the mob it split off and
/// lands as any bolt does (<see cref="FormWorld.Land"/>, so a pull, a glow or a blind acts where it ends), with the
/// share of the damage its cast carries. One that split off a mob counts as having struck, so a devouring splinter
/// never turns on its caster.</summary>
internal sealed class SplinterBody : SpellBody
{
    private readonly SpellProjectile _flight;
    private readonly bool _offMob;

    public SplinterBody(FormCast sent, Mob? passes)
        : base(sent, sent.Origin, sent.Direction * SpellConfig.ProjectileSpeed, CircleCastConfig.PlainBoltRadius * 0.65f)
    {
        _flight = new SpellProjectile(sent.Origin, sent.Direction, SpellConfig.ProjectileSpeed,
            TraitEffectConfig.SplitRangeBlocks) { Ignore = passes };
        _offMob = passes != null;
    }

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
                world.Land(Cast, Position, 0.6f, struck: true);
                return false;
            case SpellFlight.HitCell:
                world.Touch(Cast, _flight.ImpactCell);
                world.Land(Cast, Position, 0.6f, _offMob);
                return false;
            default:
                world.Land(Cast, Position, 0.6f, _offMob);
                return false;
        }
    }
}
