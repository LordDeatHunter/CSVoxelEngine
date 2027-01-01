using System.Collections.Generic;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// The greater (tier 2) version of an aspect (an aspect file's <c>greater</c>): how many greater-carrying things must be
/// studied once the normal aspect is learned, and the one thing it adds that the normal one can't.
/// </summary>
/// <param name="Studies">Different things carrying the greater aspect to study; 0 for a fusion, which follows its parents.</param>
/// <param name="Adds">The traits a greater orb adds on top of its doubled ring traits.</param>
/// <param name="Text">What it adds, in words (<c>leaves burning ground</c>).</param>
public sealed record GreaterProfile(int Studies, IReadOnlyList<TraitAmount> Adds, string Text);
