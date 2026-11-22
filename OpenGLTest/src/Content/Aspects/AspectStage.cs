using System.Collections.Generic;
using VoxelEngine.Content.Spells;

namespace VoxelEngine.Content.Aspects;

/// <summary>One step of an aspect: what it teaches once enough of its items were studied.</summary>
/// <param name="Studies">How many different items of the aspect reach the stage.</param>
/// <param name="Teaches">The spell parts the stage teaches.</param>
public sealed record AspectStage(int Studies, IReadOnlyList<SpellPart> Teaches);
