namespace VoxelEngine.Railway.Carts;

/// <summary>One cart as the server sends it to its clients (<c>RailNetCodec</c>): its id and kind, the span it is on, how
/// far along it from the span's node A, its signed speed and its rider (a connected player's id, 0 for nobody).</summary>
public readonly record struct CartSnapshot(int Id, CartKind Kind, int SpanId, float Distance, float Speed, int Rider)
{
    public static CartSnapshot Of(Cart cart) => new(cart.Id, cart.Kind, cart.SpanId, cart.Distance, cart.Speed, cart.Rider);
}
