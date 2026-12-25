using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// Which places of a floor the players are sure to reach before a puzzle is solved, whatever order they spend their keys
/// in. A place counts only when the way back from it to the hub passes nothing but open doorways, gates a fight opens and
/// gates of puzzles that were furnished before this one, whose own hints were placed by the same rule: so solving them in
/// that order always works. A key's lock never counts, since its key may be behind the puzzle itself.
/// </summary>
internal static class GardenReach
{
    /// <summary>Whether <paramref name="space"/> is in sure reach while the puzzle of <paramref name="room"/> is unsolved
    /// and those of <paramref name="earlier"/> can be. Never the room itself, nor a space of another floor.</summary>
    internal static bool IsBefore(GardenLayout layout, int space, int room, IReadOnlySet<int> earlier)
    {
        if (space == room) return false;
        var hub = layout.HubOf(layout.Spaces[room].Floor).Index;
        for (var at = space; at != hub;)
        {
            if (WayTo(layout, at) is not { } way) return false;
            var opens = way.Kind is GardenGateKind.Open or GardenGateKind.Fight
                        || (way.Kind == GardenGateKind.Puzzle && earlier.Contains(way.A));
            if (!opens) return false;
            at = way.A;
        }
        return true;
    }

    private static GardenLink? WayTo(GardenLayout layout, int space)
    {
        foreach (var link in layout.LinkArray)
            if (link.B == space) return link;
        return null;
    }
}
