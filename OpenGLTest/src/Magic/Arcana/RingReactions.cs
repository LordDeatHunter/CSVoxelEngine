using System.Collections.Generic;
using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// The ring's one reaction rule, in the sentence a player learns: <b>every orb next to its opposite is cancelled; of the
/// rest, two neighbors fuse unless either of them could also fuse with its other neighbor.</b> Only ring neighbors react
/// (0-1, 1-2, 2-3, 3-0); the heart never cancels or fuses, it carries. An orb torn between two fusions stays itself,
/// and so does the neighbor it would have fused with. The rule reads only who is next to whom, so a circle turned or
/// mirrored reacts the same way, turned or mirrored.
/// </summary>
public static class RingReactions
{
    /// <summary>
    /// The ring of <paramref name="circle"/> resolved: each place's state, the reactions in pair order, and what adds its
    /// traits (the active orbs by position, then each fusion's result at its weaker parent's tier).
    /// </summary>
    public static (PlaceState[] Places, List<RingReaction> Reactions, List<ArcanaOrb> Active) Resolve(SpellCircle circle,
        ArcanaCatalog catalog)
    {
        var n = ArcanaConfig.RingPlaces;
        var ring = circle.Ring;
        var places = new PlaceState[n];
        var reactions = new List<RingReaction>();
        for (var i = 0; i < n; i++)
            places[i] = ring[i] == null ? PlaceState.Empty : PlaceState.Active;

        // Opposites first: every orb with an opposite neighbor is cancelled, whatever else it touches
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            if (ring[i] is not { } a || ring[j] is not { } b || a.Aspect.Opposite != b.Aspect) continue;
            places[i] = places[j] = PlaceState.Cancelled;
            reactions.Add(new RingReaction(i, j, false, null, 0));
        }

        // Then fusions among the rest: a pair fuses only when neither orb has a second fusion on offer
        var offers = new int[n];
        var fusions = new ArcanaAspect?[n];
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            if (places[i] != PlaceState.Active || places[j] != PlaceState.Active) continue;
            if (catalog.FusionOf(ring[i]!.Value.Aspect, ring[j]!.Value.Aspect) is not { } fused) continue;
            fusions[i] = fused;
            offers[i]++;
            offers[j]++;
        }
        var results = new List<ArcanaOrb>();
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            if (fusions[i] is not { } fused || offers[i] != 1 || offers[j] != 1) continue;
            var tier = System.Math.Min(ring[i]!.Value.Tier, ring[j]!.Value.Tier);
            places[i] = places[j] = PlaceState.Fused;
            reactions.Add(new RingReaction(i, j, true, fused, tier));
            results.Add(new ArcanaOrb(fused, tier));
        }

        var active = new List<ArcanaOrb>();
        for (var i = 0; i < n; i++)
            if (places[i] == PlaceState.Active) active.Add(ring[i]!.Value);
        active.AddRange(results);
        return (places, reactions, active);
    }
}
