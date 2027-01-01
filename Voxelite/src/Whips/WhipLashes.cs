using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Whips;

/// <summary>
/// The lashes of every whip in hand, the local player's and one per remote player, with the sounds they make. A cosmetic
/// <see cref="World"/> component, GL-free and main thread only, fed once per update outside server mode after every body has
/// moved. Everybody's lash is worked out here from what their body does (<see cref="WhipPose"/>) and where they aim, by the
/// rule that decides the blow (<see cref="WhipAim"/>), so nothing of it is sent. <c>WhipPass</c> draws <see cref="All"/>.
/// </summary>
internal sealed class WhipLashes
{
    // The local player's id here; a remote one's is never negative
    private const int LocalId = -1;

    private readonly Dictionary<int, WhipLash> _lashes = [];
    private readonly HashSet<int> _held = [];
    private readonly List<int> _gone = [];

    /// <summary>Every lash to draw.</summary>
    public IReadOnlyCollection<WhipLash> All => _lashes.Values;

    /// <summary>The local player's lash, or null with no whip in hand.</summary>
    public WhipLash? Local => _lashes.GetValueOrDefault(LocalId);

    /// <summary>Moves every lash on by <paramref name="deltaTime"/> seconds; <paramref name="held"/> is what the local player
    /// holds.</summary>
    public void Update(float deltaTime, World world, Item? held)
    {
        _held.Clear();
        var (camera, player) = (world.Camera, world.Player);
        if (Shown(player, held))
        {
            var back = player.FirstPersonBack * (1f - camera.ShoulderBlend);
            var cue = Move(LocalId, deltaTime, world, player, held!, camera.Position, camera.PlayerYaw, camera.Pitch, back,
                camera.AimEye, world.LeftClick.Whip.AimWith(held!, held!.Whip!), out var lash);
            if (SoundOf(cue, lash) is { } sound) world.Sounds.Play(sound.Group, sound.Volume, lash.Whip.SoundPitch);
        }
        foreach (var remote in world.Others.Players)
        {
            var item = ItemRegistry.TryGet(remote.HeldId);
            if (remote.IsDead || !Shown(remote.Model, item)) continue;
            var cue = Move(remote.Id, deltaTime, world, remote.Model, item!, remote.Eye, remote.Yaw, remote.Pitch, 0f,
                remote.Eye, Vector3Utils.FromYawPitch(remote.Yaw, remote.Pitch), out var lash);
            // A crack is heard where the tip is, the rest from the hand
            if (SoundOf(cue, lash) is { } sound)
                world.Sounds.PlayAt(sound.Group, cue == WhipCue.Crack ? lash.End.Tip : remote.Eye, volume: sound.Volume,
                    pitch: lash.Whip.SoundPitch);
        }
        foreach (var id in _lashes.Keys)
            if (!_held.Contains(id)) _gone.Add(id);
        foreach (var id in _gone) _lashes.Remove(id);
        _gone.Clear();
    }

    private static bool Shown(PlayerModel model, Item? held) => held?.Whip != null && !model.HidesHeld;

    private WhipCue Move(int id, float deltaTime, World world, PlayerModel model, Item held, Vector3 eye, float yawDeg,
        float pitchDeg, float backOffset, Vector3 aimEye, Vector3 aim, out WhipLash lash)
    {
        var whip = held.Whip!;
        _held.Add(id);
        if (!_lashes.TryGetValue(id, out lash!) || lash.Whip != whip)
            _lashes[id] = lash = new WhipLash { Whip = whip };
        var chunks = world.GetChunkManager();
        if (lash.Seeks(model.Whip)) lash.End = WhipAim.Find(world.Mobs, aimEye, aim, whip.Range, chunks, held);
        return lash.Update(deltaTime, model, held, eye, yawDeg, pitchDeg, backOffset, chunks);
    }

    private static (string Group, float Volume)? SoundOf(WhipCue cue, WhipLash lash) => cue switch
    {
        WhipCue.Creak => (SfxLibrary.WhipCreakGroup, WhipConfig.CreakVolume),
        WhipCue.Swish => (SfxLibrary.WhipSwishGroup, WhipConfig.SwishVolume),
        WhipCue.Crack when lash.End.Mob != null => (SfxLibrary.WhipHitGroup, WhipConfig.ThudVolume),
        WhipCue.Crack => (SfxLibrary.WhipCrackGroup, WhipConfig.CrackVolume),
        _ => null,
    };
}
