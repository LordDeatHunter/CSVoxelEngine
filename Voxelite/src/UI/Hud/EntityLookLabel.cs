using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Interaction;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// The look-at label's rule for a mob, GL-free: the mob under the crosshair (<see cref="Pick"/>, a narrow ray pick,
/// not the attack's wide cone) shows in the block label's place with its kind's display name ("Champion" in front for a champion), how it treats a
/// player (boss, hostile or neutral, and a champion's trait), its health as a bar of current over max, and its active
/// status effects. Everything read is what the world holds for that mob, which on a client is the server's mirror.
/// </summary>
public static class EntityLookLabel
{
    /// <summary>
    /// The mob the crosshair ray from <paramref name="origin"/> along <paramref name="direction"/> rests on: the nearest
    /// one whose hitbox (<see cref="Mob.RayMeetsBody"/>), grown by <see cref="HudConfig.LookLabelMobMargin"/> on every side, the ray enters within
    /// <paramref name="range"/>; a block the ray hits first (<see cref="BlockRaycaster.Raycast"/>) hides it. A mob with
    /// no hittable part (<see cref="Mob.AimPointFrom"/> null, a buried worm, a ridden mount) is never picked unless
    /// <paramref name="needsAimPoint"/> is false (a click that seats a rider), and one that passes for something else
    /// (<see cref="Mob.IsConcealed"/>) never. Null when none is hit.
    /// <paramref name="margin"/> replaces the label's own growth (the book's longer, more forgiving pick).
    /// </summary>
    public static Mob? Pick(IReadOnlyList<Mob> mobs, Vector3 origin, Vector3 direction, float range, ChunkManager chunks,
        float margin = HudConfig.LookLabelMobMargin, bool needsAimPoint = true)
    {
        if (mobs.Count == 0) return null;
        var nearest = BlockRaycaster.Raycast(origin, direction, range, 0f, stopAtRange: false, chunks,
            out _, out _, out _, out var blockT, includeFluids: false) ? blockT : range;
        Mob? best = null;
        foreach (var mob in mobs)
        {
            if (mob.IsConcealed || (needsAimPoint && !mob.IsLabeledUnharmed && mob.AimPointFrom(origin) is null)) continue;
            if (!mob.RayMeetsBody(origin, direction, nearest, margin, out var t)) continue;
            nearest = t;
            best = mob;
        }
        return best;
    }

    /// <summary>The label state for <paramref name="mob"/>; <paramref name="chunks"/> lights the debug lines.
    /// <paramref name="barred"/> is the boss whose bar is up (<see cref="BossSelection.Shown"/>): its own label keeps
    /// no name, attitude, health or effects, only what the bar cannot say (the debug line, the aspects the caller
    /// adds). It is still a label, so nothing behind the boss takes its place.</summary>
    public static LookLabelState For(Mob mob, ChunkManager? chunks, Mob? barred = null)
    {
        var label = new LookLabelState("", Known: true, Mineable: true, mob.Position, BlockId: 0, BlockState: 0,
            EntityLight.Sample(chunks, mob.Position),
            EntityDebugLine: $"entity {mob.Type.Name}   tier {mob.DangerTier}");
        if (mob == barred) return label;
        return label with
        {
            Text = mob.LabelName,
            Detail = Detail(mob),
            Bars = BarsOf(mob),
            Effects = mob.Effects.Mask,
        };
    }

    /// <summary>How the mob treats a player, the line under its name: a boss reads "Boss", else its kind's attitude,
    /// followed by a champion's trait. A tamed animal says whether it stays or follows, and a dummy how to take it back.</summary>
    public static string Detail(Mob mob)
    {
        if (mob.IsFixture) return "Sneak + right-click to take it back";
        if (mob is Animal { Bond: { } bond }) return bond.Staying ? "Tame - staying" : "Tame - following";
        var attitude = mob.IsBoss ? "Boss" : mob.Type.Attitude == EntityAttitude.Neutral ? "Neutral" : "Hostile";
        return mob.Trait == ChampionTrait.None ? attitude : $"{attitude} - {mob.Trait}";
    }

    // Health for whatever can lose it, and the milk a tamed animal has left
    private static List<StationBar>? BarsOf(Mob mob)
    {
        var bars = new List<StationBar>(2);
        if (!mob.IsFixture && !mob.IsLabeledUnharmed) bars.Add(HealthBar(mob));
        if (mob is Animal { IsTamed: true, Milk: { } milk })
            bars.Add(new StationBar(milk.IsDry ? "No milk for now" : $"Milk {(int)milk.LeftMl} / {milk.Spec.CapacityMl}ml",
                milk.Share, StationBarKind.Progress));
        return bars.Count > 0 ? bars : null;
    }

    /// <summary>The health bar: "Health current / max", filled by the share left (never below empty).</summary>
    public static StationBar HealthBar(Mob mob)
    {
        var health = Math.Max(0, mob.Health);
        var max = Math.Max(1, mob.MaxHealth);
        return new StationBar($"Health {health} / {max}", Math.Min(1f, (float)health / max), StationBarKind.Health);
    }
}
