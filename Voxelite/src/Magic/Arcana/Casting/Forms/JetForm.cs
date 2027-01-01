using System;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Forces;
using VoxelEngine.Magic.Channels;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Water's form, held: a narrow hard stream from the staff's tip that bends a little under its own weight
/// (<see cref="JetArc"/>). Every tick the one mob it lands on takes the tick's damage and the spell's traits and is
/// pushed back along the stream, the cell it lands on is touched, and the drops lying near the stream are washed
/// along it. It is drawn as one unbroken ribbon by <see cref="ChannelJets"/> on every side, which is what sets it
/// apart from the spray's puffs. A seeking jet leans onto the nearest mob near its aim, and a phasing one goes on
/// through the block it hit to the first mob behind it within its reach (<see cref="PhaseRay"/>).
/// </summary>
internal sealed class JetForm : ISpellForm
{
    private const float Glow = 0.35f;

    public string Id => "jet";

    public System.Collections.Generic.IReadOnlyDictionary<string, string> Verbs => SpellForms.TurnsMissilesBack;

    public ChannelLook Channel(SpellReading reading) =>
        new(ChannelForm.Jet, SpellLook.ColorOf(reading), Glow, reading.Reach)
        {
            // A jet has no cone: its spread is its half width, which the drawing side needs
            Spread = JetArc.HalfWidthOf(reading.Size),
            Sprite = SpellLook.SpriteOf(reading),
        };

    public void Cast(FormCast cast)
    {
        cast = cast.Turned(FormSight.DirectionOf(cast));
        cast = cast.Turned(SprayForm.Leaned(cast, cast.Reading.Reach));
        var world = cast.World;
        Span<Vector3> points = stackalloc Vector3[JetArc.MaxPoints];
        var count = JetArc.Trace(cast.Origin, cast.Direction, cast.Reading.Reach, JetArc.HalfWidthOf(cast.Reading.Size),
            world.Chunks, world.Mobs, points, out var mob, out var cell);
        var end = points[count - 1];
        var along = count > 1 ? Vector3.Normalize(end - points[count - 2]) : cast.Direction;
        if (mob == null && cell != null && cast.Traits.Tuning.Phase > 0)
            mob = PhaseRay.Walk(world, end, along, MathF.Max(0f, cast.Reading.Reach - (count - 1) * FormFlightConfig.JetStepBlocks),
                out end);
        if (mob != null && world.Hit(cast, mob, cast.Damage, end - along, along))
            FormTargets.Shove(mob, FormTargets.Flat(along, cast.Direction),
                FormFlightConfig.JetShoveSpeed * cast.Traits.Tuning.Knockback);
        if (cell is { } landed) world.Touch(cast, landed);
        Wash(cast, points[..count]);
    }

    // Every drop near the stream is pushed along the stretch it lies by
    private static void Wash(FormCast cast, ReadOnlySpan<Vector3> points)
    {
        var drops = cast.World.Drops;
        var near = FormFlightConfig.JetWashBlocks * FormFlightConfig.JetWashBlocks;
        for (var d = 0; d < drops.Count; d++)
        for (var i = 1; i < points.Length; i++)
        {
            if (Vector3.DistanceSquared(drops[d].Position, points[i]) > near) continue;
            var along = FormTargets.Flat(points[i] - points[i - 1], cast.Direction);
            drops[d].Push(along * (FormFlightConfig.JetWashPush * cast.Seconds));
            break;
        }
    }
}
