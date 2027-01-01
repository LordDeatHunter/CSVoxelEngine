namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Blood's form: a lance, fast, long and thin, that flies straight from the staff's tip for the reading's reach and
/// pierces every mob on its way (<see cref="LanceBody"/>). The life it draws back to the caster, and the thread that
/// shows it, are the <c>leech</c> trait's, which blood's heart always carries.
/// </summary>
internal sealed class LanceForm : ISpellForm
{
    public string Id => "lance";

    public void Cast(FormCast cast) => cast.World.Launch(new LanceBody(cast.Turned(FormSight.DirectionOf(cast))));
}
