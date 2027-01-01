using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Models;

namespace VoxelEngine.Content.Recipes;

/// <summary>One compiled one-step conversion: a quern recipe (crushable input and the crushed result), or a water
/// quench recipe (a hot forged part and the finished one, <c>recipes/quench</c>), or what a machine's own folder makes of
/// its input (a sawmill, an ore washer, a spring coiler, a cutter), or what a spinning wheel or a loom makes in
/// <see cref="Turns"/> turns. A machine-only crush may take a mix
/// (<see cref="Ingredients"/>: black powder from saltpeter, sulfur and charcoal).</summary>
public sealed class CrushRecipe
{
    public CrushRecipe(string name, ushort inputId, ushort resultId, int resultCount,
        IReadOnlyList<(ushort Id, int Count)>? byproducts = null, string? sfx = null,
        IReadOnlyList<(ushort Id, int Count)>? ingredients = null, bool machineOnly = false, int turns = 0,
        BlockModel? model = null)
    {
        Sfx = sfx;
        Name = name;
        InputId = inputId;
        ResultId = resultId;
        ResultCount = resultCount;
        Byproducts = byproducts ?? [];
        Ingredients = ingredients ?? [(inputId, 1)];
        MachineOnly = machineOnly;
        Turns = turns;
        Model = model;
    }

    /// <summary>Everything one unit takes, each with its count; the first is <see cref="InputId"/>. One entry of one for
    /// a plain recipe.</summary>
    public IReadOnlyList<(ushort Id, int Count)> Ingredients { get; }

    /// <summary>Whether only a powered crusher works it (never the quern or a hammer's blow).</summary>
    public bool MachineOnly { get; }

    /// <summary>How many whole turns of a spinning wheel or a loom one unit takes; 0 for every other recipe (a quern's
    /// turn crushes by a roll instead).</summary>
    public int Turns { get; }

    /// <summary>The model that shows this recipe's material on its spinning wheel or loom, or null for the station's own.</summary>
    internal BlockModel? Model { get; }

    /// <summary><see cref="Model"/> baked (<see cref="ContentRegistry.BakeModels"/>): only the parts that show a load
    /// (<see cref="ModelPart.ShowsLoad"/>) are drawn, in place of the station's parts of the same name.</summary>
    internal BakedModel? BakedModel { get; set; }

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
