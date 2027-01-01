using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Items;

/// <summary>
/// A fishing rod (an item's <c>rod</c>): how fast a full wind-up throws the lure (<see cref="CastSpeed"/>, scaled by the
/// charge, <see cref="Simulation.Fishing.FishingCast"/>) and the line drawn from the rod's tip (<see cref="Tip"/>, in the
/// sprite space <see cref="Player.HeldItemPose.SpriteMatrix"/> places: the held model's highest point) to the hook,
/// <see cref="LineThickness"/> thick in sprite units and <see cref="LineColor"/>.
/// </summary>
public sealed record RodProfile(float CastSpeed, Vector3 Tip, float LineThickness, Rgba LineColor);
