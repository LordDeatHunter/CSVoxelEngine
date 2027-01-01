using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// Lays out a pyramid's dungeon from its site's hash, pure and deterministic. Over the ground stand
/// <see cref="PyramidConfig.UpperLevels"/> levels of a 3 x 3 grid of room cells (<see cref="PyramidConfig.GridPitch"/>
/// apart; the ground floor's middle cell is the long stair's solid core). A randomized Kruskal joins every cell into one
/// spanning tree, horizontal links first, so each pair of levels is joined by a single spiral stair, every cell climbing
/// to at most one; the first floor's middle room always holds the long stair down to the crypt, and the ground floor's
/// front middle room is the entry. So the main path (the tree path from the entry to that stair) always climbs, crosses
/// the first floor and comes back down. Side leaves are then pruned at random to <see cref="PyramidConfig.MaxUpperRooms"/>,
/// sparing the farthest top-floor room (the false burial chamber), and a few spare links make loops. Pruned cells beside
/// a side room are then grafted back as dead ends: the treasure niche behind its false wall and enough tombs. Last the
/// kinds are dealt: each trap once (on the main path first, each where its shape fits), tombs on the leaves. Under it all the crypt: the antechamber under the stair, the burial chamber behind it and the sealed treasury.
/// </summary>
internal static class PyramidLayoutBuilder
{
    private const int Grid = 3;
    private const int PerLevel = Grid * Grid;
    // The ground floor's middle cell: the long stair's core, never a room
    private const int Core = 4;
    // The entry: the ground floor's front middle cell
    private const int EntryNode = 1;
    // The first floor's middle cell: the long stair down to the crypt
    private const int DescentNode = PerLevel + 4;

    private static readonly PyramidRoomKind[] Traps =
    [
        PyramidRoomKind.DartHall, PyramidRoomKind.SpikeHall, PyramidRoomKind.SandTrap, PyramidRoomKind.BoulderRun,
        PyramidRoomKind.CrumbleFloor,
    ];

    internal static PyramidLayout Build(PyramidSite site)
    {
        var rng = new Rng(site.Hash ^ 0x5059524Dul);
        var levels = PyramidConfig.UpperLevels;
        var nodes = levels * PerLevel;
        var adjacency = new List<(int To, bool Vertical)>[nodes];
        for (var n = 0; n < nodes; n++) adjacency[n] = [];
        var vertical = new bool[nodes];

        SpanTree(nodes, levels, adjacency, vertical, ref rng);
        var parent = Bfs(adjacency, EntryNode, nodes, out var depth);
        var main = PathTo(parent, DescentNode);
        var onMain = new bool[nodes];
        foreach (var n in main) onMain[n] = true;

        var falseBurial = FarthestOnLevel(levels - 1, depth, adjacency);
        var kept = Prune(adjacency, onMain, falseBurial, nodes, ref rng);
        var loops = AddLoops(adjacency, kept, nodes, ref rng);
        var grafts = Graft(kept, onMain, nodes, ref rng);

        var kinds = DealKinds(adjacency, parent, onMain, kept, falseBurial, main, loops, grafts, nodes, ref rng);
        return Assemble(site, adjacency, parent, kinds, kept, main, loops, grafts, nodes);
    }

    // --- The grafts ---

    /// <summary>A pruned cell grafted back as a dead end off <see cref="Host"/>: the niche behind a false wall (the first
    /// graft, when any cell can take it) or a tomb.</summary>
    private readonly record struct GraftedRoom(int Node, int Host, PyramidRoomKind Kind);

    // The niche first, then tombs up to the quota, each a pruned cell beside a kept room on its level (a side room when one
    // offers, never the entry)
    private static List<GraftedRoom> Graft(bool[] kept, bool[] onMain, int nodes, ref Rng rng)
    {
        var grafts = new List<GraftedRoom>();
        var taken = new bool[nodes];
        for (var pass = 0; pass <= GraftedTombs; pass++)
        {
            var kind = pass == 0 ? PyramidRoomKind.TreasureNiche : PyramidRoomKind.Tomb;
            var options = new List<(int Node, int Host)>();
            for (var preferSide = 1; preferSide >= 0 && options.Count == 0; preferSide--)
            for (var n = 0; n < nodes; n++)
            {
                if (kept[n] || taken[n] || n == Core) continue;
                var (l, i, j) = Cell(n);
                foreach (var (di, dj) in Steps)
                {
                    var hi = i + di;
                    var hj = j + dj;
                    if (hi < 0 || hi >= Grid || hj < 0 || hj >= Grid) continue;
                    var host = Node(l, hi, hj);
                    if (!kept[host] || host == EntryNode || (preferSide == 1 && onMain[host])) continue;
                    options.Add((n, host));
                }
            }
            if (options.Count == 0) break;
            var (node, chosen) = options[(int)(rng.Next() % (ulong)options.Count)];
            taken[node] = true;
            grafts.Add(new GraftedRoom(node, chosen, kind));
        }
        return grafts;
    }

    // How many tombs are grafted on besides the niche
    private const int GraftedTombs = 2;

    private static readonly (int Di, int Dj)[] Steps = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    // --- The spanning tree ---

    private static void SpanTree(int nodes, int levels, List<(int To, bool Vertical)>[] adjacency, bool[] vertical,
        ref Rng rng)
    {
        var edges = new List<(int A, int B, bool Vertical, ulong Key)>();
        for (var l = 0; l < levels; l++)
        for (var i = 0; i < Grid; i++)
        for (var j = 0; j < Grid; j++)
        {
            var n = Node(l, i, j);
            if (n == Core) continue;
            if (i + 1 < Grid && Node(l, i + 1, j) != Core) edges.Add((n, Node(l, i + 1, j), false, rng.Next() >> 1));
            if (j + 1 < Grid && Node(l, i, j + 1) != Core) edges.Add((n, Node(l, i, j + 1), false, rng.Next() >> 1));
            // A climb: after every horizontal link (the top bit), so levels join through few stairs
            if (l + 1 < levels && n != EntryNode && n != DescentNode && Node(l + 1, i, j) != DescentNode)
                edges.Add((n, Node(l + 1, i, j), true, (rng.Next() >> 1) | 1ul << 63));
        }
        edges.Sort(static (x, y) => x.Key.CompareTo(y.Key));

        var root = new int[nodes];
        for (var n = 0; n < nodes; n++) root[n] = n;
        foreach (var (a, b, isVertical, _) in edges)
        {
            if (isVertical && (vertical[a] || vertical[b])) continue;
            var ra = Find(root, a);
            var rb = Find(root, b);
            if (ra == rb) continue;
            root[ra] = rb;
            adjacency[a].Add((b, isVertical));
            adjacency[b].Add((a, isVertical));
            if (!isVertical) continue;
            vertical[a] = true;
            vertical[b] = true;
        }
    }

    private static int Find(int[] root, int n)
    {
        while (root[n] != n)
        {
            root[n] = root[root[n]];
            n = root[n];
        }
        return n;
    }

    private static int[] Bfs(List<(int To, bool Vertical)>[] adjacency, int from, int nodes, out int[] depth)
    {
        var parent = new int[nodes];
        depth = new int[nodes];
        Array.Fill(parent, -2);
        Array.Fill(depth, -1);
        parent[from] = -1;
        depth[from] = 0;
        var queue = new Queue<int>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            var n = queue.Dequeue();
            foreach (var (to, _) in adjacency[n])
            {
                if (depth[to] >= 0) continue;
                depth[to] = depth[n] + 1;
                parent[to] = n;
                queue.Enqueue(to);
            }
        }
        return parent;
    }

    private static List<int> PathTo(int[] parent, int to)
    {
        var path = new List<int>();
        for (var n = to; n >= 0; n = parent[n]) path.Add(n);
        path.Reverse();
        return path;
    }

    // The node of the top level farthest from the entry by the tree: the false burial chamber's
    private static int FarthestOnLevel(int level, int[] depth, List<(int To, bool Vertical)>[] adjacency)
    {
        var best = -1;
        for (var n = level * PerLevel; n < (level + 1) * PerLevel; n++)
        {
            if (depth[n] < 0 || adjacency[n].Count == 0) continue;
            if (best < 0 || depth[n] > depth[best]) best = n;
        }
        return best;
    }

    // Side leaves fall at random until the rooms over the ground fit the budget; the main path and the false burial
    // chamber's branch stay
    private static bool[] Prune(List<(int To, bool Vertical)>[] adjacency, bool[] onMain, int protectedLeaf, int nodes,
        ref Rng rng)
    {
        var kept = new bool[nodes];
        var count = 0;
        for (var n = 0; n < nodes; n++)
        {
            kept[n] = n != Core && adjacency[n].Count > 0;
            if (kept[n]) count++;
        }
        var leaves = new List<int>();
        while (count > PyramidConfig.MaxUpperRooms)
        {
            leaves.Clear();
            for (var n = 0; n < nodes; n++)
                if (kept[n] && !onMain[n] && n != protectedLeaf && KeptDegree(adjacency, kept, n) == 1) leaves.Add(n);
            if (leaves.Count == 0) break;
            kept[leaves[(int)(rng.Next() % (ulong)leaves.Count)]] = false;
            count--;
        }
        return kept;
    }

    private static int KeptDegree(List<(int To, bool Vertical)>[] adjacency, bool[] kept, int n)
    {
        var degree = 0;
        foreach (var (to, _) in adjacency[n])
            if (kept[to]) degree++;
        return degree;
    }

    // A few spare horizontal links between kept rooms close loops round the tree (never into the entry)
    private static List<(int A, int B)> AddLoops(List<(int To, bool Vertical)>[] adjacency, bool[] kept, int nodes,
        ref Rng rng)
    {
        var candidates = new List<(int A, int B, ulong Key)>();
        for (var n = 0; n < nodes; n++)
        {
            if (!kept[n] || n == EntryNode) continue;
            var (l, i, j) = Cell(n);
            if (i + 1 < Grid && IsLoopCandidate(adjacency, kept, n, Node(l, i + 1, j)))
                candidates.Add((n, Node(l, i + 1, j), rng.Next()));
            if (j + 1 < Grid && IsLoopCandidate(adjacency, kept, n, Node(l, i, j + 1)))
                candidates.Add((n, Node(l, i, j + 1), rng.Next()));
        }
        candidates.Sort(static (x, y) => x.Key.CompareTo(y.Key));
        var loops = new List<(int A, int B)>();
        foreach (var (a, b, _) in candidates)
        {
            if (loops.Count >= PyramidConfig.ExtraLoops) break;
            loops.Add((a, b));
        }
        return loops;
    }

    // Whether a and b, neighbors on one level, may close a loop: b kept, neither the entry nor the core, not linked yet
    private static bool IsLoopCandidate(List<(int To, bool Vertical)>[] adjacency, bool[] kept, int a, int b)
    {
        if (!kept[b] || b == EntryNode || b == Core) return false;
        foreach (var (to, _) in adjacency[a])
            if (to == b) return false;
        return true;
    }

    // --- The kinds ---

    private static PyramidRoomKind[] DealKinds(List<(int To, bool Vertical)>[] adjacency, int[] parent, bool[] onMain,
        bool[] kept, int falseBurial, List<int> main, List<(int A, int B)> loops, List<GraftedRoom> grafts, int nodes,
        ref Rng rng)
    {
        var kinds = new PyramidRoomKind[nodes];
        var dealt = new bool[nodes];
        void Deal(int n, PyramidRoomKind kind)
        {
            kinds[n] = kind;
            dealt[n] = true;
        }

        Deal(EntryNode, PyramidRoomKind.Entry);
        Deal(DescentNode, PyramidRoomKind.StairHall);
        for (var n = 0; n < nodes; n++)
        {
            if (!kept[n]) continue;
            foreach (var (to, isVertical) in adjacency[n])
                if (isVertical && kept[to]) Deal(n, PyramidRoomKind.StairHall);
        }
        if (falseBurial >= 0 && kept[falseBurial] && !dealt[falseBurial]) Deal(falseBurial, PyramidRoomKind.FalseBurial);
        var tombs = 0;
        foreach (var graft in grafts)
        {
            Deal(graft.Node, graft.Kind);
            if (graft.Kind == PyramidRoomKind.Tomb) tombs++;
        }

        var traps = new List<PyramidRoomKind>(Traps);
        Shuffle(traps, ref rng);
        // The main path first, in walking order, then the side rooms
        var order = new List<int>(main);
        for (var n = 0; n < nodes; n++)
            if (kept[n] && !onMain[n]) order.Add(n);
        var fillers = new[] { PyramidRoomKind.PitGallery, PyramidRoomKind.CollapsedPassage, PyramidRoomKind.PillarHall };
        var filler = 0;
        foreach (var n in order)
        {
            if (dealt[n]) continue;
            var leaf = KeptDegree(adjacency, kept, n) == 1 && !IsLoopEnd(loops, n);
            if (leaf && !onMain[n] && tombs < MaxTombs)
            {
                Deal(n, PyramidRoomKind.Tomb);
                tombs++;
                continue;
            }
            var trap = traps.FindIndex(t => Fits(t, n, adjacency, parent, kept, loops));
            if (trap >= 0)
            {
                Deal(n, traps[trap]);
                traps.RemoveAt(trap);
                continue;
            }
            for (var tries = 0; tries < fillers.Length; tries++)
            {
                var kind = fillers[(filler + tries) % fillers.Length];
                if (!Fits(kind, n, adjacency, parent, kept, loops)) continue;
                filler = (filler + tries + 1) % fillers.Length;
                Deal(n, kind);
                break;
            }
            if (!dealt[n]) Deal(n, leaf ? PyramidRoomKind.Tomb : PyramidRoomKind.PillarHall);
        }
        return kinds;
    }

    // The most tombs a pyramid holds, grafted and dealt on leaves together
    private const int MaxTombs = 3;

    private static bool IsLoopEnd(List<(int A, int B)> loops, int n)
    {
        foreach (var (a, b) in loops)
            if (a == n || b == n) return true;
        return false;
    }

    // Whether a room of the kind can stand at node n: a pit only on the ground floor clear of the crypt under the back
    // row, the boulder only in a straight room (one way in and one out, facing)
    private static bool Fits(PyramidRoomKind kind, int n, List<(int To, bool Vertical)>[] adjacency, int[] parent,
        bool[] kept, List<(int A, int B)> loops)
    {
        var (l, i, _) = Cell(n);
        switch (kind)
        {
            case PyramidRoomKind.CrumbleFloor:
            case PyramidRoomKind.PitGallery:
                return l == 0 && i <= 1;
            case PyramidRoomKind.BoulderRun:
                var sides = 0;
                foreach (var (to, isVertical) in adjacency[n])
                {
                    if (!kept[to]) continue;
                    if (isVertical) return false;
                    sides |= SideBitToward(n, to);
                }
                foreach (var (a, b) in loops)
                {
                    if (a == n) sides |= SideBitToward(n, b);
                    if (b == n) sides |= SideBitToward(n, a);
                }
                return sides is 3 or 12;
            default:
                return true;
        }
    }

    private static int SideBitToward(int from, int to)
    {
        var (_, i0, j0) = Cell(from);
        var (_, i1, j1) = Cell(to);
        return PyramidRoom.SideBit(i1 - i0, j1 - j0);
    }

    private static void Shuffle(List<PyramidRoomKind> list, ref Rng rng)
    {
        for (var k = list.Count - 1; k > 0; k--)
        {
            var swap = (int)(rng.Next() % (ulong)(k + 1));
            (list[k], list[swap]) = (list[swap], list[k]);
        }
    }

    // --- The rooms ---

    private static PyramidLayout Assemble(PyramidSite site, List<(int To, bool Vertical)>[] adjacency, int[] parent,
        PyramidRoomKind[] kinds, bool[] kept, List<int> main, List<(int A, int B)> loops, List<GraftedRoom> grafts,
        int nodes)
    {
        var rooms = new List<PyramidRoom>();
        var links = new List<PyramidLink>();
        var index = new int[nodes];
        Array.Fill(index, -1);
        var hostOf = new int[nodes];
        Array.Fill(hostOf, -1);
        foreach (var graft in grafts) hostOf[graft.Node] = graft.Host;
        for (var n = 0; n < nodes; n++)
        {
            if (!kept[n] && hostOf[n] < 0) continue;
            var (l, i, j) = Cell(n);
            var axis = hostOf[n] >= 0 ? AxisToward(hostOf[n], n) : AxisOf(n, adjacency, parent, kept);
            var (halfLength, halfWidth, height) = SizeOf(kinds[n]);
            index[n] = rooms.Count;
            rooms.Add(new PyramidRoom(rooms.Count, kinds[n], l, i, j, (i - 1) * PyramidConfig.GridPitch,
                (j - 1) * PyramidConfig.GridPitch, halfLength, halfWidth, axis,
                site.BaseY + l * PyramidConfig.LevelSpacing, height));
        }

        for (var n = 0; n < nodes; n++)
        {
            if (!kept[n]) continue;
            foreach (var (to, isVertical) in adjacency[n])
            {
                if (to < n || !kept[to]) continue;
                links.Add(new PyramidLink(index[n], index[to], isVertical ? PyramidLinkKind.Stair : PyramidLinkKind.Door));
            }
        }
        foreach (var graft in grafts)
            links.Add(new PyramidLink(index[graft.Host], index[graft.Node],
                graft.Kind == PyramidRoomKind.TreasureNiche ? PyramidLinkKind.Hidden : PyramidLinkKind.Plugged));
        foreach (var (a, b) in loops) links.Add(new PyramidLink(index[a], index[b], PyramidLinkKind.Door));

        // The crypt
        var cryptFloor = site.BaseY - PyramidConfig.CryptDepth;
        var ante = new PyramidRoom(rooms.Count, PyramidRoomKind.Antechamber, -1, -1, -1, 0, 0, 5, 5, 0, cryptFloor, 7);
        rooms.Add(ante);
        var chamber = new PyramidRoom(rooms.Count, PyramidRoomKind.BurialChamber, -1, -1, -1, 19, 0, 10, 10, 0, cryptFloor, 9);
        rooms.Add(chamber);
        var treasury = new PyramidRoom(rooms.Count, PyramidRoomKind.Treasury, -1, -1, -1, 35, 0, 3, 3, 0, cryptFloor, 4);
        rooms.Add(treasury);
        links.Add(new PyramidLink(ante.Index, index[DescentNode], PyramidLinkKind.Stair));
        links.Add(new PyramidLink(ante.Index, chamber.Index, PyramidLinkKind.Door));
        links.Add(new PyramidLink(chamber.Index, treasury.Index, PyramidLinkKind.Sealed));

        foreach (var link in links)
        {
            if (link.Kind == PyramidLinkKind.Stair) continue;
            var a = rooms[link.A];
            var b = rooms[link.B];
            var du = Math.Sign(b.CenterU - a.CenterU);
            var dv = Math.Sign(b.CenterV - a.CenterV);
            a.DoorSides |= PyramidRoom.SideBit(du, dv);
            b.DoorSides |= PyramidRoom.SideBit(-du, -dv);
        }

        // The entrance tunnel opens into the entry hall's front wall
        rooms[index[EntryNode]].DoorSides |= PyramidRoom.SideBit(-1, 0);

        var path = new List<int>();
        foreach (var n in main)
        {
            path.Add(index[n]);
            rooms[index[n]].OnMainPath = true;
        }
        path.Add(ante.Index);
        path.Add(chamber.Index);
        ante.OnMainPath = true;
        chamber.OnMainPath = true;
        return new PyramidLayout(rooms, links, path);
    }

    // The way a body walks in: from its tree parent over a doorway; a room reached by a stair faces its first doorway
    private static int AxisOf(int n, List<(int To, bool Vertical)>[] adjacency, int[] parent, bool[] kept)
    {
        var from = parent[n];
        if (from >= 0 && Cell(from).Level == Cell(n).Level) return AxisToward(from, n);
        foreach (var (to, isVertical) in adjacency[n])
            if (!isVertical && kept[to] && parent[to] == n) return AxisToward(n, to);
        return 0;
    }

    private static int AxisToward(int from, int to)
    {
        var (_, i0, j0) = Cell(from);
        var (_, i1, j1) = Cell(to);
        return i1 > i0 ? 0 : i1 < i0 ? 1 : j1 > j0 ? 2 : 3;
    }

    // (half the length along the axis, half the width across, rows of air)
    private static (int HalfLength, int HalfWidth, int Height) SizeOf(PyramidRoomKind kind) => kind switch
    {
        PyramidRoomKind.Entry => (5, 5, 6),
        PyramidRoomKind.StairHall => (5, 5, 5),
        PyramidRoomKind.PillarHall => (5, 5, 6),
        PyramidRoomKind.Tomb => (5, 4, 5),
        PyramidRoomKind.CollapsedPassage => (6, 2, 5),
        PyramidRoomKind.PitGallery => (5, 5, 5),
        PyramidRoomKind.TreasureNiche => (2, 2, 3),
        PyramidRoomKind.FalseBurial => (5, 5, 6),
        PyramidRoomKind.DartHall => (6, 2, 5),
        PyramidRoomKind.SpikeHall => (5, 4, 5),
        PyramidRoomKind.SandTrap => (5, 5, 4),
        PyramidRoomKind.BoulderRun => (6, 1, 5),
        PyramidRoomKind.CrumbleFloor => (5, 3, 5),
        _ => (5, 5, 5),
    };

    private static int Node(int level, int i, int j) => level * PerLevel + i * Grid + j;

    private static (int Level, int I, int J) Cell(int n) => (n / PerLevel, n % PerLevel / Grid, n % Grid);

    // SplitMix64 as a stream
    private struct Rng(ulong state)
    {
        private ulong _state = state;

        public ulong Next()
        {
            _state += 0x9E3779B97F4A7C15ul;
            return SplitMix64.Mix(_state);
        }
    }
}
