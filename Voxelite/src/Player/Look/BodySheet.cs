using System;
using System.Numerics;

namespace VoxelEngine.Player.Look;

/// <summary>
/// Where the texels of the body's skin lie on the body: the box of each part and the rectangle of each of its sides in the sheet, as
/// <c>tools/generate-player-body.py</c> lays them out (<c>BOXES</c>, <c>RECTS</c>). Every paint of a character is made in this
/// layout. What the modeled body adds (rounded joints, toes, a bust) borrows the texels of the side it stands on. GL-free.
/// </summary>
internal static class BodySheet
{
    internal const int Width = 224, Height = 176;

    /// <summary>A texel's place: the part, its middle on that part's box (blocks, model space) and the size of a texel along each
    /// axis there.</summary>
    internal readonly record struct Spot(string Part, Vector3 Point, Vector3 Texel);

    private const float Unit = 1f / 16f;
    private const float HeadHalf = 3.4f, LimbHalf = 1.6f;
    private const float HeadTop = 28.8f;
    // The front of the head: its side in texels and its first column; its first row is the sheet's
    private const int FaceTexels = 32, FaceLeft = 32;
    private const int LimbColumns = 12, LimbRows = 24;

    private static readonly Spot?[] Spots = Lay();

    /// <summary>The place of the texel in <paramref name="column"/> and <paramref name="row"/> of the sheet, null where it shows no
    /// part of the body.</summary>
    internal static Spot? At(int column, int row) =>
        column is < 0 or >= Width || row is < 0 or >= Height ? null : Spots[row * Width + column];

    /// <summary>The texel of the front of the head that lies behind <paramref name="point"/> (blocks, model space), null beside
    /// the head.</summary>
    internal static (int Column, int Row)? OnFace(Vector3 point)
    {
        var column = (int)MathF.Floor((point.X / Unit + HeadHalf) / (2f * HeadHalf) * FaceTexels);
        var row = (int)MathF.Floor((HeadTop - point.Y / Unit) / (2f * HeadHalf) * FaceTexels);
        return column is < 0 or >= FaceTexels || row is < 0 or >= FaceTexels ? null : (FaceLeft + column, row);
    }

    private static Spot?[] Lay()
    {
        var spots = new Spot?[Width * Height];
        LayBox(spots, "Head", new Vector3(-HeadHalf, HeadTop - 2f * HeadHalf, -HeadHalf), new Vector3(HeadHalf, HeadTop, HeadHalf), FaceTexels, FaceTexels,
            north: (FaceLeft, 0), south: (96, 0), west: (64, 0), east: (0, 0), top: (0, 32), bottom: (32, 32), sidesReversed: true);
        LayBox(spots, "Torso", new Vector3(-4f, 12f, -2f), new Vector3(4f, 22f, 2f), 16, 40,
            north: (16, 64), south: (64, 64), west: (48, 64), east: (0, 64), top: (64, 48), bottom: (96, 48));
        foreach (var (side, sign, arm, leg) in new[] { ("R", 1f, 48, 176), ("L", -1f, 0, 128) })
        {
            LayLimb(spots, "UpperArm" + side, sign * 5.6f, 21.2f, arm, 104);
            LayLimb(spots, "Forearm" + side, sign * 5.6f, 15.2f, arm, 140);
            LayLimb(spots, "Thigh" + side, sign * 1.6f, 12f, leg, 0);
            LayLimb(spots, "Shin" + side, sign * 1.6f, 6f, leg, 36);
        }
        return spots;
    }

    private static void LayLimb(Spot?[] spots, string part, float x, float top, int left, int row) =>
        LayBox(spots, part, new Vector3(x - LimbHalf, top - 6f, -LimbHalf), new Vector3(x + LimbHalf, top, LimbHalf), LimbColumns, LimbRows,
            north: (left + LimbColumns, row), south: (left + 3 * LimbColumns, row), west: (left + 2 * LimbColumns, row), east: (left, row),
            top: (left, row + LimbRows), bottom: (left + LimbColumns, row + LimbRows));

    // The front and back are as wide as the box is, the sides as it is deep. On the head the two sides are drawn the other way round
    private static void LayBox(Spot?[] spots, string part, Vector3 low, Vector3 high, int depth, int rows, (int X, int Y) north,
        (int X, int Y) south, (int X, int Y) west, (int X, int Y) east, (int X, int Y) top, (int X, int Y) bottom, bool sidesReversed = false)
    {
        var size = high - low;
        var width = (int)MathF.Round(depth * size.X / size.Z);
        var texel = new Vector3(size.X / width, size.Y / rows, size.Z / depth);
        LaySide(north, width, rows, (a, b) => new Vector3(a, 1f - b, 0f));
        LaySide(south, width, rows, (a, b) => new Vector3(1f - a, 1f - b, 1f));
        LaySide(west, depth, rows, (a, b) => new Vector3(0f, 1f - b, sidesReversed ? a : 1f - a));
        LaySide(east, depth, rows, (a, b) => new Vector3(1f, 1f - b, sidesReversed ? 1f - a : a));
        LaySide(top, width, depth, (a, b) => new Vector3(a, 1f, 1f - b));
        LaySide(bottom, width, depth, (a, b) => new Vector3(a, 0f, b));

        void LaySide((int X, int Y) at, int columns, int lines, Func<float, float, Vector3> on)
        {
            for (var line = 0; line < lines; line++)
                for (var column = 0; column < columns; column++)
                    spots[(at.Y + line) * Width + at.X + column] =
                        new Spot(part, (low + size * on((column + 0.5f) / columns, (line + 0.5f) / lines)) * Unit, texel * Unit);
        }
    }
}
