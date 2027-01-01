namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Soul's form: a small spirit that flies out of the staff's tip, picks its own targets for the reading's duration and
/// comes back to its caster when its time is over (<see cref="SpiritBody"/>).
/// </summary>
internal sealed class SpiritForm : ISpellForm
{
    public string Id => "spirit";

    public System.Collections.Generic.IReadOnlyDictionary<string, string> Verbs => SpellForms.TurnsMissilesBack;

    public void Cast(FormCast cast) => cast.World.Launch(new SpiritBody(cast));
}
