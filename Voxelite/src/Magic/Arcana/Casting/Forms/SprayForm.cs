using System;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Forces;
using VoxelEngine.Magic.Channels;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Fire's form, held: a cone of the spell's element from the staff's tip, as long as the reading's reach and as wide
/// as its size makes it (<see cref="HalfAngle"/>). Every tick each mob inside the cone that nothing solid hides takes
/// the tick's damage and the spell's traits, and so does the cell the middle of the spray lands on. It is drawn as
/// a stream of puffs by <see cref="ChannelStreams"/> on every side. A seeking spray leans onto the nearest mob near its
/// aim, a phasing one reaches mobs behind blocks, and an echo of it (<see cref="FormCast.Echo"/>) shows as a line of
/// sparks along its middle, since the held stream that draws it has moved on.
/// </summary>
internal sealed class SprayForm : ISpellForm
{
    private const float Glow = 0.6f;

    public string Id => "spray";

    public System.Collections.Generic.IReadOnlyDictionary<string, string> Verbs => SpellForms.TurnsMissilesBack;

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

    /// <summary>The way a held form of <paramref name="cast"/> points this tick: its aim, leaned onto the nearest mob
    /// near it when it seeks.</summary>
    public static Vector3 Leaned(FormCast cast, float reach)
    {
        var seek = cast.Traits.Tuning.Seek;
        if (seek <= 0 || Seeking.Nearest(cast.World.Mobs, cast.Origin, reach, cast.Direction) is not { } prey) return cast.Direction;
        return Seeking.Turn(cast.Direction, prey.Position - cast.Origin, 0.35f * seek);
    }

    public void Cast(FormCast cast)
    {
        var world = cast.World;
        var reach = cast.Reading.Reach;
        var cos = MathF.Cos(HalfAngle(cast.Reading));
        var direction = Leaned(cast, reach);
        var phases = cast.Traits.Tuning.Phase > 0;
        var mobs = world.Mobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            var to = mob.Position - cast.Origin;
            var distance = to.Length();
            if (distance > reach + mob.BodyHalfExtent) continue;
            // A mob the tip is inside of is in the spray whichever way the staff points
            if (distance > mob.BodyHalfExtent && Vector3.Dot(to / distance, direction) < cos) continue;
            if (!phases && !world.ClearWay(cast.Origin, mob.Position)) continue;
            world.Hit(cast, mob, cast.Damage, cast.Origin, direction);
        }

        // The middle of the spray reacts with the first cell it reaches
        var axis = new SpellProjectile(cast.Origin, direction, SpellConfig.ProjectileSpeed, reach);
        var flight = axis.Resolve(world.Chunks, null);
        if (flight == SpellFlight.HitCell)
            world.Touch(cast, axis.ImpactCell);
        if (cast.Echo) world.Show(SpellFx.Line(cast.Origin, axis.Position, cast.ColorSrgb));
    }
}
