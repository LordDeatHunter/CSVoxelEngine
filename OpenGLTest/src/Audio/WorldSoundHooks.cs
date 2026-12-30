using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Bells;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Doors;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.Simulation.Smithing;

namespace VoxelEngine.Audio;

/// <summary>
/// Wires the simulation's events to the world's sounds, once, when a <see cref="World"/> is built. Two kinds of event:
/// the ones each side sees for itself (a chest lid, a crate's lid or a door starting to swing, a bell struck, or a shut chest rattling, follows the cells and viewers every
/// side has, a bellows swelling back follows the bodies every side sees), which a server never sends, and the ones
/// only the authoritative side raises (a lit fuse, a slime's hop, a tumbleweed breaking on a body, a quern's grind), which a server queues for the
/// players in earshot and a client never raises.
/// </summary>
internal static class WorldSoundHooks
{
    internal static void Wire(WorldSounds sounds, bool serverMode, bool clientMode, ChestLids lids, DoorSwings doors,
        BellSwings bells, ExplosionManager explosions, SlimeManager? slimes, WildlifeManager? wildlife, QuernManager querns, BellowsSquash bellows)
    {
        if (!serverMode)
        {
            lids.LidStarted += (c, open) => sounds.PlayAt(open ? SfxLibrary.ChestOpenGroup : SfxLibrary.ChestCloseGroup,
                new Vector3(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f));
            lids.Rattled += c => sounds.PlayAt(SfxLibrary.ChestLockedGroup,
                new Vector3(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f));
            doors.SwingStarted += (center, open) =>
                sounds.PlayAt(open ? SfxLibrary.DoorOpenGroup : SfxLibrary.DoorCloseGroup, center);
            doors.Flipped += (group, center) => sounds.PlayAt(group, center);
            bells.Rung += center => sounds.PlayAt(SfxLibrary.BellGroup, center);
            bellows.Released += c => sounds.PlayAt(SfxLibrary.BellowsReturnGroup,
                new Vector3(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f));
        }

        if (clientMode) return;
        explosions.Lit = (at, by) => sounds.PlayAt(SfxLibrary.FuseGroup, at, by);
        explosions.Doused = at => sounds.PlayAt(SfxLibrary.IgniteFailGroup, at);
        querns.PlaySound = (group, at) => sounds.PlayAt(group, at);
        if (slimes != null) slimes.PlaySound = (group, at) => sounds.PlayAt(group, at);
        if (wildlife != null) wildlife.PlaySound = (group, at) => sounds.PlayAt(group, at);
    }
}
