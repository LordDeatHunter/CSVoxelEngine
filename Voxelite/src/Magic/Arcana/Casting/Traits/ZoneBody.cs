using System;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Forms;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// A place a spell left its element in for a while: a patch on the ground (<c>linger</c>) or a hanging cloud
/// (<c>cloud</c>). Every <see cref="TraitEffectConfig.ZoneTickSeconds"/> each mob inside takes a share of the spell's
/// damage a second and its traits, as a delivery sent on (so a zone never leaves zones), and the cell under its
/// middle is touched, which is what makes burning ground burn and a frost patch freeze.
/// </summary>
internal sealed class ZoneBody(FormCast sent, Vector3 center, float radius, float seconds, bool flat)
    : SpellBody(sent, center, Vector3.Zero, radius)
{
    private float _untilTick;

    public override SpellBodyShape Shape => flat ? SpellBodyShape.Patch : SpellBodyShape.Cloud;

    public override float MaxLifeSeconds => seconds + 1f;

    public override bool Update(float deltaTime)
    {
        _untilTick -= deltaTime;
        if (_untilTick <= 0f)
        {
            _untilTick += TraitEffectConfig.ZoneTickSeconds;
            Tick();
        }
        return Age < seconds;
    }

    private void Tick()
    {
        var world = Cast.World;
        var damage = TraitDamage.PerSecond(Cast) * TraitEffectConfig.ZoneDamageShare * TraitEffectConfig.ZoneTickSeconds;
        for (var i = 0; i < world.Mobs.Count; i++)
        {
            var mob = world.Mobs[i];
            if (!FormTargets.IsTarget(mob)) continue;
            var to = mob.Position - Position;
            var reach = Radius + mob.BodyHalfExtent;
            // A patch reaches what stands on it; a cloud what is inside it
            var inside = flat
                ? to.X * to.X + to.Z * to.Z <= reach * reach && MathF.Abs(to.Y) <= mob.BodyHalfHeight + 1f
                : to.LengthSquared() <= reach * reach;
            if (inside) world.Hit(Cast, mob, damage, Position, Vector3.UnitY);
        }
        world.Touch(Cast, new Vector3(MathF.Floor(Position.X), MathF.Floor(Position.Y - (flat ? 0.5f : 1.5f)), MathF.Floor(Position.Z)));
    }
}
