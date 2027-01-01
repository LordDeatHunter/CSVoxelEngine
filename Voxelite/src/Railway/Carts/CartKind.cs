namespace VoxelEngine.Railway.Carts;

/// <summary>What a cart is: a plain minecart one player rides, or a chest cart that carries a chest's load.</summary>
public enum CartKind : byte
{
    Plain = 0,
    Chest = 1,
}
