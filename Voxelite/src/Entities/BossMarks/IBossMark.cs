namespace VoxelEngine.Entities.BossMarks;

/// <summary>What a <see cref="MarkLedger{TMark}"/> needs of a boss's ground mark, whatever it announces: its number among
/// the boss's live marks and its clock.</summary>
public interface IBossMark<TSelf> where TSelf : struct, IBossMark<TSelf>
{
    /// <summary>Its number among its boss's marks, by which a mirror tells one from the next.</summary>
    int Id { get; }

    /// <summary>The seconds still to go.</summary>
    float Left { get; }

    /// <summary>The same mark under the number <paramref name="id"/>.</summary>
    TSelf Numbered(int id);

    /// <summary>The same mark <paramref name="seconds"/> later.</summary>
    TSelf After(float seconds);
}
