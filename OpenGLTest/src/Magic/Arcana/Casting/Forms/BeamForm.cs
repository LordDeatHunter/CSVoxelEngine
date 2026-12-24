using VoxelEngine.Magic.Channels;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Light's form, held: one continuous beam from the staff's tip to where the caster aims. Every tick it is flown to
/// its end at once, by the bolt's stop rules, and what it ends on takes the tick's damage and the spell's traits. The
/// beam itself is the held channel's, drawn every frame by <see cref="ChannelBeams"/> on every side.
/// </summary>
internal sealed class BeamForm : ISpellForm
{
    private const float Glow = 0.85f;

    public string Id => "beam";

    public ChannelLook Channel(SpellReading reading) =>
        new(ChannelForm.Beam, SpellLook.ColorOf(reading), Glow, reading.Reach);

    public void Cast(FormCast cast)
    {
        var world = cast.World;
        var beam = new SpellProjectile(cast.Origin, cast.Direction, SpellConfig.ProjectileSpeed, cast.Reading.Reach);
        switch (beam.Resolve(world.Chunks, world.Mobs))
        {
            case SpellFlight.HitMob:
                world.Hit(cast, beam.HitMob!, cast.Damage, cast.Origin, cast.Direction);
                break;
            case SpellFlight.HitCell:
                world.Touch(cast, beam.ImpactCell);
                break;
        }
    }
}
