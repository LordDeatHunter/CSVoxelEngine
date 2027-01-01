namespace VoxelEngine.Content.Stations;

/// <summary>
/// The arcana work a block is (its <c>arcanaWork</c> object, <see cref="BlockType.ArcanaWork"/>): an alembic or an orb
/// table, and its tier. An alembic of tier 1 releases every aspect as normal gas; greater gas needs an alembic of tier 2,
/// which is one more block JSON.
/// </summary>
/// <param name="Kind">What the block does.</param>
/// <param name="Tier">1 or 2.</param>
public sealed record ArcanaWorkProfile(ArcanaWorkKind Kind, int Tier)
{
    /// <summary>The work block <paramref name="id"/> belongs to: its own, or for an alembic's glass upper half its lower
    /// half's; null for anything else.</summary>
    public static ArcanaWorkProfile? Of(ushort id) => BlockType.ById[id] is not { } type ? null
        : type.ArcanaWork ?? (type.LowerHalfId != 0 ? BlockType.ById[type.LowerHalfId]?.ArcanaWork : null);
}
