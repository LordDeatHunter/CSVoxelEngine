using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Push: throws a mob away along the spell's path and a little upward, harder the stronger it is. A mob in
/// the middle of an attack keeps its feet, as it does under any blow.</summary>
internal sealed class PushTrait : ISpellTrait
{
    public string Id => "push";

    public void OnMob(in TraitHit hit)
    {
        if (hit.Mob.IsMidAttack) return;
        var flat = new Vector3(hit.Direction.X, 0f, hit.Direction.Z);
        var away = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.UnitX;
        hit.Mob.Shove(Vector3.Normalize(away + Vector3.UnitY * CircleCastConfig.PushLift),
            CircleCastConfig.PushShoveSpeed + CircleCastConfig.PushShovePerStrength * (hit.Strength - 1));
    }
}
