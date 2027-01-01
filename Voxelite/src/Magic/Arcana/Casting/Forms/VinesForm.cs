using System.Collections.Generic;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Growth's form: vines that creep over the ground from the caster's feet toward where it aims
/// (<see cref="GroundRun"/>), branch to both sides, hurt and grab the mobs their fronts reach (the spell's traits:
/// growth's own root holds them) and wither away after a while. See <see cref="VineRunBody"/> and
/// <see cref="VineBody"/>.
/// </summary>
internal sealed class VinesForm : ISpellForm
{
    public string Id => "vines";

    public void Cast(FormCast cast)
    {
        var heading = GroundRun.HeadingOf(cast.Caster.Eye, cast.Target, cast.Direction);
        if (GroundRun.From(GroundRun.StartOf(cast.Caster.Eye, heading), heading, cast.World.Chunks) is not { } run)
        {
            cast.World.Impact(cast, cast.Origin + cast.Direction * 0.5f);
            return;
        }
        cast.World.Launch(new VineRunBody(cast, run, cast.Reading.Reach, branches: true, new HashSet<Mob>()));
    }
}
