namespace VoxelEngine.WorldGen.Shrines;

/// <summary>
/// How a shrine's carved stones are turned. A carved stone has masks on two sides and serpents on the other two, its stage
/// the way it is turned, and its mirrored twin has serpents looking the other way. So whichever way a shrine faces, masks
/// stand in the middle of a wall and the serpents beside them look in to it.
/// </summary>
internal static class ShrineCarvings
{
    /// <summary>A carved stone whose masks look along (<paramref name="faceX"/>, <paramref name="faceZ"/>) and against it.</summary>
    internal static void Mask(ShrineCanvas canvas, (int X, int Y, int Z) at, int faceX, int faceZ) =>
        canvas.Set(at, ShrinePalette.Carved, SerpentStage(faceZ, faceX));

    /// <summary>A carved stone whose serpent, on the side toward (<paramref name="faceX"/>, <paramref name="faceZ"/>), looks to
    /// (<paramref name="toX"/>, <paramref name="toZ"/>).</summary>
    internal static void Serpent(ShrineCanvas canvas, (int X, int Y, int Z) at, int faceX, int faceZ, int toX, int toZ)
    {
        // The plain stone's serpent looks to the left of somebody standing before it, who looks along (-faceX, -faceZ): a
        // block's side shows its tile mirrored (ModelBaker)
        var toLeft = faceZ * toX - faceX * toZ < 0;
        canvas.Set(at, toLeft ? ShrinePalette.Carved : ShrinePalette.CarvedMirrored, SerpentStage(faceX, faceZ));
    }

    /// <summary>One stone of a row along <paramref name="frame"/>'s u in a wall that looks along its v, or against it when
    /// <paramref name="back"/>: a mask in the middle, and beside it serpents that look to the middle.</summary>
    internal static void InRow(ShrineCanvas canvas, in ShrineFrame frame, int u, int h, int v, bool back = false)
    {
        var (faceX, faceZ) = back ? (-frame.DX, -frame.DZ) : (frame.DX, frame.DZ);
        var toMiddle = -System.Math.Sign(u);
        if (toMiddle == 0) Mask(canvas, frame.At(u, h, v), faceX, faceZ);
        else Serpent(canvas, frame.At(u, h, v), faceX, faceZ, -frame.DZ * toMiddle, frame.DX * toMiddle);
    }

    // The blocks' stages (blocks/shrine/shrine_stone_carved.json): 0 has the serpents to the east and west, 1 to the north and south
    private static byte SerpentStage(int faceX, int faceZ) => (byte)(faceX != 0 ? 0 : 1);
}
