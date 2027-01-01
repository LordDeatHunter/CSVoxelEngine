namespace VoxelEngine.Railway.Carts;

/// <summary>
/// A track drive's effect on a cart (<see cref="ICartWorld.DriveAt"/>): none; powered, a push up to
/// <see cref="Speed"/> blocks per second toward <see cref="Way"/> along the cart's span (+1 toward B, -1 toward A, 0 the
/// way the cart already rolls, which leaves a standing cart standing); or unpowered, a brake.
/// </summary>
public readonly record struct CartDrive(bool Present, bool Powered, float Speed, int Way)
{
    public static CartDrive None => default;
}
