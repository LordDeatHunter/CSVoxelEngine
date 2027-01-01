using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Earth's form: a boulder thrown from the staff's tip in an arc that comes down on what the caster aims at
/// (<see cref="Launch"/>), as far as the reading's reach. See <see cref="BoulderBody"/> for its flight and landing.
/// </summary>
internal sealed class BoulderForm : ISpellForm
{
    public string Id => "boulder";

    public void Cast(FormCast cast)
    {
        var gravity = CircleCastConfig.BoulderGravity * cast.Traits.Tuning.Gravity;
        var velocity = Launch(cast.Origin, cast.Target, cast.Direction, CircleCastConfig.BoulderSpeed, gravity);
        // Lift flips it upward as it leaves, before it falls
        velocity += Vector3.UnitY * (FieldTraitsConfig.LiftFlipSpeed * cast.Traits.Tuning.Lift);
        cast.World.Launch(new BoulderBody(cast, velocity, gravity));
    }

    /// <summary>
    /// The velocity that throws a body of <paramref name="speed"/> from <paramref name="origin"/> under
    /// <paramref name="gravity"/> so that it comes down on <paramref name="target"/>, by the flatter of the two arcs;
    /// a target too far for that speed is thrown at along <paramref name="direction"/> lifted to the longest arc.
    /// </summary>
    public static Vector3 Launch(Vector3 origin, Vector3 target, Vector3 direction, float speed, float gravity)
    {
        var delta = target - origin;
        var flat = new Vector3(delta.X, 0f, delta.Z);
        var distance = flat.Length();
        if (distance < 1e-3f) return direction * speed;
        var heading = flat / distance;
        var v2 = speed * speed;
        var under = v2 * v2 - gravity * (gravity * distance * distance + 2f * delta.Y * v2);
        // Out of range: the 45 degree throw, which goes furthest
        var tan = under < 0f ? 1f : (v2 - MathF.Sqrt(under)) / (gravity * distance);
        var angle = MathF.Atan(tan);
        return heading * (MathF.Cos(angle) * speed) + Vector3.UnitY * (MathF.Sin(angle) * speed);
    }
}
