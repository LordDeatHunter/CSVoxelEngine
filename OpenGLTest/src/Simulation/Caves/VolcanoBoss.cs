using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// The volcano dungeon's boss fight, on the authoritative side only (singleplayer and the server). It keeps no state of
/// its own: an <c>ember_heart</c> drop that comes to rest in a volcano arena's lava opening
/// (<see cref="VolcanoArena.InOpening"/>, thrown or dropped there) is taken and a <see cref="MagmaTyrant"/> rises from the
/// opening, unless one already lives on that arena (a woken one or a save's restored one), when the heart is left where
/// it lies; another heart summons it again after a kill. At <see cref="MobConfig.MagmaTyrantSummonHealthShare"/> of its
/// health the tyrant calls in <see cref="MobConfig.MagmaTyrantSummonCount"/> cinder knights, once. Main thread only.
/// </summary>
public sealed class VolcanoBoss(CaveMobManager caveMobs, DropManager drops)
{
    private static readonly ushort Summoner = ContentRegistry.RequireItem("ember_heart").Id;

    /// <summary>Calls in the knights and takes every summoning heart lying in an opening with no boss alive over it.</summary>
    public void Update()
    {
        var mobs = caveMobs.Mobs;
        for (var i = 0; i < mobs.Count; i++)
            if (mobs[i] is MagmaTyrant { Health: > 0, ShouldSummon: true } tyrant) Summon(tyrant);

        var lying = drops.Drops;
        for (var i = lying.Count - 1; i >= 0; i--)
        {
            var drop = lying[i];
            if (drop.BlockId != Summoner || !TryOpeningOf(drop.Position, out var site) || LivesOn(site)) continue;
            drops.Remove(drop);
            var (x, y, z) = VolcanoArena.OpeningCell(site);
            caveMobs.Spawn(MagmaTyrant.EntityName,
                new Vector3(x + 0.5f, y + MobConfig.MagmaTyrantHeight * 0.5f, z + 0.5f), tier: 0);
        }
    }

    /// <summary>The volcano whose arena opening holds a position, or false anywhere else.</summary>
    internal static bool TryOpeningOf(Vector3 position, out VolcanoSite site)
    {
        site = VolcanoSites.At(position.X, position.Z);
        return site.Exists && VolcanoArena.InOpening(site, MathUtils.FloorToInt(position.X),
            MathUtils.FloorToInt(position.Y), MathUtils.FloorToInt(position.Z));
    }

    // Whether a tyrant still lives on this volcano's arena (one summoned earlier or restored from a save)
    private bool LivesOn(VolcanoSite site)
    {
        var mobs = caveMobs.Mobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            if (mobs[i] is not MagmaTyrant { Health: > 0 } tyrant) continue;
            var its = VolcanoSites.At(tyrant.Position.X, tyrant.Position.Z);
            if (its.Exists && its.Deep == site.Deep && tyrant.Position.Y < VolcanoShape.ChamberTop) return true;
        }
        return false;
    }

    private void Summon(MagmaTyrant tyrant)
    {
        tyrant.HasSummoned = true;
        for (var i = 0; i < MobConfig.MagmaTyrantSummonCount; i++)
        {
            var side = i % 2 == 0 ? 1f : -1f;
            var at = tyrant.Position + new Vector3(side * MobConfig.MagmaTyrantSummonSpreadBlocks, 0f, 0f);
            at.Y = tyrant.Position.Y - tyrant.BodyHeight * 0.5f + MobConfig.CinderKnightHeight * 0.5f;
            caveMobs.Spawn(CinderKnight.EntityName, at, tier: 0);
        }
    }
}
