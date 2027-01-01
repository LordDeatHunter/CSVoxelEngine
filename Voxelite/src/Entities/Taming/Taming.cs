using System;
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

    /// <summary>A sneaking owner takes a saddle off (the rear one first), whatever is in hand.</summary>
    Unsaddle,

    /// <summary>A sneaking owner's click on a mount somebody sits on: refused, with a toast (no saddle comes off a ridden
    /// mount).</summary>
    RefuseRidden,

    /// <summary>An owner with an empty hand, crouched or not, tells an unsaddled animal to stay or to follow.</summary>
    ToggleStay,

    /// <summary>The player gets on a saddled mount (<see cref="Taming.SeatFor"/> names the seat).</summary>
    Mount,

    /// <summary>Its food is held out to a wild one that takes none until it has worn itself out
    /// (<see cref="TameSpec.OnlyWornOut"/>): refused, with a toast.</summary>
    RefuseFierce,

    /// <summary>Chests are put on a tamed mount that can carry them (<see cref="MountSpec.Chests"/>).</summary>
    Pack,

    /// <summary>The chests it carries are opened.</summary>
    OpenChests,

    /// <summary>A sneaking owner takes its empty chests off.</summary>
    Unpack,

    /// <summary>A sneaking owner's click on chests that still hold something: refused, with a toast.</summary>
    RefusePacked,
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
    /// when it is a saddle), <paramref name="sneaking"/> or not. A sneaking owner's click on a saddled mount takes a saddle
    /// off before anything else, whatever is in hand (refused while anybody sits on it). Otherwise its food feeds it while
    /// it is wild or hurt; a saddle goes only on a tamed mount of the player's that wears none; an owner gets
    /// on a saddled mount with a free seat (whatever else is in hand) or tells an unsaddled animal to stay or follow. A
    /// player in the owner's group (<paramref name="inGroup"/>) rides it as the owner does, and no more than that; anybody
    /// else may only take a free seat behind whoever steers it. The chests it carries come before all of that for a click
    /// aimed at them (<paramref name="atChests"/>): its owner and their group open them, and a sneaking owner takes them off
    /// once they are empty; a chest in hand is put on a tamed mount that can carry some and has none.
    /// </summary>
    public static MobUseKind Decide(Animal animal, ushort held, bool heldIsSaddle, bool sneaking, string key,
        bool inGroup = false, bool atChests = false)
    {
        if (animal.IsDying || animal.IsDead) return MobUseKind.None;
        var bond = animal.Bond;
        var type = animal.Type;
        if (atChests && bond is { CarriesChests: true })
        {
            if (!bond.IsOwnedBy(key) && (sneaking || !inGroup)) return MobUseKind.RefuseNotYours;
            if (!sneaking) return MobUseKind.OpenChests;
            return bond.ChestsLoaded ? MobUseKind.RefusePacked : MobUseKind.Unpack;
        }
        if (sneaking && bond is { Saddled: true } && type.Mount != null)
        {
            if (!bond.IsOwnedBy(key)) return MobUseKind.RefuseNotYours;
            return bond.Ridden ? MobUseKind.RefuseRidden : MobUseKind.Unsaddle;
        }
        if (type.Tame is { } tame && tame.Accepts(held))
        {
            if (bond == null && tame.OnlyWornOut && !animal.IsWornOut) return MobUseKind.RefuseFierce;
            return bond == null || animal.Health < animal.MaxHealth ? MobUseKind.Feed : MobUseKind.None;
        }

        if (held != 0 && type.Mount?.Chests?.Item == held && bond is not { CarriesChests: true })
        {
            if (bond == null) return MobUseKind.RefuseUntamed;
            return bond.IsOwnedBy(key) ? MobUseKind.Pack : MobUseKind.RefuseNotYours;
        }

        if (heldIsSaddle && type.Mount != null)
        {
            if (bond == null) return MobUseKind.RefuseUntamed;
            if (!bond.IsOwnedBy(key)) return MobUseKind.RefuseNotYours;
            if (!bond.Saddled) return MobUseKind.Saddle;
        }

        if (bond == null) return MobUseKind.None;
        var owner = bond.IsOwnedBy(key);
        if (type.Mount is { } spec && !sneaking && SeatFor(bond, spec, owner || inGroup) >= 0) return MobUseKind.Mount;
        // Every seat of a mount they may ride is taken
        if (inGroup && bond.Saddled) return MobUseKind.None;
        if (!owner) return held == 0 || bond.Saddled ? MobUseKind.RefuseNotYours : MobUseKind.None;
        if (bond.Saddled && type.Mount != null) return MobUseKind.None;
        return held == 0 ? MobUseKind.ToggleStay : MobUseKind.None;
    }

    /// <summary>
    /// The seat a player gets on <paramref name="bond"/>'s mount of <paramref name="spec"/> by, or -1 for none: only on a
    /// saddled mount, one rider a seat. A player who <paramref name="maySteer"/> (the owner and their group) takes the
    /// front (the steering seat) when it is free and the first free seat behind otherwise; anybody else only a free seat
    /// behind, and only while somebody sits in front, so no stranger ever steers it (no theft by a passenger left behind).
    /// </summary>
    public static int SeatFor(TameBond bond, MountSpec spec, bool maySteer)
    {
        if (!bond.Saddled) return -1;
        if (!bond.Driven) return maySteer ? 0 : -1;
        for (var seat = 1; seat < spec.SeatCount; seat++)
            if (!bond.IsTaken(seat))
                return seat;
        return -1;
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
