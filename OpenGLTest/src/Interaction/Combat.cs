using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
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
    /// is reached when one of its aim points (<see cref="Mob.AimPoints"/>, the first that will do) lies within
    /// <paramref name="reach"/> and inside the punch cone (<paramref name="cone"/>) or the forward hemisphere (a sweep) with a clear line of sight to it, or when
    /// the crosshair rests on its body. The crosshair decides whom the click goes to (<see cref="SwingAim"/>): behind the
    /// block it rests on, no mob is struck, though it shows past the block's edge. A sweep that goes to one mob takes
    /// every other one it reaches along; a click that goes to none leaves the list empty, and the block gets it.
    /// A <paramref name="weapon"/> that slays also finds the critters no other blow does (<see cref="CanStrike"/>), after
    /// every other mob, so they never take a place in a sweep from one.
    /// </summary>
    internal static void GatherTargets(IReadOnlyList<Mob> mobs, Vector3 origin, Vector3 direction, bool cone, float reach,
        ChunkManager chunks, List<SwingTarget> targets, Item? weapon = null)
    {
        targets.Clear();
        if (mobs.Count == 0) return;
        var aim = new SwingAim(mobs, origin, direction, chunks);
        var granted = false;
        Span<Vector3> points = stackalloc Vector3[Mob.MaxAimPoints];
        foreach (var mob in mobs)
        {
            var count = mob.AimPoints(origin, direction, points);
            if (count == 0 && mob.IsAmbient && CanStrike(mob, weapon)) points[count++] = mob.Position;
            if (count == 0 || !TryReach(mob, points[..count], aim, origin, direction, cone, reach, chunks, out var target,
                    out var grants)) continue;
            granted |= grants;
            targets.Add(target);
        }
        if (!granted) targets.Clear();
        targets.Sort(static (a, b) => a.Mob.IsAmbient != b.Mob.IsAmbient
            ? a.Mob.IsAmbient.CompareTo(b.Mob.IsAmbient)
            : a.Distance.CompareTo(b.Distance));
    }

    /// <summary>Whether a blow with <paramref name="weapon"/> can land on <paramref name="mob"/> at all: an ambient critter
    /// only feels a weapon that slays (<see cref="Item.Slays"/>), and a tamed companion not even that.</summary>
    internal static bool CanStrike(Mob mob, Item? weapon) =>
        !mob.IsAmbient || (weapon?.Slays == true && !mob.IsLabeledUnharmed);

    // The first of the mob's aim points the swing reaches, one the crosshair leaves the click to before one it does not
    private static bool TryReach(Mob mob, ReadOnlySpan<Vector3> points, in SwingAim aim, Vector3 origin, Vector3 direction,
        bool cone, float reach, ChunkManager chunks, out SwingTarget target, out bool grants)
    {
        target = default;
        grants = false;
        var reached = false;
        var rests = aim.RestsOn(mob);
        for (var i = 0; i < points.Length; i++)
        {
            var point = points[i];
            var inSpread = cone
                ? InPunchCone(origin, direction, point, out var distance, reach)
                : InFrontHemisphere(origin, direction, point, out distance, reach);
            var granted = aim.Grants(mob, point);
            if (distance > reach || (!granted && (cone || reached))) continue;
            // The crosshair rests on the first point, if on any
            var rested = rests && i == 0;
            if (!rested && (!inSpread || BlockRaycaster.SegmentHitsBlock(origin, point, chunks))) continue;
            target = new SwingTarget(distance, mob, point);
            reached = true;
            if (!granted) continue;
            grants = true;
            return true;
        }
        return reached;
    }

    /// <summary>How far a melee swing with <paramref name="held"/> reaches: its own <c>reach</c>, else <see cref="PunchReach"/>.</summary>
    public static float ReachOf(Item? held) => held?.Reach ?? PunchReach;

    /// <summary>The reach of a weapon where it is out of the ordinary, which its tooltip tells: a whip's range, or a blade's
    /// own <c>reach</c>; null for anything that reaches as far as a fist.</summary>
    public static float? UnusualReach(Item item) =>
        item.Whip?.Range ?? (item.Reach is { } reach && reach != PunchReach ? reach : null);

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

    /// <summary>A blow of <paramref name="damage"/> by what leaves <see cref="Mob.FrostEffect"/> on a hit (the on-hit effects of
    /// the weapon or tool, <paramref name="onHit"/>, or of a bare fist's gloves, <paramref name="fistsOnHit"/>): raised by
    /// <see cref="MobConfig.FrostBlowFactor"/> against a target weak to frost (<see cref="Mob.IsWeakToFrost"/>), whether or
    /// not the effect takes this time; unchanged otherwise.</summary>
    public static int VersusFrost(int damage, bool targetIsWeakToFrost, IReadOnlyList<GearPassive>? onHit,
        IReadOnlyList<GearPassive>? fistsOnHit = null) =>
        targetIsWeakToFrost && (LeavesFrost(onHit) || LeavesFrost(fistsOnHit))
            ? VersusTool(damage, MobConfig.FrostBlowFactor)
            : damage;

    private static bool LeavesFrost(IReadOnlyList<GearPassive>? onHit)
    {
        if (onHit == null) return false;
        foreach (var effect in onHit)
            if (effect.Effect == Mob.FrostEffect) return true;
        return false;
    }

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
    /// scaled by the swing's <see cref="SwordSwings.Power"/>, or a heavy blow's by its blade's factor at
    /// <paramref name="charge"/> of a full charge (<see cref="HeavyProfile.DamageFactorAt"/>). Rounded to whole hit
    /// points.</summary>
    public static int SwordDamage(Item? held, SwordSwing swing, float damageFactor = 1f, float charge = 1f) =>
        (int)MathF.Round(Mining.EntityDamage(held) * damageFactor * PowerOf(held, swing, charge),
            MidpointRounding.AwayFromZero);

    // A chain swing's power is the swing's own; the heavy blow's is its blade's damage factor
    private static float PowerOf(Item? held, SwordSwing swing, float charge) =>
        swing == SwordSwing.Heavy ? held?.Heavy?.DamageFactorAt(charge) ?? 1f : SwordSwings.Power(swing);

    /// <summary>Seconds one slice swing of <paramref name="held"/> lasts: its own <c>swingSeconds</c> (a dagger's quicker
    /// one), else the shared <see cref="PlayerModel.SliceDuration"/>.</summary>
    public static float SliceSeconds(Item? held) => held?.SwingSeconds ?? PlayerModel.SliceDuration;

    /// <summary>How long <paramref name="held"/> takes over each sword swing against the shared lengths
    /// (<see cref="PlayerModel.SwordDuration"/>): 1, or what a sword's own <c>swingSeconds</c> makes of its first cut (a heavy
    /// blade's is above 1).</summary>
    public static float SwordPace(Item? held) =>
        held is { Attack: AttackPattern.Sword, SwingSeconds: { } seconds } ? seconds / PlayerModel.SwordDuration(SwordSwing.Cut) : 1f;

    /// <summary>A blow of <paramref name="damage"/> raised by the striker's wounded bonus: the whole of
    /// <paramref name="woundedBonus"/> at no health left, none of it at full, evenly between
    /// (<paramref name="healthShare"/>, 0..1). Rounded.</summary>
    public static int WhenWounded(int damage, float healthShare, float woundedBonus) =>
        woundedBonus <= 0f || damage <= 0
            ? damage
            : (int)MathF.Round(damage * (1f + woundedBonus * (1f - Math.Clamp(healthShare, 0f, 1f))), MidpointRounding.AwayFromZero);

    /// <summary>A blow of <paramref name="damage"/> raised by the striker's undead bonus when the target is undead
    /// (rounded, never below the blow); unchanged otherwise.</summary>
    public static int VersusUndead(int damage, bool targetIsUndead, float undeadBonus) =>
        !targetIsUndead || undeadBonus <= 0f || damage <= 0
            ? damage
            : Math.Max(damage, (int)MathF.Round(damage * (1f + undeadBonus), MidpointRounding.AwayFromZero));
}
