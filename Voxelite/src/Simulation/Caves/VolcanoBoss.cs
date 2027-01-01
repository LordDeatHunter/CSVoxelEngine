using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// Summons the volcano dungeon's boss, on the authoritative side only (singleplayer and the server). It keeps no state of
/// its own: an <c>ember_heart</c> drop that comes to rest in a volcano arena's lava opening
/// (<see cref="VolcanoArena.InOpening"/>, thrown or dropped there) is taken and a <see cref="MagmaElemental"/> is put
/// down in the opening, asleep, from which it makes its entrance by itself, unless one already lives in that chamber (a
/// summoned one, one sleeping after its fighters died or left, or a save's restored one), when the heart is left where
/// it lies; another heart summons it again after a kill. The fight itself is the elemental's own
/// (<see cref="MagmaFight"/>). Main thread only.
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
            drops.TakeOne(drop);
            var (x, y, z) = VolcanoArena.OpeningCell(site);
            caveMobs.Spawn(MagmaElemental.EntityName,
                new Vector3(x + 0.5f, y + 1 + MagmaElementalConfig.SubmergedHeight * 0.5f, z + 0.5f), tier: 0);
        }
    }

    /// <summary>The volcano whose arena opening holds a position, or false anywhere else.</summary>
    internal static bool TryOpeningOf(Vector3 position, out VolcanoSite site)
    {
        site = VolcanoSites.At(position.X, position.Z);
        return site.Exists && VolcanoArena.InOpening(site, MathUtils.FloorToInt(position.X),
            MathUtils.FloorToInt(position.Y), MathUtils.FloorToInt(position.Z));
    }

    // Whether an elemental still lives in this volcano's chamber (awake, asleep or restored from a save); one spawned
    // this very frame has not looked its arena up yet
    private bool LivesIn(VolcanoSite site)
    {
        var mobs = caveMobs.Mobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            if (mobs[i] is not MagmaElemental { Health: > 0 } boss) continue;
            var arena = boss.Arena ?? MagmaArena.At(boss.Position, boss.Feet.Y);
            if (arena.TryGetSite(out var its) && its.Deep == site.Deep) return true;
        }
        return false;
    }
}
