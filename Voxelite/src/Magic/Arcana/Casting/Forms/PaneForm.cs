namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Mirror's form: a pane set up in front of the staff's tip, facing the aim, that returns arrows and enemy spells to
/// where they came from, cracking with each one until it breaks (<see cref="PaneBody"/>). A seeking pane walks forward.
/// </summary>
internal sealed class PaneForm : ISpellForm
{
    public string Id => "pane";

    public void Cast(FormCast cast) => cast.World.Launch(new PaneBody(cast));
}
