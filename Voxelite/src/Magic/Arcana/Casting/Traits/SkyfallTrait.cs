using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Skyfall: where the spell lands a bolt strikes from the sky a moment later (<see cref="SkyStrikeBody"/>), but only
/// under an open sky: a landing with a roof over it within <see cref="TraitEffectConfig.SkyfallOpenBlocks"/> calls
/// nothing. One strike per landing, and for a held form one every
/// <see cref="TraitEffectConfig.SkyfallGapSeconds"/>.
/// </summary>
internal sealed class SkyfallTrait : ISpellTrait
{
    public string Id => "skyfall";

    /// <summary>On yourself: a bolt strikes the nearest mob around you, under the open sky only.</summary>
    public void OnSelf(SelfCast cast, int strength)
    {
        var mob = Forces.Seeking.Nearest(cast.World.Mobs, cast.Eye, SelfCastConfig.SkyfallReach, hostileOnly: true);
        if (mob == null || !SkyIsOpen(cast.World, mob.Position)) return;
        cast.World.Launch(new SkyStrikeBody(cast.Form.SentOn(mob.Position, -Vector3.UnitY, 1f), mob.Position));
    }

    public void OnMob(in TraitHit hit) => Call(hit.Cast, hit.Mob.Position, hit.Strength);

    public void OnCell(in TraitTouch touch) => Call(touch.Cast, ZoneTraits.TopOf(touch.Cell), touch.Strength);

    /// <summary>Whether nothing solid lies over <paramref name="point"/> as far up as a strike needs.</summary>
    public static bool SkyIsOpen(FormWorld world, Vector3 point)
    {
        var (x, y, z) = point.BlockCell();
        for (var up = 1; up <= TraitEffectConfig.SkyfallOpenBlocks; up++)
            if (world.Chunks.TryGetCell(x, y + up, z, out var id, out _) && BlockType.IsSolid(id))
                return false;
        return true;
    }

    private void Call(FormCast cast, Vector3 at, int strength)
    {
        if (cast.Secondary || !SkyIsOpen(cast.World, at)) return;
        if (!ZoneTraits.MayLeave(cast, Id, TraitEffectConfig.SkyfallGapSeconds)) return;
        cast.World.Launch(new SkyStrikeBody(cast.SentOn(at, -Vector3.UnitY, strength), at));
    }
}
