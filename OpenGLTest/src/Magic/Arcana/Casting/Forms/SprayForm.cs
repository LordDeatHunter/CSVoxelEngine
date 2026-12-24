using System;
using System.Numerics;
using VoxelEngine.Magic.Channels;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Fire's form, held: a cone of the spell's element from the staff's tip, as long as the reading's reach and as wide
/// as its size makes it (<see cref="HalfAngle"/>). Every tick each mob inside the cone that nothing solid hides takes
/// the tick's damage and the spell's traits, and so does the cell the middle of the spray lands on. It is drawn as
/// a stream of puffs by <see cref="ChannelStreams"/> on every side.
/// </summary>
internal sealed class SprayForm : ISpellForm
{
    private const float Glow = 0.6f;

    public string Id => "spray";

    public ChannelLook Channel(SpellReading reading) =>
        new(ChannelForm.Stream, SpellLook.ColorOf(reading), Glow, reading.Reach)
        {
            Spread = HalfAngle(reading),
            Sprite = SpellLook.SpriteOf(reading),
        };

    /// <summary>The cone's half angle in radians: wider with the reading's size, narrower with its reach.</summary>
    public static float HalfAngle(SpellReading reading) =>
        Math.Clamp(MathF.Atan2(reading.Size * CircleCastConfig.SprayWidthPerSize, MathF.Max(reading.Reach, 1f)),
            CircleCastConfig.SprayMinHalfAngle, CircleCastConfig.SprayMaxHalfAngle);

    public void Cast(FormCast cast)
    {
        var world = cast.World;
        var reach = cast.Reading.Reach;
        var cos = MathF.Cos(HalfAngle(cast.Reading));
        var mobs = world.Mobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            var to = mob.Position - cast.Origin;
            var distance = to.Length();
            if (distance > reach + mob.BodyHalfExtent) continue;
            // A mob the tip is inside of is in the spray whichever way the staff points
            if (distance > mob.BodyHalfExtent && Vector3.Dot(to / distance, cast.Direction) < cos) continue;
            if (!world.ClearWay(cast.Origin, mob.Position)) continue;
            world.Hit(cast, mob, cast.Damage, cast.Origin, cast.Direction);
        }

        // The middle of the spray reacts with the first cell it reaches
        var axis = new SpellProjectile(cast.Origin, cast.Direction, SpellConfig.ProjectileSpeed, reach);
        if (axis.Resolve(world.Chunks, null) == SpellFlight.HitCell)
            world.Touch(cast, axis.ImpactCell);
    }
}
