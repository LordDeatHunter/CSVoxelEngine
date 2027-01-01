using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Networking.Client;
using VoxelEngine.Player;
using VoxelEngine.Settings;

namespace VoxelEngine.Effects.Flora;

/// <summary>Whose bodies push plants at each level of <see cref="FloraPushLevels"/>, where this side of the game shows
/// them: a client reads its mirrors, so nothing of it is on the wire. GL-free.</summary>
internal static class FloraBodies
{
    /// <summary>Fills <paramref name="into"/> with the living bodies that count at <paramref name="level"/>.</summary>
    internal static void Gather(int level, Camera player, IReadOnlyList<RemotePlayer> others, IReadOnlyList<Mob> mobs,
        List<FloraBody> into)
    {
        into.Clear();
        if (level >= FloraPushLevels.PlayerOnly && !player.IsDead) into.Add(OfPlayer(player, player.Position));

        if (level >= FloraPushLevels.AllPlayers)
            for (var i = 0; i < others.Count; i++)
                if (!others[i].IsDead)
                    into.Add(OfPlayer(others[i], others[i].Eye));

        if (level < FloraPushLevels.AllMobs) return;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (mob.IsDead || mob.IsConcealed) continue;
            var half = mob.BodyHalfHeight;
            into.Add(new FloraBody(mob, mob.Position - new Vector3(0f, half, 0f),
                MathF.Min(mob.BodyHalfExtent, FloraPushConfig.MaxRadius), half * 2f));
        }
    }

    private static FloraBody OfPlayer(object owner, Vector3 eye) =>
        new(owner, eye - new Vector3(0f, Camera.EyeHeight, 0f), PlayerPhysics.PlayerRadius, PlayerPhysics.PlayerHeight);
}
