using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Magic.Arcana.Casting.Forms;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// The spell forms by id: every <see cref="ISpellForm"/> class in the game assembly (<see cref="CastDiscovery{T}"/>).
/// A heart whose form has no class yet casts the <see cref="PlainBoltForm"/> in its color, so no circle is a dud.
/// </summary>
internal static class SpellForms
{
    private static readonly Dictionary<string, ISpellForm> ById = Build();

    /// <summary>The form every heart without a class of its own falls back to.</summary>
    public static ISpellForm Fallback => ById[PlainBoltForm.FormId];

    /// <summary>The ids that have a class of their own (the fallback's excluded).</summary>
    public static IEnumerable<string> Ids => ById.Keys.Where(id => id != PlainBoltForm.FormId);

    /// <summary>Whether <paramref name="formId"/> has a class of its own.</summary>
    public static bool Has(string formId) => formId != PlainBoltForm.FormId && ById.ContainsKey(formId);

    /// <summary>No trait words of a form's own (<see cref="ISpellForm.Verbs"/>): every trait's verb fits it.</summary>
    public static readonly IReadOnlyDictionary<string, string> NoVerbs = new Dictionary<string, string>();

    /// <summary>The words of a form that does not travel, for which bounce turns arrows and enemy spells back rather
    /// than bouncing off walls (<see cref="ISpellForm.Verbs"/>).</summary>
    public static readonly IReadOnlyDictionary<string, string> TurnsMissilesBack =
        new Dictionary<string, string>(StringComparer.Ordinal) { ["bounce"] = "turns arrows and spells back" };

    /// <summary>The form that casts <paramref name="formId"/>: its own class, else the plain bolt.</summary>
    public static ISpellForm Of(string formId) => ById.GetValueOrDefault(formId) ?? Fallback;

    private static Dictionary<string, ISpellForm> Build()
    {
        var forms = new Dictionary<string, ISpellForm>(StringComparer.Ordinal);
        foreach (var form in CastDiscovery<ISpellForm>.Instances)
            if (!forms.TryAdd(form.Id, form))
                throw new InvalidOperationException(
                    $"Two spell forms claim the id '{form.Id}': {forms[form.Id].GetType().Name} and {form.GetType().Name}.");
        return forms;
    }
}
