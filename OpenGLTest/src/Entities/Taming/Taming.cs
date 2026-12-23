using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Entities.Taming;

/// <summary>What a right-click on an animal does (<see cref="Taming.Decide"/>).</summary>
public enum MobUseKind : byte
{
    /// <summary>Nothing: the click goes on down the ordinary right-click chain.</summary>
    None,

    /// <summary>One of its foods is fed to it (a try at taming it, or a mend for a tamed one that is hurt).</summary>
    Feed,

    /// <summary>A saddle is put on a tamed mount of the player's.</summary>
    Saddle,

    /// <summary>A saddle is offered to a mount nobody tamed: refused, with a toast.</summary>
    RefuseUntamed,

    /// <summary>Somebody else's tamed animal: refused, with a toast.</summary>
    RefuseNotYours,

    /// <summary>A sneaking owner with an empty hand takes the saddle off.</summary>
    Unsaddle,

    /// <summary>An owner with an empty hand tells an unsaddled animal to stay or to follow.</summary>
    ToggleStay,

    /// <summary>The owner gets on a saddled mount.</summary>
    Mount,
}

/// <summary>How one feeding went (<see cref="Taming.Feed"/>).</summary>
public enum FeedResult : byte
{
    /// <summary>It ate, and is still wild.</summary>
    Fed,

    /// <summary>It ate and is tamed now.</summary>
    Tamed,

    /// <summary>A tamed animal ate and mended.</summary>
    Mended,
}

/// <summary>
/// The taming rules, one place for the singleplayer click, the server's replay of a client's and the client's own
/// prediction of the refusals: what a right-click with <c>held</c> in hand does to an animal (<see cref="Decide"/>),
/// and what one feeding does (<see cref="Feed"/>). Which food tames which kind, and which kinds carry a rider, is the
/// entity files' (<see cref="EntityType.Tame"/>, <see cref="EntityType.Mount"/>); nothing here names a species.
/// GL-free; main thread only.
/// </summary>
public static class Taming
{
    /// <summary>
    /// What a right-click on <paramref name="animal"/> does for a player keyed <paramref name="key"/>
    /// (<see cref="TameBond.IsOwnedBy"/>) holding <paramref name="held"/> (0 empty-handed; <paramref name="heldIsSaddle"/>
    /// when it is a saddle), <paramref name="sneaking"/> or not. Its food feeds it while it is wild or hurt; a saddle
    /// goes only on a tamed mount of the player's; with an empty hand a sneaking owner unsaddles it, and otherwise an
    /// owner rides a saddled mount (whatever else is in hand) or tells an unsaddled animal to stay or follow.
    /// </summary>
    public static MobUseKind Decide(Animal animal, ushort held, bool heldIsSaddle, bool sneaking, string key)
    {
        if (animal.IsDying || animal.IsDead) return MobUseKind.None;
        var bond = animal.Bond;
        var type = animal.Type;
        if (type.Tame is { } tame && tame.Accepts(held))
            return bond == null || animal.Health < animal.MaxHealth ? MobUseKind.Feed : MobUseKind.None;

        if (heldIsSaddle)
        {
            if (type.Mount == null) return MobUseKind.None;
            if (bond == null) return MobUseKind.RefuseUntamed;
            if (!bond.IsOwnedBy(key)) return MobUseKind.RefuseNotYours;
            return bond.Saddled ? MobUseKind.None : MobUseKind.Saddle;
        }

        if (bond == null) return MobUseKind.None;
        if (!bond.IsOwnedBy(key)) return held == 0 || bond.Saddled ? MobUseKind.RefuseNotYours : MobUseKind.None;
        if (sneaking) return held == 0 && bond.Saddled ? MobUseKind.Unsaddle : MobUseKind.None;
        if (bond.Saddled && type.Mount != null) return bond.Ridden ? MobUseKind.None : MobUseKind.Mount;
        return held == 0 ? MobUseKind.ToggleStay : MobUseKind.None;
    }

    /// <summary>
    /// One feeding of <paramref name="animal"/> by the player keyed <paramref name="owner"/>, whose try rolled
    /// <paramref name="roll"/> (uniform in [0, 1)): a tamed animal mends by <see cref="TamingConfig.FeedMendHp"/>; a
    /// wild one is calmed for a while (<see cref="Animal.NoteFed"/>) and, when the roll falls under its kind's
    /// <see cref="TameSpec.Chance"/>, tamed to that player. The caller has checked the food (<see cref="Decide"/>).
    /// </summary>
    public static FeedResult Feed(Animal animal, float roll, string owner)
    {
        if (animal.IsTamed)
        {
            animal.Mend(TamingConfig.FeedMendHp);
            return FeedResult.Mended;
        }

        animal.NoteFed();
        if (animal.Type.Tame is not { } tame || roll >= tame.Chance) return FeedResult.Fed;
        animal.Tame(owner);
        return FeedResult.Tamed;
    }
}
