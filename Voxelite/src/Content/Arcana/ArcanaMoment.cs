using System.Collections.Generic;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// A moment the book can scan (<c>assets/data/arcana/moments.json</c>): an event or a place rather than a block, item or
/// mob (a lightning strike, the aurora, a waterfall, a boss kill), with the aspects it carries. The book session decides
/// when one is in view; scanning it records <see cref="ArcanaThings.Moment"/>.
/// </summary>
/// <param name="Id">The key in <c>moments.json</c>.</param>
/// <param name="Name">The name shown to the player.</param>
/// <param name="Description">When it can be scanned, in words (what the book session detects).</param>
/// <param name="Aspects">What it carries.</param>
public sealed record ArcanaMoment(string Id, string Name, string Description, IReadOnlyList<AspectAmount> Aspects);
