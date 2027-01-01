namespace VoxelEngine.Items;

/// <summary>
/// What a petrified item turns back into in restoring water (JSON <c>petrified</c>, <see cref="Item.Petrified"/>); exactly
/// one of the three is set.
/// </summary>
/// <param name="ItemId">The block or item it was, or 0.</param>
/// <param name="EntityName">The mob it was, a file under <c>assets/data/entities/</c>, or null.</param>
/// <param name="IsKey">Whether it was a Lost Garden's small key, which is no item: it only turns back in the water of a
/// waterfall room that is not solved yet, and solves it.</param>
public sealed record PetrifiedForm(ushort ItemId, string? EntityName, bool IsKey);
