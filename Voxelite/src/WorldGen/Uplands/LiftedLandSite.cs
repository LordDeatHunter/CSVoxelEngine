using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// One accepted lifted-land block (<see cref="LiftedLand"/>): its center, nominal radius and widest reach, the lift
/// of its block (and its tilt, slight or steep, blocks per radius along x and z), and its optional inner tier (share of
/// the outline, extra lift). <c>default</c> (<see cref="Exists"/> false) is a cell without one.
/// </summary>
internal readonly record struct LiftedLandSite(bool Exists, float X, float Z, float Radius, float Reach, float Rise,
    float TiltX, float TiltZ, float TierShare, float TierRise, LobedOutline Outline, LobedOutline TierOutline);
