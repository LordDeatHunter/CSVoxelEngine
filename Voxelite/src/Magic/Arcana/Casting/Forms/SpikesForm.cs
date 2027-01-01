using System;
using System.Collections.Generic;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Frost's form: a run of ice spikes that shoots over the ground from the caster's feet toward where it aims, as far
/// as the reading's reach, up and down steps and over water, ending at a wall or a wide gap
/// (<see cref="GroundRun"/>). Every spike pierces whatever stands where it rises, stands a moment and shatters; a mob
/// is pierced once by one run. See <see cref="SpikeRunBody"/> and <see cref="SpikeBody"/>.
/// </summary>
internal sealed class SpikesForm : ISpellForm
{
    public string Id => "spikes";

    public void Cast(FormCast cast)
    {
        var heading = GroundRun.HeadingOf(cast.Caster.Eye, cast.Target, cast.Direction);
        if (GroundRun.From(GroundRun.StartOf(cast.Caster.Eye, heading), heading, cast.World.Chunks) is not { } run)
        {
            // No ground to run over (cast in the air, or straight down): the frost bursts at the staff instead
            cast.World.Impact(cast, cast.Origin + cast.Direction * 0.5f);
            return;
        }
        cast.World.Launch(new SpikeRunBody(cast, run, cast.Reading.Reach, HeightOf(cast.Reading), new HashSet<Mob>()));
    }

    /// <summary>How tall the spikes of <paramref name="reading"/> stand, in blocks.</summary>
    public static float HeightOf(SpellReading reading) =>
        MathF.Max(0.6f, reading.Size * FormFlightConfig.SpikeHeightPerSize);
}
