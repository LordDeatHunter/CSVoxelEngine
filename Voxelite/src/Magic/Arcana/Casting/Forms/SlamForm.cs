namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Gravity's form: a ring laid on the ground at the aimed spot; the mobs in it float up, hang for a beat and are thrown
/// down (<see cref="SlamBody"/>). A mob carrying stuck metal near the aimed spot draws the ring to itself
/// (<see cref="StuckMetal"/>). The staff's tip shows the cast's burst; the ring forms where it was aimed.
/// </summary>
internal sealed class SlamForm : ISpellForm
{
    public string Id => "slam";

    public System.Collections.Generic.IReadOnlyDictionary<string, string> Verbs => SpellForms.TurnsMissilesBack;

    public void Cast(FormCast cast) => cast.World.Launch(new SlamBody(cast));
}
