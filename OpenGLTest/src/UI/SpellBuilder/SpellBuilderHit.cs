namespace VoxelEngine.UI.SpellBuilder;

/// <summary>
/// What a point on the spell workbench lands on: the kind, plus the shelf (an index into
/// <see cref="SpellBuilderCatalog.Shelves"/>) and tile of a rune, the kind (a <see cref="SpellSocketKind"/>
/// as <see cref="Column"/>) and index of a socket, or the index of a reagent tile, stage chip or slot button.
/// Unused fields are -1.
/// </summary>
public readonly record struct SpellBuilderHit(SpellBuilderHitKind Kind, int Column = -1, int Index = -1);
