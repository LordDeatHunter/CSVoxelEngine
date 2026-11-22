using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// Summons the volcano dungeon's boss, on the authoritative side only (singleplayer and the server). It keeps no state of
/// its own: an <c>ember_heart</c> drop that comes to rest in a volcano arena's lava opening
/// (<see cref="VolcanoArena.InOpening"/>, thrown or dropped there) is taken and a <see cref="MagmaElemental"/> rises from
/// the opening, unless one already lives in that chamber (a summoned one or a save's restored one), when the heart is left
/// where it lies; another heart summons it again after a kill. The fight itself is the elemental's own. Main thread only.
/// </summary>
public sealed class VolcanoBoss(CaveMobManager caveMobs, DropManager drops)
{
    private static readonly ushort Summoner = ContentRegistry.RequireItem("ember_heart").Id;

    /// <summary>Takes every summoning heart lying in an opening with no boss alive in its chamber.</summary>
    public void Update()
    {
        var lying = drops.Drops;
        for (var i = lying.Count - 1; i >= 0; i--)
        {
            var drop = lying[i];
            if (drop.BlockId != Summoner || !TryOpeningOf(drop.Position, out var site) || LivesIn(site)) continue;
            drops.Remove(drop);
            // It rises down, a puddle on the opening's lava, and emerges by itself
            var (x, y, z) = VolcanoArena.OpeningCell(site);
            caveMobs.Spawn(MagmaElemental.EntityName,
                new Vector3(x + 0.5f, y + 1 + MobConfig.MagmaElementalSubmergedHeight * 0.5f, z + 0.5f), tier: 0);
        }
    }

    /// <summary>The volcano whose arena opening holds a position, or false anywhere else.</summary>
    internal static bool TryOpeningOf(Vector3 position, out VolcanoSite site)
    {
        site = VolcanoSites.At(position.X, position.Z);
        return site.Exists && VolcanoArena.InOpening(site, MathUtils.FloorToInt(position.X),
            MathUtils.FloorToInt(position.Y), MathUtils.FloorToInt(position.Z));
    }

    // Whether an elemental still lives in this volcano's chamber (one summoned earlier or restored from a save)
    private bool LivesIn(VolcanoSite site)
    {
        var mobs = caveMobs.Mobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            if (mobs[i] is not MagmaElemental { Health: > 0 } boss) continue;
            var its = VolcanoSites.At(boss.Position.X, boss.Position.Z);
            if (its.Exists && its.Deep == site.Deep && boss.Position.Y < VolcanoShape.ChamberTop) return true;
        }
        return false;
    }
}
