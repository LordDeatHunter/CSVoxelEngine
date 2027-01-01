namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Void's form: a slow dark point that leaves the staff's tip, drifts to where the caster aims and holds there, drawing
/// in mobs, drops and arrows, then collapses with a hit (<see cref="SingularityBody"/>). Made heavy (earth in the
/// ring) it is a small black hole: wider, stronger, and it draws its own caster in too.
/// </summary>
internal sealed class SingularityForm : ISpellForm
{
    public string Id => "singularity";

    public System.Collections.Generic.IReadOnlyDictionary<string, string> Verbs => SpellForms.TurnsMissilesBack;

    public void Cast(FormCast cast) => cast.World.Launch(new SingularityBody(cast, IsBlackHole(cast)));

    /// <summary>Whether <paramref name="cast"/> makes a black hole: a singularity its traits made heavier than plain.</summary>
    public static bool IsBlackHole(FormCast cast) => cast.Traits.Tuning.Gravity > 1f;
}
