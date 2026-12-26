namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// Furnishes the hidden nooks, every one alike whether or not a puzzle asks for one (<see cref="HiddenWall"/>): crumbs
/// before the patch that closes it, a mushroom to see by and a small chest inside. Where a puzzle does ask, one of its
/// floor's is easier to see: its patch lies a block back in the wall, at the end of a small trodden clearing.
/// </summary>
internal static class GardenNookFurnisher
{
    // The clearing: how far it reaches from the wall, how far of that as wide as it gets, and the share of its cells in
    // the outermost row and column that stay turf
    private const int WayDepth = 4;
    private const int WideDepth = 2;
    private const float RaggedShare = 0.35f;

    private const ulong NookSalt = 0x474E46UL;

    /// <summary>What a nook has before any puzzle is furnished: its light, and before the patch a clear wall and a few
    /// crumbs that tell of it.</summary>
    internal static void Open(GardenSketch sketch, GardenNook nook)
    {
        var (lampU, lampV) = nook.Back.ColumnAt(-1, nook.Back.Span.From);
        sketch.Put(new GardenCell(lampU, nook.FloorY + 1, lampV), GardenPalette.HoneyMushroom);
        for (var k = 0; k < nook.PatchWidth; k++)
        {
            var (u, v) = nook.Wall.ColumnAt(-1, nook.PatchAt + k);
            sketch.Put(new GardenCell(u, nook.FloorY + 1, v), GardenPuzzleBlocks.Crumbs);
            sketch.Clear(new GardenCell(u, nook.FloorY + 2, v));
        }
    }

    /// <summary>The rest of it, once every puzzle of the floor stands and nothing of theirs can be covered: the chest, more
    /// crumbs swept out over the grass and, for a <paramref name="marked"/> one, the clearing and the hollow in the
    /// wall.</summary>
    internal static void Finish(GardenSketch sketch, GardenNook nook, bool marked)
    {
        var rng = new SplitMix64(SplitMix64.Mix(sketch.Site.Hash ^ SplitMix64.Mix(NookSalt + (ulong)nook.Index)));
        PutChest(sketch, nook);
        for (var k = 0; k < nook.PatchWidth; k++)
        {
            var (u, v) = nook.Wall.ColumnAt(-2 - rng.NextInt(2), nook.PatchAt + k);
            var cell = new GardenCell(u, nook.FloorY + 1, v);
            if (IsTurf(sketch, nook, u, v) && !sketch.IsTaken(cell)) sketch.Put(cell, GardenPuzzleBlocks.Crumbs);
        }
        if (!marked) return;
        Hollow(sketch, nook);
        TreadWay(sketch, nook, rng);
    }

    // The small chest against the back wall, facing whoever digs in
    private static void PutChest(GardenSketch sketch, GardenNook nook)
    {
        var (from, to) = nook.Back.Span;
        var (u, v) = nook.Back.ColumnAt(-1, (from + to) / 2);
        var (du, dv) = nook.Back.Inward;
        sketch.Put(new GardenCell(u, nook.FloorY + 1, v), GardenPalette.Chest, du, dv);
    }

    // The room's side of the patch is open, so the loose earth lies a block back
    private static void Hollow(GardenSketch sketch, GardenNook nook)
    {
        for (var k = 0; k < nook.PatchWidth; k++)
        {
            var (u, v) = nook.Wall.ColumnAt(0, nook.PatchAt + k);
            sketch.Put(new GardenCell(u, nook.FloorY, v), GardenPalette.Earth);
            for (var h = 1; h <= GardenNook.PatchRows; h++) sketch.Clear(new GardenCell(u, nook.FloorY + h, v));
        }
    }

    // Bare earth instead of turf, a column wider than the patch on either side near the wall and as wide as it farther out,
    // with a ragged edge; nothing grows on it, and whatever is furnished stays
    private static void TreadWay(GardenSketch sketch, GardenNook nook, SplitMix64 rng)
    {
        for (var depth = 1; depth <= WayDepth; depth++)
        {
            var beside = depth <= WideDepth ? 1 : 0;
            for (var k = -beside; k < nook.PatchWidth + beside; k++)
            {
                var isEdge = depth == WayDepth || k < 0 || k >= nook.PatchWidth;
                if (isEdge && rng.NextFloat() < RaggedShare) continue;
                var (u, v) = nook.Wall.ColumnAt(-depth, nook.PatchAt + k);
                var floor = new GardenCell(u, nook.FloorY, v);
                var stand = floor with { Y = nook.FloorY + 1 };
                if (!IsTurf(sketch, nook, u, v)) continue;
                if (sketch.BlockAt(stand) != BlockType.Air && sketch.BlockAt(stand) != GardenPuzzleBlocks.Crumbs) continue;
                sketch.Put(floor, GardenPalette.Earth);
                if (!sketch.IsTaken(stand)) sketch.Clear(stand);
            }
        }
    }

    // Whether the column is plain floor of the room before the nook, with none of the room's own pieces on it
    private static bool IsTurf(GardenSketch sketch, GardenNook nook, int u, int v) =>
        nook.Wall.Box.Holds(u, v) && !sketch.IsTaken(new GardenCell(u, nook.FloorY, v))
        && !GardenRoomPieces.TryCell(sketch.Site, sketch.Layout.Spaces[nook.Room], u, v, out _);
}
