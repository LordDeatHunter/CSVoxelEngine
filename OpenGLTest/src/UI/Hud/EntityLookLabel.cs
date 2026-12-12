using System;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// The look-at label's rule for a mob, GL-free: the mob the punch would land on (<see cref="Combat.NearestPunchTarget"/>)
/// shows in the block label's place with its kind's display name ("Champion" in front for a champion), how it treats a
/// player (boss, hostile or neutral, and a champion's trait), its health as a bar of current over max, and its active
/// status effects. Everything read is what the world holds for that mob, which on a client is the server's mirror.
/// </summary>
public static class EntityLookLabel
{
    /// <summary>The label state for <paramref name="mob"/>; <paramref name="chunks"/> lights the debug lines.</summary>
    public static LookLabelState For(Mob mob, ChunkManager? chunks) =>
        new(mob.LabelName, Known: true, Mineable: true, mob.Position, BlockId: 0, BlockState: 0,
            EntityLight.Sample(chunks, mob.Position), Detail(mob), [HealthBar(mob)],
            EntityDebugLine: $"entity {mob.Type.Name}   tier {mob.DangerTier}", Effects: mob.Effects.Mask);

    /// <summary>How the mob treats a player, the line under its name: a boss reads "Boss", else its kind's attitude,
    /// followed by a champion's trait.</summary>
    public static string Detail(Mob mob)
    {
        var attitude = mob.IsBoss ? "Boss" : mob.Type.Attitude == EntityAttitude.Neutral ? "Neutral" : "Hostile";
        return mob.Trait == ChampionTrait.None ? attitude : $"{attitude} - {mob.Trait}";
    }

    /// <summary>The health bar: "Health current / max", filled by the share left (never below empty).</summary>
    public static StationBar HealthBar(Mob mob)
    {
        var health = Math.Max(0, mob.Health);
        var max = Math.Max(1, mob.MaxHealth);
        return new StationBar($"Health {health} / {max}", Math.Min(1f, (float)health / max), StationBarKind.Health);
    }
}
