using System.Numerics;
using VoxelEngine.Railway.Carts;

namespace VoxelEngine.Railway;

/// <summary>
/// One span worldgen lays (<see cref="TrackGenerator.Layout"/>): from <see cref="Start"/>, leaving along
/// <see cref="StartYaw"/> (radians, <see cref="TrackHeading"/>) and <see cref="StartGrade"/> (rise per block run), to
/// <see cref="End"/>, arriving along <see cref="EndYaw"/> and <see cref="EndGrade"/>, with its <see cref="Look"/> and, when
/// <see cref="Cart"/> is set, a cart of that kind left standing halfway along it. Two
/// generated spans that share an end point (within a hundredth of a block) and lie along the same line there join at
/// one node. GL-free.
/// </summary>
public readonly record struct GeneratedSpan(
    Vector3 Start,
    float StartYaw,
    float StartGrade,
    Vector3 End,
    float EndYaw,
    float EndGrade,
    TrackLook Look = TrackLook.Old,
    CartKind? Cart = null);
