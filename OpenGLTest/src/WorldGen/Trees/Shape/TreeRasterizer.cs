using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Trees.Features;

namespace VoxelEngine.WorldGen.Trees.Shape;

/// <summary>
/// Turns a grown <see cref="TreeGraph"/> into the cells it writes: wood with its
/// <see cref="WoodState"/> (thickness code from the displayed diameter, parent direction from
/// the graph, <see cref="WoodState.ParentRoot"/> on the root), the shells of a wide trunk, and
/// leaves from <see cref="LeafCluster"/> with their <see cref="LeafState"/> hydration. Pure and
/// stateless.
/// <para>
/// <b>Wide trunks.</b> A trunk-chain node (<see cref="TrunkChain"/>: the root, then straight up)
/// whose diameter gives a <see cref="BlockRadius"/> of at least 1 becomes a <b>core</b> (the graph
/// node itself, a full cube) plus <b>shell</b> cells around it at the same Y, laid out by the
/// species' <see cref="TrunkShape"/> (<see cref="InFootprint"/>). A shell is a full cube with the
/// <see cref="WoodState"/> shell bit set and its parent one step toward the core
/// (<see cref="ShellParentDir"/>), so a diagonal shell chains through an edge shell. Only the
/// trunk chain grows shells: every core sits at its own Y in one column, so two footprints never
/// overlap and the shells are a function of the node set, never of index order. A wide limb
/// elsewhere renders as a 16 px full cube.
/// </para>
/// <para>
/// <b>Output order</b> (load-bearing): <c>cells[0..graph.Count)</c> are the graph nodes in index
/// order (growth nodes, then feature nodes such as roots), then the shells, which end the wood at
/// <c>woodCount</c>, then the leaves, then the species' hanging vines, if it has any (every
/// consumer of the cells after <c>woodCount</c> writes them into air only, which suits both). A
/// species that never grows past 16 px emits no shell and
/// rasterizes exactly as before shells existed.
/// </para>
/// </summary>
public static class TreeRasterizer
{
    // Initialization order matters: MaxShellRadius is computed from the unclamped helper before
    // the offset tables (built in the static ctor) read it.

    /// <summary>The largest shell radius any species can reach: <see cref="BlockRadius"/> of the compiler's trunk cap.</summary>
    public static readonly int MaxShellRadius = RawBlockRadius(TreeSpeciesCompiler.MaxTrunkPx);

    // [shape][r] -> offsets, r = 1..MaxShellRadius (index 0 unused)
    private static readonly ShellOffset[][][] Tables;

    static TreeRasterizer()
    {
        var shapes = Enum.GetValues<TrunkShape>();
        var max = 0;
        foreach (var s in shapes)
            max = Math.Max(max, (int)s);
        Tables = new ShellOffset[max + 1][][];
        foreach (var s in shapes)
        {
            var perRadius = new ShellOffset[MaxShellRadius + 1][];
            perRadius[0] = Array.Empty<ShellOffset>();
            for (var r = 1; r <= MaxShellRadius; r++)
            {
                var list = new List<ShellOffset>();
                for (var dx = -r; dx <= r; dx++)
                for (var dz = -r; dz <= r; dz++)
                {
                    if ((dx == 0 && dz == 0) || !InFootprint(s, r, dx, dz))
                        continue;
                    list.Add(new ShellOffset(dx, dz, ShellParentDir(dx, dz)));
                }
                // Parent before child: a parent is one Manhattan step closer to the core
                list.Sort(static (a, b) =>
                {
                    var c = (Math.Abs(a.Dx) + Math.Abs(a.Dz)).CompareTo(Math.Abs(b.Dx) + Math.Abs(b.Dz));
                    if (c != 0) return c;
                    c = a.Dx.CompareTo(b.Dx);
                    return c != 0 ? c : a.Dz.CompareTo(b.Dz);
                });
                perRadius[r] = list.ToArray();
            }
            Tables[(int)s] = perRadius;
        }
    }

    /// <summary>
    /// Thickness code of a diameter: <c>ceil(px) - 1</c>, clamped to 0..<see cref="WoodState.FullCube"/>.
    /// Anything over 16 px is a full cube; a wider trunk-chain node becomes a core plus shells
    /// (<see cref="BlockRadius"/>). Monotone in <paramref name="px"/>.
    /// </summary>
    public static int ThicknessCode(float px) => Math.Clamp((int)MathF.Ceiling(px) - 1, 0, WoodState.FullCube);

    /// <summary>The wood state byte of a node (never a shell: shells are not graph nodes).</summary>
    public static byte WoodStateOf(in TreeGraph.Node n) =>
        WoodState.Encode(ThicknessCode(n.ThicknessPx), n.Parent < 0 ? WoodState.ParentRoot : n.ParentDir, false);

    // Unclamped radius: the (2R+1)-block footprint never exceeds the diameter, and nothing at or
    // under one block has shells.
    private static int RawBlockRadius(float d) =>
        d <= WoodState.PixelsPerBlock ? 0 : Math.Max(0, (int)MathF.Floor((d / WoodState.PixelsPerBlock - 1f) / 2f));

    /// <summary>
    /// The shell radius in blocks of a core of diameter <paramref name="d"/> px: the largest R
    /// whose (2R+1)-block footprint fits inside the diameter, clamped to <see cref="MaxShellRadius"/>.
    /// 0 means no shells. Monotone in <paramref name="d"/>.
    /// </summary>
    public static int BlockRadius(float d) => Math.Min(RawBlockRadius(d), MaxShellRadius);

    /// <summary>The smallest diameter in pixels whose <see cref="BlockRadius"/> is <paramref name="r"/>.</summary>
    public static float MinDiameterPx(int r) => (2 * r + 1) * WoodState.PixelsPerBlock;

    /// <summary>
    /// Whether the offset from a core lies in its footprint of radius <paramref name="r"/>: a
    /// Chebyshev square for <see cref="TrunkShape.Square"/>, the block-resolution circle
    /// <c>dx² + dz² &lt;= r² + r</c> for <see cref="TrunkShape.Circle"/>.
    /// </summary>
    public static bool InFootprint(TrunkShape s, int r, int dx, int dz) => s == TrunkShape.Square
        ? Math.Max(Math.Abs(dx), Math.Abs(dz)) <= r
        : dx * dx + dz * dz <= r * r + r;

    /// <summary>
    /// The parent direction of a shell at offset (<paramref name="dx"/>, <paramref name="dz"/>)
    /// from its core: one step along X toward the core when <c>|dx| &gt;= |dz|</c>, otherwise one
    /// step along Z. Not defined for the core itself.
    /// </summary>
    public static int ShellParentDir(int dx, int dz)
    {
        int sx = 0, sz = 0;
        if (Math.Abs(dx) >= Math.Abs(dz))
            sx = -Math.Sign(dx);
        else
            sz = -Math.Sign(dz);
        for (var dir = 0; dir < TreeDirections.Count; dir++)
        {
            if (TreeDirections.Dx[dir] == sx && TreeDirections.Dy[dir] == 0 && TreeDirections.Dz[dir] == sz)
                return dir;
        }
        throw new ArgumentException($"Offset ({dx}, {dz}) is the core itself and has no shell parent.");
    }

    /// <summary>
    /// Every footprint offset of radius <paramref name="r"/> except the core, sorted by Manhattan
    /// length, then dx, then dz, so a shell's parent always comes before it. Empty for r &lt;= 0.
    /// </summary>
    public static ReadOnlySpan<ShellOffset> ShellOffsets(TrunkShape s, int r)
    {
        if (r <= 0)
            return ReadOnlySpan<ShellOffset>.Empty;
        return Tables[(int)s][Math.Min(r, MaxShellRadius)];
    }

    /// <summary>
    /// The trunk chain into <paramref name="dst"/> (cleared first): the root, then the child one
    /// step up of each, while there is one. The only nodes that grow shells.
    /// </summary>
    public static void TrunkChain(TreeGraph graph, List<int> dst)
    {
        dst.Clear();
        if (graph.Count == 0)
            return;
        for (var node = TreeGraph.Root; node >= 0; node = graph.ChildIn(node, TreeDirections.Up))
            dst.Add(node);
    }

    /// <summary>Rasterizes the tree; see <see cref="Rasterize(TreeGraph, TreeSpecies, ITreeSpace, out int)"/>.</summary>
    public static List<TreeCell> Rasterize(TreeGraph graph, TreeSpecies species, ITreeSpace space)
        => Rasterize(graph, species, space, out _);

    /// <summary>
    /// Rasterizes the tree in a fixed order: every node in index order as wood (growth nodes
    /// first, then feature nodes such as roots, since features append after growth), then the
    /// shells of the wide trunk-chain nodes, then the leaves. <paramref name="woodCount"/> is the
    /// number of wood cells (nodes plus shells), where the leaves begin.
    /// <para>
    /// A shell is skipped when the graph holds its cell, when it was already emitted, when its
    /// parent cell is neither the core, an emitted shell nor a full-cube feature node at the
    /// core's Y (a buttress fin), or when the space does not <see cref="ITreeSpace.AcceptsShell"/>.
    /// </para>
    /// </summary>
    public static List<TreeCell> Rasterize(TreeGraph graph, TreeSpecies species, ITreeSpace space, out int woodCount)
    {
        var wide = graph.Count > 0 && RawBlockRadius(species.MaxPx) > 0;
        var engulfed = wide && species.SolidLimbs ? Engulfed(graph, species) : null;
        var output = new List<TreeCell>(graph.Count * 8);
        for (int i = 0; i < graph.Count; i++)
        {
            ref readonly var n = ref graph[i];
            var state = engulfed != null && engulfed.Contains(i)
                ? WoodState.Encode(WoodState.FullCube, n.ParentDir, false)
                : WoodStateOf(in n);
            output.Add(new TreeCell(n.X, n.Y, n.Z, species.WoodId, state));
        }

        // Stays null for a tree with no wide core, so thin species pay nothing and emit as before
        HashSet<long>? shellKeys = null;
        if (wide)
        {
            for (var node = TreeGraph.Root; node >= 0; node = graph.ChildIn(node, TreeDirections.Up))
            {
                ref readonly var core = ref graph[node];
                var r = BlockRadius(core.ThicknessPx);
                if (r <= 0)
                    continue;

                foreach (var o in ShellOffsets(species.TrunkShape, r))
                {
                    int x = core.X + o.Dx, y = core.Y, z = core.Z + o.Dz;
                    if (graph.Occupies(x, y, z))
                        continue;
                    var key = CellKey.Pack(x, y, z);
                    if (shellKeys != null && shellKeys.Contains(key))
                        continue;

                    int px = x + TreeDirections.Dx[o.ParentDir], pz = z + TreeDirections.Dz[o.ParentDir];
                    if (!ParentHolds(graph, shellKeys, engulfed, in core, px, y, pz))
                        continue;
                    if (!space.AcceptsShell(x, y, z))
                        continue;

                    output.Add(new TreeCell(x, y, z, species.WoodId,
                        WoodState.Encode(WoodState.FullCube, o.ParentDir, true)));
                    (shellKeys ??= new HashSet<long>()).Add(key);
                }
            }
        }

        woodCount = output.Count;
        LeafCluster.Collect(graph, species, space, output, shellKeys);
        if (HangsVines(graph, species))
            HangVines(graph, species, space, output, woodCount);
        if (species.HelixId != 0)
            WindHelix(graph, species, space, output);
        return output;
    }

    /// <summary>
    /// For a <see cref="TreeSpecies.SolidLimbs"/> species, the growth nodes off the trunk chain that a wide core's
    /// footprint swallows (a shoot or limb leaving the trunk at a core's height, inside the ring the trunk has since grown
    /// to): they rasterize as full cubes, part of the trunk's solid cross-section, and carry the shells beyond them, so the
    /// trunk shows no notch where a limb leaves it. Null when there are none.
    /// </summary>
    private static HashSet<int>? Engulfed(TreeGraph graph, TreeSpecies species)
    {
        HashSet<int>? engulfed = null;
        for (var node = TreeGraph.Root; node >= 0; node = graph.ChildIn(node, TreeDirections.Up))
        {
            ref readonly var core = ref graph[node];
            var r = BlockRadius(core.ThicknessPx);
            foreach (var o in ShellOffsets(species.TrunkShape, r))
            {
                var at = graph.NodeAt(core.X + o.Dx, core.Y, core.Z + o.Dz);
                if (at >= 0 && !graph[at].IsFeature) (engulfed ??= []).Add(at);
            }
        }
        return engulfed;
    }

    /// <summary>The narrowest ring the climbing spiral winds at, so a thin trunk's spiral still steps a block or more
    /// per height.</summary>
    public const int HelixMinRing = 3;

    /// <summary>
    /// Appends the species' climbing spiral after everything else: at every trunk-chain node from
    /// <see cref="TreeSpecies.LowestBranchHeight"/> up, the cells of the two rings just outside the trunk's footprint
    /// (never nearer the trunk's column than <see cref="HelixMinRing"/>) whose angle round the trunk lies in that
    /// height's slice, one turn every <see cref="TreeSpecies.HelixTurnHeight"/> heights. The slice is a function of the
    /// height alone, so the spiral never shifts as the tree grows; a widening trunk's shells take the old rings over and
    /// the spiral moves outward with it. A ramp a block or more long per height rise, climbable a jump at a time, written
    /// into free cells only.
    /// </summary>
    private static void WindHelix(TreeGraph graph, TreeSpecies species, ITreeSpace space, List<TreeCell> output)
    {
        var taken = new HashSet<long>(output.Count);
        foreach (var c in output)
            taken.Add(CellKey.Pack(c.X, c.Y, c.Z));

        var slice = MathF.Tau / species.HelixTurnHeight;
        for (var node = TreeGraph.Root; node >= 0; node = graph.ChildIn(node, TreeDirections.Up))
        {
            ref readonly var core = ref graph[node];
            var height = core.Y - graph.RootY;
            if (height < species.LowestBranchHeight)
                continue;
            var inner = Math.Max(BlockRadius(core.ThicknessPx) + 1, HelixMinRing);
            for (var ring = inner; ring <= inner + 1; ring++)
            for (var dx = -ring; dx <= ring; dx++)
            for (var dz = -ring; dz <= ring; dz++)
            {
                if (!InFootprint(species.TrunkShape, ring, dx, dz) || InFootprint(species.TrunkShape, ring - 1, dx, dz))
                    continue;
                if (HelixHeightOf(dx, dz, species.HelixTurnHeight) != height % species.HelixTurnHeight)
                    continue;
                int x = core.X + dx, z = core.Z + dz;
                var key = CellKey.Pack(x, core.Y, z);
                if (taken.Contains(key) || !space.IsFree(x, core.Y, z))
                    continue;
                taken.Add(key);
                output.Add(new TreeCell(x, core.Y, z, species.HelixId, 0));
            }
        }
    }

    /// <summary>Which height of a spiral turn (0..<paramref name="turnHeight"/> - 1) the column at offset (dx, dz) from the
    /// trunk belongs to: its angle round the trunk, counterclockwise from +X, cut into one slice per height.</summary>
    public static int HelixHeightOf(int dx, int dz, int turnHeight)
    {
        var angle = MathF.Atan2(dz, dx);
        if (angle < 0f) angle += MathF.Tau;
        return Math.Min(turnHeight - 1, (int)(angle / MathF.Tau * turnHeight));
    }

    private const int VineSalt = 0x56494E45; // VINE

    /// <summary>
    /// Appends the species' hanging vines after the leaves, on a tree whose <see cref="HangsVines"/> roll came up: under
    /// each leaf whose cell below is free (not the tree's own cell, and free in the space), that is a fruit leaf when
    /// <see cref="TreeSpecies.VineUnderFruit"/> and lies within <see cref="TreeSpecies.VineNearTrunk"/> of the trunk's
    /// top sideways, a position hash picks whether a vine hangs
    /// and how long it is, and the vine runs down through free cells until its length, an obstacle
    /// or the root's level stops it, so it stays inside <see cref="ReachOf"/>. A pure function of the
    /// cells, like the leaves; there is no world seed here, so a tree rooted at the same spot hangs
    /// the same vines in every world, as the cactus' arm runs do.
    /// </summary>
    private static void HangVines(TreeGraph graph, TreeSpecies species, ITreeSpace space, List<TreeCell> output,
        int woodCount)
    {
        var taken = new HashSet<long>(output.Count);
        foreach (var c in output)
            taken.Add(CellKey.Pack(c.X, c.Y, c.Z));

        var top = species.VineNearTrunk == int.MaxValue ? -1 : TopNode(graph);
        var leafEnd = output.Count;
        for (var i = woodCount; i < leafEnd; i++)
        {
            var leaf = output[i];
            if (taken.Contains(CellKey.Pack(leaf.X, leaf.Y - 1, leaf.Z)))
                continue;
            if (species.VineUnderFruit && leaf.Block != species.FruitLeavesId)
                continue;
            if (top >= 0 && Math.Max(Math.Abs(leaf.X - graph[top].X), Math.Abs(leaf.Z - graph[top].Z))
                > species.VineNearTrunk)
                continue;
            var h = SplitMix64.Hash(leaf.X, leaf.Z, leaf.Y ^ VineSalt);
            if (SplitMix64.Unit(h, 0) >= species.VineChance)
                continue;

            var length = 1 + (int)(SplitMix64.Unit(h, 1) * species.VineMaxLength);
            for (var y = leaf.Y - 1; y > leaf.Y - 1 - length && y > graph.RootY; y--)
            {
                var key = CellKey.Pack(leaf.X, y, leaf.Z);
                if (graph.Occupies(leaf.X, y, leaf.Z) || taken.Contains(key) || !space.IsFree(leaf.X, y, leaf.Z))
                    break;
                taken.Add(key);
                output.Add(new TreeCell(leaf.X, y, leaf.Z, species.VineId, 0));
            }
        }
    }

    private const int VineTreeSalt = 0x54524545; // TREE

    /// <summary>The species' one roll per tree for its vines (<see cref="TreeSpecies.VineTreeChance"/>): a hash of the
    /// root cell, so a tree hangs vines, or none, wherever it is grown or generated at that spot.</summary>
    public static bool HangsVines(TreeGraph graph, TreeSpecies species)
    {
        if (species.VineId == 0 || graph.Count == 0)
            return false;
        if (species.VineTreeChance >= 1f)
            return true;
        ref readonly var root = ref graph[TreeGraph.Root];
        return SplitMix64.Unit(SplitMix64.Hash(root.X, root.Z, root.Y ^ VineTreeSalt), 0) < species.VineTreeChance;
    }

    // The highest growth node (the lowest index among equals): the top of the trunk the crown sits on, for
    // TreeSpecies.VineNearTrunk
    private static int TopNode(TreeGraph graph)
    {
        var top = TreeGraph.Root;
        for (var i = 0; i < graph.Count; i++)
            if (!graph[i].IsFeature && graph[i].Y > graph[top].Y)
                top = i;
        return top;
    }

    // Whether a shell's parent cell carries it: the core, an emitted shell, an engulfed node, or a
    // full-cube feature node at the core's Y (a buttress fin standing where an on-axis shell would).
    private static bool ParentHolds(TreeGraph graph, HashSet<long>? shellKeys, HashSet<int>? engulfed,
        in TreeGraph.Node core, int px, int py, int pz)
    {
        if (px == core.X && pz == core.Z)
            return true;
        if (shellKeys != null && shellKeys.Contains(CellKey.Pack(px, py, pz)))
            return true;
        var at = graph.NodeAt(px, py, pz);
        if (at < 0)
            return false;
        if (engulfed != null && engulfed.Contains(at))
            return true;
        ref readonly var p = ref graph[at];
        return p.IsFeature && p.Y == core.Y && ThicknessCode(p.ThicknessPx) == WoodState.FullCube;
    }

    /// <summary>
    /// The box every rasterized cell of the species stays inside, relative to the root:
    /// horizontally the growth logic's <see cref="Logics.IGrowthLogic.MaxSpread"/> (by default the signal
    /// energy left once a signal reaches <c>lowestBranchHeight</c>: no growth node is further than that
    /// from the root column, since the grower closes every side of the trunk below that height and no
    /// logic reopens a side the grower closed) plus
    /// the larger of the leaf radius and the trunk's <see cref="BlockRadius"/> (shells stand
    /// around the trunk chain only, which never leaves the root column); upward the signal
    /// energy plus the leaf radius; downward the larger of the leaf radius and the roots
    /// feature's depth; a buttress species also covers its fins, which run at most
    /// <see cref="WorldGenerationConfig.TreeButtressMaxReach"/> past the trunk's widest footprint
    /// along the ground, and a root-flare species its flares, one block beside the root. Relies on the grower never descending below the root (<c>TreeGrower.MaskBlocked</c>, <see cref="Logics.IGrowthLogic.MayDescend"/>);
    /// phase 3 reads it for the chunk-border margin.
    /// </summary>
    public static (int Horizontal, int Up, int Down) ReachOf(TreeSpecies species)
    {
        int leaf = species.HasLeaves ? species.LeafRadius : 0;
        int roots = 0;
        bool buttress = false;
        bool propRoots = false;
        bool flares = false;
        for (int i = 0; i < species.Features.Count; i++)
        {
            if (species.Features[i].Feature.Name == "roots")
                roots = Math.Max(roots, species.Features[i].Depth);
            else if (species.Features[i].Feature.Name == "buttress")
                buttress = true;
            else if (species.Features[i].Feature.Name == RootFlaresFeature.FeatureName)
                flares = true;
            else if (species.Features[i].Feature.Name == "prop_roots")
            {
                // A prop root leaves the trunk at least one over the root and drops at most its depth
                propRoots = true;
                roots = Math.Max(roots, species.Features[i].Depth - 1);
            }
        }
        int up = species.SignalEnergy + (species.HasLeaves ? species.LeafReach : 0);
        int spread = species.Logic.MaxSpread(species);
        int horizontal = spread + Math.Max(leaf, BlockRadius(species.MaxPx));
        // The climbing spiral's outer ring
        if (species.HelixId != 0)
            horizontal = Math.Max(horizontal, Math.Max(BlockRadius(species.MaxPx) + 1, HelixMinRing) + 1);
        if (buttress)
            horizontal = Math.Max(horizontal, BlockRadius(species.MaxPx) + WorldGenerationConfig.TreeButtressMaxReach);
        if (flares)
            horizontal = Math.Max(horizontal, BlockRadius(species.MaxPx) + 1);
        if (propRoots)
            horizontal = Math.Max(horizontal, BlockRadius(species.MaxPx) + WorldGenerationConfig.TreePropRootMaxReach);
        return (horizontal, up, Math.Max(leaf, roots));
    }
}
