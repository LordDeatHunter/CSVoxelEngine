using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Trees.Shape;

/// <summary>
/// The leaf rule, a pure function of a grown <see cref="TreeGraph"/> plus the obstacles of an
/// <see cref="ITreeSpace"/>: every <b>live tip</b> (a childless, non-feature node at or under the
/// species' <see cref="TreeSpecies.TipMaxPx"/>) carries a cluster of the species'
/// <see cref="TreeSpecies.LeafShape"/>, at the tree's <see cref="ClusterRadius(TreeSpecies, int)"/>, and a
/// <b>leader</b> (a live tip grown straight up) also the species' <see cref="TreeSpecies.LeafSpire"/> above it:
/// the radius grows from <see cref="TreeSpecies.LeafMinRadius"/> to
/// <see cref="TreeSpecies.LeafRadius"/> with the tree's <see cref="SupportPx"/> (its root
/// diameter), so a thin young trunk carries a small crown and every tip of one tree shares one
/// radius. The convention, stated once: a leaf's stored hydration is
/// <see cref="TreeSpecies.LeafHydration"/> minus the Manhattan <see cref="Distance"/> to the
/// nearest live tip whose cluster shape contains the cell; a leaf is emitted only while that is at
/// least 1, and 0 would decay. The radius changes shape membership only, never that number.
/// Phase 5's leaf decay (<c>TipHydration</c>) re-derives the same number on world cells through
/// <see cref="HydrationFromTip(TreeSpecies, int, bool, int, int, int)"/>, the one per-tip formula this
/// rule is built from.
/// </summary>
public static class LeafCluster
{
    /// <summary>Whether node <paramref name="i"/> is a live tip that grows a leaf cluster.</summary>
    public static bool IsLiveTip(TreeGraph graph, TreeSpecies species, int i)
    {
        ref readonly var n = ref graph[i];
        return !n.IsFeature && n.ChildCount == 0 && n.ThicknessPx <= species.TipMaxPx;
    }

    /// <summary>Whether node <paramref name="i"/> grew straight up from its parent: a leader, which carries the
    /// species' spire (the world side reads the same from the tip's stored parent offset).</summary>
    public static bool IsLeader(TreeGraph graph, int i) => graph[i].Parent >= 0 && graph[i].ParentDir == TreeDirections.Down;

    /// <summary>Whether the offset from a leader tip lies in its spire: the one-wide column of
    /// <see cref="TreeSpecies.LeafSpire"/> cells straight above it. Independent of the cluster radius.</summary>
    public static bool InSpire(TreeSpecies species, int dx, int dy, int dz) =>
        dx == 0 && dz == 0 && dy >= 1 && dy <= species.LeafSpire;

    /// <summary>Whether a tip's leaves hold the offset: its cluster shape at <paramref name="radius"/>, plus the spire
    /// when the tip is a <paramref name="leader"/>.</summary>
    public static bool InCluster(TreeSpecies species, int radius, bool leader, int dx, int dy, int dz) =>
        InShape(species.LeafShape, radius, dx, dy, dz) || (leader && InSpire(species, dx, dy, dz));

    /// <summary>
    /// The hydration metric of a shape: the Manhattan length of an offset, or for a <see cref="LeafClusterShape.Frond"/>
    /// the horizontal Chebyshev length (how far out along its frond the leaf lies, however low it droops).
    /// </summary>
    public static int Distance(LeafClusterShape shape, int dx, int dy, int dz) =>
        shape == LeafClusterShape.Frond ? Math.Max(Math.Abs(dx), Math.Abs(dz)) : Distance(dx, dy, dz);

    /// <summary>The Manhattan length of an offset: the hydration metric of every shape but the frond.</summary>
    public static int Distance(int dx, int dy, int dz) => Math.Abs(dx) + Math.Abs(dy) + Math.Abs(dz);

    /// <summary>
    /// The levels a frond holds at <paramref name="run"/> blocks out from the tip, relative to the tip: an arch that
    /// leaves the tip's level and the cap over it, rises a level, runs out level, then droops a level a block to a tip
    /// hanging two cells deep. One cell thick except at the hub and the hanging tip. Fixed per run, so a longer frond
    /// only adds cells and the shape stays nested in its radius; never lower than <c>1 - run</c>, so it stays inside
    /// the scan window of its radius.
    /// </summary>
    public static (int Low, int High) FrondProfile(int run) => run switch
    {
        <= 1 => (0, 1),
        2 => (1, 1),
        3 => (0, 0),
        4 => (-1, -1),
        5 => (-3, -2),
        _ => (-4, -3),
    };

    /// <summary>The diagonal fronds' length, in blocks along each axis, at a cluster radius: two thirds of it.</summary>
    public static int FrondDiagonalReach(int radius) => radius * 2 / 3;

    private static bool InFrond(int radius, int dx, int dy, int dz)
    {
        int ax = Math.Abs(dx), az = Math.Abs(dz);
        // The cap over the tip
        if (dy == 1 && ax + az <= 1) return true;
        int run;
        if (az == 0 && ax >= 1) run = ax;
        else if (ax == 0 && az >= 1) run = az;
        else if (ax == az && ax >= 1 && ax <= FrondDiagonalReach(radius))
            // A diagonal cell lies about one and a half blocks out per step: its droop follows that run
            run = (ax * 3 + 1) / 2;
        else return false;
        if (run > Math.Max(radius, 1)) return false;
        var (low, high) = FrondProfile(run);
        return dy >= low && dy <= high;
    }

    /// <summary>
    /// The tree's support in pixels: the root node's diameter quantized exactly as
    /// <see cref="TreeRasterizer"/> writes it, so it equals the <see cref="WoodState.DiameterPx"/>
    /// stored in the root cell (capped at one block, the most a wood state byte holds). That is
    /// what lets the world side re-derive the same number from the root cell alone.
    /// </summary>
    public static int SupportPx(TreeGraph graph) => TreeRasterizer.ThicknessCode(graph[TreeGraph.Root].ThicknessPx) + 1;

    /// <summary>
    /// The cluster radius every live tip of a tree with <paramref name="supportPx"/> of support
    /// wears: <see cref="TreeSpecies.LeafMinRadius"/> plus the share of the span up to
    /// <see cref="TreeSpecies.LeafRadius"/> that the support covers of
    /// <see cref="TreeSpecies.LeafFullRadiusPx"/>, in integer math, so it is non-decreasing in
    /// the support and reaches the full radius at <c>LeafFullRadiusPx</c>. 0 for a leafless species.
    /// </summary>
    public static int ClusterRadius(TreeSpecies species, int supportPx)
    {
        if (!species.HasLeaves)
            return 0;
        int span = species.LeafRadius - species.LeafMinRadius;
        int covered = Math.Clamp(supportPx, 0, species.LeafFullRadiusPx);
        return species.LeafMinRadius + span * covered / species.LeafFullRadiusPx;
    }

    /// <summary><see cref="ClusterRadius(TreeSpecies, int)"/> at the graph's <see cref="SupportPx"/>.</summary>
    public static int ClusterRadius(TreeSpecies species, TreeGraph graph)
        => species.HasLeaves ? ClusterRadius(species, SupportPx(graph)) : 0;

    /// <summary>
    /// Whether the offset from a tip lies inside its cluster. A blob is the ball of
    /// <paramref name="radius"/>; a cone hangs from the tip's level down over
    /// <paramref name="radius"/> levels, level <c>k</c> below the tip having horizontal radius
    /// <c>k + 1</c>, so it widens downward. A pad is a flat cap resting on the tip: the disc of
    /// horizontal radius <c>max(1, radius - 1)</c> at the tip's own level, the disc of
    /// <paramref name="radius"/> one level above, and nothing below the tip, so the limb under it
    /// stays bare. A fan adds the full disc of <paramref name="radius"/> one level below the tip,
    /// so the crown has some depth. A spray is a flat diamond of <paramref name="radius"/> at the tip's level and the
    /// diamond one smaller a level above, nothing below, so a spruce's tier stays one leaf thick and its leader ends
    /// in a single leaf. Every shape is nested in its radius: an offset inside
    /// the shape at radius <c>r'</c> is inside it at every <c>r &gt;= r'</c>, which is what keeps
    /// the decay manager's full-radius, best-first offset table exact at a smaller radius.
    /// </summary>
    public static bool InShape(LeafClusterShape shape, int radius, int dx, int dy, int dz)
    {
        if (shape == LeafClusterShape.Frond)
            return InFrond(radius, dx, dy, dz);
        if (shape is LeafClusterShape.Pad or LeafClusterShape.Fan)
        {
            int horizontal = dx * dx + dz * dz;
            if (dy == 0)
            {
                int m = Math.Max(1, radius - 1);
                return horizontal <= m * m;
            }
            if (dy == 1) return horizontal <= radius * radius;
            return shape == LeafClusterShape.Fan && dy == -1 && horizontal <= radius * radius;
        }
        if (shape == LeafClusterShape.Spray)
        {
            // The diamond shrinks one a level above, so it nests in its radius
            int reach = dy switch { 0 => radius, 1 => radius - 1, _ => -1 };
            return Math.Abs(dx) + Math.Abs(dz) <= reach;
        }
        if (shape == LeafClusterShape.Cone)
        {
            if (dy > 0 || dy <= -radius)
                return false;
            int r = 1 - dy;
            return dx * dx + dz * dz <= r * r;
        }
        return dx * dx + dy * dy + dz * dz <= radius * radius;
    }

    /// <summary>
    /// The hydration one live tip gives the cell at offset (<paramref name="dx"/>,
    /// <paramref name="dy"/>, <paramref name="dz"/>) from it in a cluster of
    /// <paramref name="radius"/>: <c>LeafHydration - Distance</c> while the tip's leaves hold the offset
    /// (<see cref="InCluster"/>), floored at 0, else 0. The one per-tip formula the graph rule here, reactive
    /// growth and the decay manager's world rule share; the radius and the leader flag only decide membership.
    /// At the species' full <see cref="TreeSpecies.LeafRadius"/> as a leader it is the largest cluster any tip of
    /// the species wears, which is what <c>TipHydration.TipOffsets</c> precomputes: because shapes are nested, a
    /// smaller or non-leader cluster is a subset of it with the same hydration on every shared offset.
    /// </summary>
    public static int HydrationFromTip(TreeSpecies species, int radius, bool leader, int dx, int dy, int dz)
        => InCluster(species, radius, leader, dx, dy, dz)
            ? Math.Max(0, species.LeafHydration - Distance(species.LeafShape, dx, dy, dz))
            : 0;

    /// <summary>
    /// The hydration the rule gives the cell: the maximum over live tips whose shape holds it of
    /// <c>LeafHydration - Distance</c>, or 0 when no tip's shape holds it (callers test
    /// <c>&gt;= 1</c>). Ignores obstacles: it is the value a leaf standing there carries. No allocation.
    /// </summary>
    public static int HydrationAt(TreeGraph graph, TreeSpecies species, int x, int y, int z)
    {
        if (!species.HasLeaves)
            return 0;

        int radius = ClusterRadius(species, graph);
        int best = 0;
        for (int i = 0; i < graph.Count; i++)
        {
            if (!IsLiveTip(graph, species, i))
                continue;
            ref readonly var t = ref graph[i];
            best = Math.Max(best, HydrationFromTip(species, radius, IsLeader(graph, i), x - t.X, y - t.Y, z - t.Z));
        }
        return best;
    }

    // One tree's leaves while Collect gathers them
    [ThreadStatic] private static Dictionary<long, int>? t_index;
    [ThreadStatic] private static List<(int X, int Y, int Z, int H)>? t_cells;
    // The leaves of a plain tip and of a leader, as offsets
    [ThreadStatic] private static List<(int X, int Y, int Z, int H)>? t_tip;
    [ThreadStatic] private static List<(int X, int Y, int Z, int H)>? t_leader;

    /// <summary>
    /// Appends the tree's leaf cells to <paramref name="output"/>: every cell inside a live
    /// tip's cluster with hydration at least 1 that the graph does not hold and the space leaves
    /// free, each once, carrying the largest hydration any tip gives it, which is exactly
    /// <see cref="HydrationAt"/> by construction. Tips are visited in index order and offsets in
    /// a fixed x, y, z order, and cells are emitted in first-visit order through a list, so the
    /// output depends only on the graph and never on dictionary order. A leafless species adds nothing.
    /// Cells in <paramref name="exclude"/> (the rasterizer's shells, packed by
    /// <see cref="CellKey.Pack"/>) are skipped like the graph's own cells.
    /// </summary>
    public static void Collect(TreeGraph graph, TreeSpecies species, ITreeSpace space, List<TreeCell> output,
        HashSet<long>? exclude = null)
    {
        if (!species.HasLeaves)
            return;

        // One radius for the whole tree; a smaller crown is also a smaller loop
        int radius = ClusterRadius(species, graph);
        // Cell -> position in the list; membership only, emission walks the list.
        var index = t_index ??= [];
        var cells = t_cells ??= [];
        index.Clear();
        cells.Clear();
        var tipOffsets = Offsets(species, radius, leader: false, t_tip ??= []);
        var leaderOffsets = Offsets(species, radius, leader: true, t_leader ??= []);

        for (int i = 0; i < graph.Count; i++)
        {
            if (!IsLiveTip(graph, species, i))
                continue;
            int tx = graph[i].X, ty = graph[i].Y, tz = graph[i].Z;
            foreach (var (dx, dy, dz, h) in IsLeader(graph, i) ? leaderOffsets : tipOffsets)
            {
                int x = tx + dx, y = ty + dy, z = tz + dz;
                long key = CellKey.Pack(x, y, z);
                // A cell another tip leafed already is known to be free
                if (index.TryGetValue(key, out int at))
                {
                    if (h > cells[at].H)
                        cells[at] = (x, y, z, h);
                    continue;
                }
                if (graph.Occupies(x, y, z) || !space.IsFree(x, y, z) || (exclude != null && exclude.Contains(key)))
                    continue;
                index[key] = cells.Count;
                cells.Add((x, y, z, h));
            }
        }

        for (int i = 0; i < cells.Count; i++)
        {
            var c = cells[i];
            var bare = species.FruitLeavesId != 0 && !index.ContainsKey(CellKey.Pack(c.X, c.Y - 1, c.Z))
                                                  && !graph.Occupies(c.X, c.Y - 1, c.Z);
            output.Add(new TreeCell(c.X, c.Y, c.Z, LeafBlockAt(species, c.X, c.Y, c.Z, c.H, bare),
                LeafState.Encode(Math.Min(c.H, LeafState.MaxHydration), false)));
        }
    }

    // Every offset a tip gives a hydration of at least 1, with it, in x, y, z order
    private static ReadOnlySpan<(int X, int Y, int Z, int H)> Offsets(TreeSpecies species, int radius, bool leader,
        List<(int X, int Y, int Z, int H)> into)
    {
        into.Clear();
        int top = Math.Max(radius, leader ? species.LeafSpire : 0);
        for (int dx = -radius; dx <= radius; dx++)
        for (int dy = -radius; dy <= top; dy++)
        for (int dz = -radius; dz <= radius; dz++)
        {
            int h = HydrationFromTip(species, radius, leader, dx, dy, dz);
            if (h >= 1)
                into.Add((dx, dy, dz, h));
        }
        return CollectionsMarshal.AsSpan(into);
    }

    private const int FruitSalt = 0x46525554; // FRUT

    /// <summary>
    /// Which of the species' leaf blocks a leaf cell is: its <see cref="TreeSpecies.FruitLeavesId"/> with a chance of
    /// <see cref="TreeSpecies.FruitLeafShare"/> weighted toward the crown's outside (a low hydration
    /// <paramref name="h"/>, far from every tip) and its underside (<paramref name="bareBelow"/>: no leaf or wood under
    /// it), where fruit shows, otherwise its plain leaves. A position hash with no seed, like the vines, so the same
    /// cell picks the same block whether worldgen, a sapling or the growth engine writes it.
    /// </summary>
    public static ushort LeafBlockAt(TreeSpecies species, int x, int y, int z, int h, bool bareBelow)
    {
        if (species.FruitLeavesId == 0)
            return species.LeavesId;
        var inner = species.LeafHydration <= 1 ? 0f : (h - 1f) / (species.LeafHydration - 1f);
        var weight = (1.5f - Math.Clamp(inner, 0f, 1f)) * (bareBelow ? 1.5f : 1f);
        var roll = SplitMix64.Unit(SplitMix64.Hash(x, z, y ^ FruitSalt), 0);
        return roll < species.FruitLeafShare * weight ? species.FruitLeavesId : species.LeavesId;
    }
}
