using System;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// The form of every heart whose own form has no class yet: a plain bolt in the spell's color that flies straight
/// from the staff's tip, hurts the first mob it meets for the reading's power and applies the spell's traits to the
/// mob or the cell it lands on. It is <see cref="SpellForms.Fallback"/>, not a form of any aspect.
/// </summary>
internal sealed class PlainBoltForm : ISpellForm
{
    /// <summary>The fallback's own id, which no aspect's heart names.</summary>
    public const string FormId = "plain";

    public string Id => FormId;

    public void Cast(FormCast cast) =>
        cast.World.Launch(new BoltBody(cast, MathF.Max(cast.Reading.Reach, CircleCastConfig.PlainBoltMinRange)));
}
