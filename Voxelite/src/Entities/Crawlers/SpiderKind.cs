namespace VoxelEngine.Entities.Crawlers;

/// <summary>Which <see cref="Spider"/> a spider is: the giant spider of every cave, the den's broodmother (a miniboss),
/// or the spiderling an egg sac hatches (small, quick, frail, many at once).</summary>
public enum SpiderKind
{
    Regular,
    Broodmother,
    Spiderling,
}
