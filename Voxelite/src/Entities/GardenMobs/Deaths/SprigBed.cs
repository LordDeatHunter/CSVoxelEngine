using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.GardenMobs.Deaths;

/// <summary>
/// Plants the fallen Antlered One: grass, ferns and flowers where the lying body looks up, flowers alone on its antlers,
/// never two on one spot. They open from the floor up behind the moss, and on the antlers as the light gathers there. The
/// roll comes from where the body lies, so every side plants the same ones. GL-free.
/// </summary>
internal static class SprigBed
{
    private const int Tries = 4000;
    // How level a face has to be to hold a plant
    private const float LeastUp = 0.45f;
    private const float AntlerSizeFactor = 0.8f;

    private static readonly string[] BodyPlants = ["grass", "grass", "grass", "fern", "buttercup", "cornflower", "poppy"];
    private static readonly string[] AntlerPlants = ["buttercup", "cornflower", "buttercup", "poppy"];

    /// <summary>The plants for a body lying at <paramref name="feet"/> with its parts at <paramref name="pose"/>, and the
    /// middle of the ones on its antlers.</summary>
    public static (List<Sprig> Sprigs, Vector3 Crown) Plant(RigSurface surface, ReadOnlySpan<Matrix4x4> pose, Vector3 feet)
    {
        var (x, _, z) = feet.BlockCell();
        var random = new Random((x * 73856093 ^ z * 19349663) & 0x7FFFFFFF);
        var sprigs = new List<Sprig>();
        var crown = Vector3.Zero;
        var (onBody, onAntlers) = (0, 0);
        for (var tries = 0; tries < Tries && (onBody < GardenDeathConfig.BodySprigs || onAntlers < GardenDeathConfig.AntlerSprigs); tries++)
        {
            if (!surface.TryPick(random, pose, out var point) || point.Normal.Y < LeastUp) continue;
            var antler = StagDecay.IsAntler(surface.Skeleton.Names[point.Part]);
            if (antler ? onAntlers >= GardenDeathConfig.AntlerSprigs : onBody >= GardenDeathConfig.BodySprigs) continue;
            if (sprigs.Exists(s => Vector3.Distance(s.Root, point.At) < GardenDeathConfig.SprigApartBlocks)) continue;

            var plants = antler ? AntlerPlants : BodyPlants;
            var size = MathUtils.Lerp(GardenDeathConfig.SprigMinSize, GardenDeathConfig.SprigMaxSize, random.NextSingle());
            sprigs.Add(new Sprig(ContentRegistry.RequireBlock(plants[random.Next(plants.Length)]).Id, point.At,
                random.NextSingle() * MathF.Tau, antler ? size * AntlerSizeFactor : size,
                OpensAt(antler, (point.At.Y - feet.Y) / GardenDeathConfig.StagBodyTopBlocks, random.NextSingle())));
            if (antler)
            {
                onAntlers++;
                crown += point.At;
            }
            else onBody++;
        }
        return (sprigs, onAntlers > 0 ? crown / onAntlers : feet);
    }

    // One on the body comes up a little behind the moss, which gets to it by its height
    private static float OpensAt(bool antler, float height, float roll) => antler
        ? MathUtils.Lerp(GardenDeathConfig.GatherFrom, GardenDeathConfig.GatherTo, 0.3f + 0.7f * roll)
        : MathUtils.Lerp(GardenDeathConfig.StagMossFrom + 0.6f, GardenDeathConfig.StagMossTo, 0.8f * MathUtils.Clamp01(height) + 0.2f * roll);
}
