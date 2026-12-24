using System.Numerics;

namespace VoxelEngine.Railway.Carts;

/// <summary>
/// What a cart's step asks of the world around the track (<see cref="CartMotion"/>): whether the blocks at a point are
/// loaded (a cart in unloaded chunks waits), the track drive beside a point, and whether a buffer stop ends the track at
/// a node. The world answers from its chunks and power networks (<c>RailWorld</c>); a test from plain fields.
/// </summary>
public interface ICartWorld
{
    /// <summary>Whether the chunk under <paramref name="point"/> is loaded.</summary>
    bool IsLoaded(Vector3 point);

    /// <summary>
    /// The track drive beside <paramref name="point"/>, for a cart whose span runs along <paramref name="along"/>: none,
    /// or a powered drive (<paramref name="push"/> the signed speed along <paramref name="along"/> it drives to; 0 when
    /// its facing gives no way and the cart's own way is taken) or an unpowered one, which brakes.
    /// </summary>
    CartDrive DriveAt(Vector3 point, Vector3 along);

    /// <summary>Whether a buffer stop stands at the track end <paramref name="end"/>.</summary>
    bool IsBufferAt(Vector3 end);
}
