namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Hunger's form: a maw that leaves the staff's tip, hunts for food along its way, grows with every mob or plant it
/// eats, and turns back on its caster if it found none (<see cref="MawBody"/>).
/// </summary>
internal sealed class MawForm : ISpellForm
{
    public string Id => "maw";

    public void Cast(FormCast cast) => cast.World.Launch(new MawBody(cast));
}
