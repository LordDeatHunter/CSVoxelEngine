using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Doors;

namespace VoxelEngine.Audio;

/// <summary>
/// Wires the simulation's events to the world's sounds, once, when a <see cref="World"/> is built. Two kinds of event:
/// the ones each side sees for itself (a chest lid or a door starting to swing follows the cells and viewers every
/// side has), which a server never sends, and the ones only the authoritative side raises (a lit fuse, a slime's
/// hop), which a server queues for the players in earshot and a client never raises.
/// </summary>
internal static class WorldSoundHooks
{
    internal static void Wire(WorldSounds sounds, bool serverMode, bool clientMode, ChestLids lids, DoorSwings doors,
        TntManager tnt, SlimeManager? slimes)
    {
        if (!serverMode)
        {
            lids.LidStarted += (c, open) => sounds.PlayAt(open ? SfxLibrary.ChestOpenGroup : SfxLibrary.ChestCloseGroup,
                new Vector3(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f));
            doors.SwingStarted += (center, open) =>
                sounds.PlayAt(open ? SfxLibrary.DoorOpenGroup : SfxLibrary.DoorCloseGroup, center);
        }

        if (clientMode) return;
        tnt.Lit = at => sounds.PlayAt(SfxLibrary.FuseGroup, at);
        if (slimes != null) slimes.PlaySound = (group, at) => sounds.PlayAt(group, at);
    }
}
