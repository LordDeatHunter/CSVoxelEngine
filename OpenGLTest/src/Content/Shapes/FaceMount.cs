using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Models;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// Turns a shape authored standing on a floor so it stands off any of the six block faces (<c>facing: "any"</c>, a wire
/// connector): the state byte's low three bits are the engine face index of the outward normal it stands along (north 0,
/// south 1, west 2, east 3, up 4, down 5), and what holds it is the cell on the other side. Every turn is a proper
/// rotation about the cell's middle, so quads keep their winding. GL-free and pure.
/// </summary>
public static class FaceMount
{
    /// <summary>The face index of a shape standing on a floor.</summary>
    public const int Up = 4;

    private const int Down = 5;

    /// <summary>Shapes a turned block has: one for each value of the state byte's low three bits.</summary>
    public const int Shapes = 8;

    /// <summary>The face a block with <paramref name="state"/> stands off; a value that names none stands on the floor.</summary>
    public static int FaceOf(byte state) => (state & 7) <= Down ? state & 7 : Up;

    /// <summary>The state of a block mounted on a face with outward normal <paramref name="normal"/>.</summary>
    public static byte StateFor(Vector3 normal) => (byte)ModelBaker.DominantFace(normal);

    /// <summary>The unit vector a block with <paramref name="state"/> stands along, away from its holder.</summary>
    public static Vector3 NormalOf(byte state) => Chunk.CubeFaces[FaceOf(state)].normal;

    /// <summary>A cell-local point (0..1) of the shape on the floor, turned to <paramref name="face"/>.</summary>
    public static Vector3 TurnPoint(Vector3 point, int face) =>
        TurnDirection(point - new Vector3(0.5f), face) + new Vector3(0.5f);

    /// <summary>A direction of the shape on the floor, turned to <paramref name="face"/>.</summary>
    public static Vector3 TurnDirection(Vector3 direction, int face) => face switch
    {
        Up => direction,
        Down => new Vector3(direction.X, -direction.Y, -direction.Z),
        // Laid over toward north, then round to the side
        _ => HorizontalFacing.RotateDirection(new Vector3(direction.X, direction.Z, -direction.Y), face),
    };

    /// <summary>The model turned to every state (<see cref="Shapes"/> of them).</summary>
    public static BakedModel[] TurnModels(BakedModel model) =>
        [.. Enumerable.Range(0, Shapes).Select(state => FaceOf((byte)state) is var face && face == Up
            ? model
            : HorizontalFacing.TurnModel(model, p => TurnPoint(p, face), v => TurnDirection(v, face)))];

    /// <summary>The boxes turned to every state, matching <see cref="TurnModels"/>.</summary>
    public static BlockHitbox[][] TurnBoxes(BlockHitbox[] boxes) =>
        [.. Enumerable.Range(0, Shapes).Select(state => Array.ConvertAll(boxes, box =>
        {
            var a = TurnPoint(box.Min, FaceOf((byte)state));
            var b = TurnPoint(box.Max, FaceOf((byte)state));
            return new BlockHitbox(Vector3.Min(a, b), Vector3.Max(a, b));
        }))];
}
