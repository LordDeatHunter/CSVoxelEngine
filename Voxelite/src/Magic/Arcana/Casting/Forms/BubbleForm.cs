namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Time's form: a clear dome set down at the aimed spot (on the ground under it), in which mobs, arrows and enemy
/// spells crawl for the reading's duration while players are not slowed at all (<see cref="BubbleBody"/>). The staff's
/// tip shows the cast's burst; the dome itself grows where it was aimed.
/// </summary>
internal sealed class BubbleForm : ISpellForm
{
    public string Id => "bubble";

    public System.Collections.Generic.IReadOnlyDictionary<string, string> Verbs => SpellForms.TurnsMissilesBack;

    public void Cast(FormCast cast) => cast.World.Launch(new BubbleBody(cast));
}
