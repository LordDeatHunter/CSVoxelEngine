using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Recipes;

/// <summary>One compiled one-step conversion: a quern recipe (crushable input and the crushed result), or a water
/// quench recipe (a hot forged part and the finished one, <c>recipes/quench</c>).</summary>
public sealed class CrushRecipe
{
    public CrushRecipe(string name, ushort inputId, ushort resultId, int resultCount,
        IReadOnlyList<(ushort Id, int Count)>? byproducts = null, string? sfx = null)
    {
        Sfx = sfx;
        Name = name;
        InputId = inputId;
        ResultId = resultId;
        ResultCount = resultCount;
        Byproducts = byproducts ?? [];
    }

    /// <summary>Further ids one crush throws out beside the result, each with its count; empty for most.</summary>
    public IReadOnlyList<(ushort Id, int Count)> Byproducts { get; }

    /// <summary>The sound group this conversion plays in place of its kind's own (a quench recipe's <c>sfx</c>), or
    /// null for the kind's.</summary>
    public string? Sfx { get; }

    /// <summary>Recipe file name, for error messages.</summary>
    public string Name { get; }

    /// <summary>Crushable id that goes into the quern, one unit at a time.</summary>
    public ushort InputId { get; }

    /// <summary>Crushed id a successful rotation throws out.</summary>
    public ushort ResultId { get; }

    /// <summary>How many of the result one crush makes.</summary>
    public int ResultCount { get; }

    /// <summary>Everything one crush throws out: the result first, then each byproduct, each with its count.</summary>
    public IEnumerable<(ushort Id, int Count)> Outputs => Byproducts.Prepend((ResultId, ResultCount));
}
