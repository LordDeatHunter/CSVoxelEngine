using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Interaction;

/// <summary>
/// GL-free player-combat rules shared by the punch loop and the tests: the reach and spread of
/// the forward punch cone and the damage one punch deals. A punch only connects with a target
/// inside a narrow cone ahead of the eye, so facing matters; block mining numbers live in
/// <see cref="Mining"/>. Which mobs a click reaches is one rule for every weapon, in singleplayer, in a client's
/// prediction and on the server: <see cref="GatherTargets"/>.
/// </summary>
public static class Combat
{
    /// <summary>How far ahead the punch connects, in blocks (eye to body center).</summary>
    public const float PunchReach = 6f;

    /// <summary>Half the punch cone's opening angle, in degrees.</summary>
    public const float PunchHalfAngleDegrees = 30f;

    /// <summary>Cosine of <see cref="PunchHalfAngleDegrees"/>: a target is in the cone when the
    /// view direction's dot with the unit direction to it is at least this.</summary>
    public static readonly float PunchMinDot = MathUtils.CosDeg(PunchHalfAngleDegrees);

    /// <summary>
    /// Whether a body at <paramref name="target"/> sits inside the forward punch cone from
    /// <paramref name="origin"/> facing <paramref name="direction"/>: within
    /// <see cref="PunchReach"/> and within <see cref="PunchHalfAngleDegrees"/> of the aim.
    /// Reports the eye-to-body distance so the caller can pick the nearest target.
    /// </summary>
    public static bool InPunchCone(Vector3 origin, Vector3 direction, Vector3 target, out float distance,
        float reach = PunchReach)
    {
        var to = target - origin;
        distance = to.Length();
        if (distance < 1e-4f || distance > reach) return false;
        return Vector3.Dot(direction, to / distance) >= PunchMinDot;
    }

    /// <summary>
    /// Fills <paramref name="targets"/> with the mobs a left click from <paramref name="origin"/> along the crosshair's
    /// <paramref name="direction"/> strikes, nearest first: the punch, a slice, a sword's or a scythe's swing alike. A mob
    /// is reached when its aim point (<see cref="Mob.AimPointFrom"/>) lies within <paramref name="reach"/> and inside the
    /// punch cone (<paramref name="cone"/>) or the forward hemisphere (a sweep) with a clear line of sight to it, or when
    /// the crosshair rests on its body. The crosshair decides whom the click goes to (<see cref="SwingAim"/>): behind the
    /// block it rests on, no mob is struck, though it shows past the block's edge. A sweep that goes to one mob takes
    /// every other one it reaches along; a click that goes to none leaves the list empty, and the block gets it.
    /// </summary>
    internal static void GatherTargets(IReadOnlyList<Mob> mobs, Vector3 origin, Vector3 direction, bool cone, float reach,
        ChunkManager chunks, List<(float Distance, Mob Mob)> targets)
    {
        targets.Clear();
        if (mobs.Count == 0) return;
        var aim = new SwingAim(mobs, origin, direction, chunks);
        var granted = false;
        foreach (var mob in mobs)
        {
            if (mob.AimPointFrom(origin) is not { } point) continue;
            var inSpread = cone
                ? InPunchCone(origin, direction, point, out var distance, reach)
                : InFrontHemisphere(origin, direction, point, out distance, reach);
            var grants = aim.Grants(mob, point);
            if (distance > reach || (cone && !grants)) continue;
            if (!aim.RestsOn(mob) && (!inSpread || BlockRaycaster.SegmentHitsBlock(origin, point, chunks))) continue;
            granted |= grants;
            targets.Add((distance, mob));
        }
        if (!granted) targets.Clear();
        targets.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
    }

    /// <summary>How far a melee swing with <paramref name="held"/> reaches: its own <c>reach</c>, else <see cref="PunchReach"/>.</summary>
    public static float ReachOf(Item? held) => held?.Reach ?? PunchReach;

    /// <summary>Damage one punch deals, rounded to whole hit points: the held item's
    /// <c>entityDamage</c>, or the bare-hand baseline when nothing is held, plus the worn gloves' flat
    /// <see cref="FistProfile.Damage"/> when <paramref name="bareFists"/> is given (only for an empty main hand,
    /// <see cref="UI.InventoryPanel.Equipment.BareFists"/>), all scaled by <paramref name="damageFactor"/>.</summary>
    public static int PunchDamage(Item? held, float damageFactor = 1f, FistProfile? bareFists = null) =>
        (int)MathF.Round((Mining.EntityDamage(held) + (bareFists?.Damage ?? 0)) * damageFactor,
            MidpointRounding.AwayFromZero);

    /// <summary>A blow of <paramref name="damage"/> under a target's tool factor
    /// (<see cref="Entities.EntityType.ToolFactor"/>), rounded to whole hit points.</summary>
    public static int VersusTool(int damage, float factor) =>
        (int)MathF.Round(damage * factor, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Whether a body at <paramref name="target"/> sits inside the forward hemisphere from
    /// <paramref name="origin"/> facing <paramref name="direction"/>: within the punch reach
    /// (<see cref="PunchReach"/>) and anywhere in front of the aim. The blade's wide sweep uses
    /// this instead of the narrow punch cone. Reports the distance for nearest-target selection.
    /// </summary>
    public static bool InFrontHemisphere(Vector3 origin, Vector3 direction, Vector3 target, out float distance,
        float reach = PunchReach)
    {
        var to = target - origin;
        distance = to.Length();
        if (distance < 1e-4f || distance > reach) return false;
        return Vector3.Dot(direction, to) > 0f;
    }

    /// <summary>The cells (their minimum corners) whose centers a swing from <paramref name="origin"/> along
    /// <paramref name="direction"/> reaches within <paramref name="reach"/>: the punch cone when <paramref name="cone"/>, else
    /// the forward hemisphere, the same tests a mob's aim point passes. What a blade cuts (<see cref="BlockType.CutBySwings"/>).</summary>
    public static IEnumerable<Vector3> SwingCells(Vector3 origin, Vector3 direction, bool cone, float reach)
    {
        var r = (int)MathF.Ceiling(reach);
        int ox = (int)MathF.Floor(origin.X), oy = (int)MathF.Floor(origin.Y), oz = (int)MathF.Floor(origin.Z);
        for (var x = ox - r; x <= ox + r; x++)
        for (var y = oy - r; y <= oy + r; y++)
        for (var z = oz - r; z <= oz + r; z++)
        {
            var center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
            var reached = cone
                ? InPunchCone(origin, direction, center, out _, reach)
                : InFrontHemisphere(origin, direction, center, out _, reach);
            if (reached) yield return new Vector3(x, y, z);
        }
    }

    /// <summary>How many enemies one slice swing hits at most: the nearest ones in the forward hemisphere.</summary>
    public const int SliceTargets = 2;

    /// <summary>Damage one slice swing deals to each enemy it hits: the item's
    /// <c>entityDamage</c>, halved on the combo's return swing. Rounded to whole hit points.</summary>
    public static int SliceDamage(Item? held, bool returnSwing, float damageFactor = 1f) =>
        (int)MathF.Round(Mining.EntityDamage(held) * damageFactor * (returnSwing ? 0.5f : 1f),
            MidpointRounding.AwayFromZero);

    /// <summary>Damage one sword swing deals to each enemy it hits: the item's <c>entityDamage</c>
    /// scaled by the swing's <see cref="SwordSwings.Power"/>. Rounded to whole hit points.</summary>
    public static int SwordDamage(Item? held, SwordSwing swing, float damageFactor = 1f) =>
        (int)MathF.Round(Mining.EntityDamage(held) * damageFactor * PowerOf(held, swing), MidpointRounding.AwayFromZero);

    // A chain swing's power is the swing's own; the heavy blow's is its blade's damage factor
    private static float PowerOf(Item? held, SwordSwing swing) =>
        swing == SwordSwing.Heavy ? held?.Heavy?.DamageFactor ?? 1f : SwordSwings.Power(swing);

    /// <summary>Seconds one slice swing of <paramref name="held"/> lasts: its own <c>swingSeconds</c> (a dagger's quicker
    /// one), else the shared <see cref="PlayerModel.SliceDuration"/>.</summary>
    public static float SliceSeconds(Item? held) => held?.SwingSeconds ?? PlayerModel.SliceDuration;

    /// <summary>A blow of <paramref name="damage"/> raised by the striker's undead bonus when the target is undead
    /// (rounded, never below the blow); unchanged otherwise.</summary>
    public static int VersusUndead(int damage, bool targetIsUndead, float undeadBonus) =>
        !targetIsUndead || undeadBonus <= 0f || damage <= 0
            ? damage
            : Math.Max(damage, (int)MathF.Round(damage * (1f + undeadBonus), MidpointRounding.AwayFromZero));
}
