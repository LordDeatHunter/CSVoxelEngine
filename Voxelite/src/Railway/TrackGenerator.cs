using System;
using System.Collections.Generic;

namespace VoxelEngine.Railway;

/// <summary>
/// The entry point for track that worldgen lays (underground railways, old mine lines): <see cref="Layout"/> is a pure,
/// deterministic, thread-safe function of a chunk column (and the world seed it reads itself) giving the spans that
/// start in that column, each with its look (<see cref="TrackLook.Old"/> for rusty track; a missing span is simply one
/// the layout leaves out). The authoritative world asks it once for each column that loads
/// (<see cref="TrackGeneration"/>) and lays what it gives into the same graph players build, so generated track is
/// broken, saved, ridden and streamed to clients exactly like laid track; a column it has asked is remembered in the save,
/// so a span broken there never comes back. The layout must carve its own room (the rules a player's span keeps are not
/// checked) and keep each span under the limits. Null, as now, lays nothing.
/// </summary>
public static class TrackGenerator
{
    /// <summary>The spans that start in chunk column (cx, cz); null for no generated track.</summary>
    public static Func<int, int, IReadOnlyList<GeneratedSpan>>? Layout { get; set; }
}
