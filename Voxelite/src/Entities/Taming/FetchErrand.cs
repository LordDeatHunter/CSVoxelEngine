namespace VoxelEngine.Entities.Taming;

/// <summary>What a companion is fetching (<see cref="PetFetching"/>): the drop it is after, the one it carries, and how long
/// it goes on trying. Authoritative side only; not saved (a carried drop is saved as a loose one where the pet is).</summary>
public sealed class FetchErrand
{
    /// <summary>The drop it is on its way to, null for none.</summary>
    public ItemDrop? Target { get; private set; }

    /// <summary>The drop in its mouth, null for none.</summary>
    public ItemDrop? Carried { get; private set; }

    /// <summary>The drop it could not get to, which it leaves alone until <see cref="Rest"/> is over.</summary>
    public ItemDrop? GivenUp { get; private set; }

    /// <summary>Seconds left to reach <see cref="Target"/>.</summary>
    public float Patience { get; private set; }

    /// <summary>Seconds until it looks for the next drop.</summary>
    public float Rest { get; private set; }

    /// <summary>Counts its clocks down.</summary>
    public void Tick(float deltaTime)
    {
        Patience -= deltaTime;
        if (Rest <= 0f) return;
        Rest -= deltaTime;
        if (Rest <= 0f) GivenUp = null;
    }

    /// <summary>Sets it on <paramref name="drop"/>, or off its errand with null.</summary>
    public void GoFor(ItemDrop? drop)
    {
        Target = drop;
        Patience = CompanionConfig.FetchPatienceSeconds;
    }

    /// <summary>It cannot get there: it leaves that drop be for a while.</summary>
    public void GiveUp()
    {
        GivenUp = Target;
        Target = null;
        Rest = CompanionConfig.GiveUpSeconds;
    }

    /// <summary>It has its target in its mouth.</summary>
    public void TakeUp()
    {
        Carried = Target;
        Target = null;
    }

    /// <summary>Its mouth is empty again.</summary>
    public void Finish()
    {
        Carried = null;
        Rest = CompanionConfig.FetchRestSeconds;
    }
}
