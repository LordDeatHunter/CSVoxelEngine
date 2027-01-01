using VoxelEngine.Magic.Arcana.Casting.Forces;
using VoxelEngine.Magic.Channels;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Light's form, held: one continuous beam from the staff's tip to where the caster aims. Every tick it is flown to
/// its end at once, by the bolt's stop rules, and what it ends on takes the tick's damage and the spell's traits. The
/// beam itself is the held channel's, drawn every frame by <see cref="ChannelBeams"/> on every side. A seeking beam
/// leans onto the nearest mob near its aim; a phasing one passes through blocks to the first mob within its reach
/// (<see cref="PhaseRay"/>); an echo of it flashes its laser once (<see cref="FormCast.Echo"/>).
/// </summary>
internal sealed class BeamForm : ISpellForm
{
    private const float Glow = 0.85f;

    public string Id => "beam";

    public System.Collections.Generic.IReadOnlyDictionary<string, string> Verbs => SpellForms.TurnsMissilesBack;

    public ChannelLook Channel(SpellReading reading) =>
        new(ChannelForm.Beam, SpellLook.ColorOf(reading), Glow, reading.Reach);

    public void Cast(FormCast cast)
    {
        var world = cast.World;
        var direction = SprayForm.Leaned(cast, cast.Reading.Reach);
        if (cast.Traits.Tuning.Phase > 0)
        {
            var mob = PhaseRay.Walk(world, cast.Origin, direction, cast.Reading.Reach, out var end);
            if (mob != null) world.Hit(cast, mob, cast.Damage, cast.Origin, direction);
            if (cast.Echo) world.Show(SpellFx.Beam(cast.Origin, end, cast.ColorSrgb, Glow));
            return;
        }
        var beam = new SpellProjectile(cast.Origin, direction, SpellConfig.ProjectileSpeed, cast.Reading.Reach);
        switch (beam.Resolve(world.Chunks, world.Mobs))
        {
            case SpellFlight.HitMob:
                world.Hit(cast, beam.HitMob!, cast.Damage, cast.Origin, direction);
                break;
            case SpellFlight.HitCell:
                world.Touch(cast, beam.ImpactCell);
                break;
        }
        if (cast.Echo) world.Show(SpellFx.Beam(cast.Origin, beam.Position, cast.ColorSrgb, Glow));
    }
}
