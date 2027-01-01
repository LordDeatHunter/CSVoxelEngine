using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Audio;

/// <summary>
/// A sound a world event made: its group, where it happened, the player (a server's player id) who already
/// heard it through their own prediction and is left out, 0 for nobody, and how loud it is against the clip's own
/// level (0..1: a landing after a short fall is quieter than one after a long one).
/// </summary>
public readonly record struct SoundEvent(string Group, Vector3 Position, int ExceptPlayerId = 0, float Volume = 1f);

/// <summary>
/// Where every <see cref="World"/> component sends its sounds. Singleplayer and a client play them
/// (<see cref="PlayAt"/> positionally through <see cref="SfxManager.PlayAt"/>, <see cref="Play"/> centered for
/// the local player's own actions); a headless server plays nothing and instead queues each positional sound as a
/// <see cref="SoundEvent"/> that its broadcast sends to the players within earshot, so a slime's hop or a mob's
/// death is heard by everyone near it. Main thread only.
/// </summary>
public sealed class WorldSounds
{
    private readonly SfxManager? _sfx;
    private readonly List<SoundEvent>? _pending;

    /// <summary>A server-mode instance (<paramref name="serverMode"/>) queues; any other plays through
    /// <paramref name="sfx"/> (null for silence: tests, scenario worlds without audio).</summary>
    public WorldSounds(SfxManager? sfx, bool serverMode)
    {
        _sfx = serverMode ? null : sfx;
        _pending = serverMode ? [] : null;
    }

    /// <summary>The sounds queued since the last <see cref="ClearPending"/> (always empty off a server).</summary>
    public IReadOnlyList<SoundEvent> Pending => (IReadOnlyList<SoundEvent>?)_pending ?? [];

    /// <summary>
    /// A sound at <paramref name="position"/> in the world: heard there by the local listener, or queued for
    /// the players near it on a server, leaving out the player <paramref name="exceptPlayerId"/> whose own
    /// client already played it, at <paramref name="volume"/> (0..1) of the clip's level. A server holds at most
    /// <see cref="NetworkConfig.NetSoundEventsPerBroadcast"/> between broadcasts and drops the rest.
    /// <paramref name="pitch"/> and <paramref name="range"/> (how far it carries, in blocks) are heard where the sound is
    /// played, never sent: a server's sounds are played as recorded and carry as far as any.
    /// </summary>
    public void PlayAt(string group, Vector3 position, int exceptPlayerId = 0, float volume = 1f, float pitch = 1f,
        float range = AudioConfig.SfxRangeBlocks)
    {
        if (volume <= 0f) return;
        if (_pending != null)
        {
            if (_pending.Count < NetworkConfig.NetSoundEventsPerBroadcast)
                _pending.Add(new SoundEvent(group, position, exceptPlayerId, MathUtils.Clamp01(volume)));
            return;
        }
        _sfx?.PlayAt(group, position, volume, pitch, range);
    }

    /// <summary>The local player's own sound (a swing, a pickup), centered at <paramref name="volume"/> and
    /// <paramref name="pitch"/> (1 as recorded); nothing on
    /// a server, whose players play their own.</summary>
    public void Play(string group, float volume = 1f, float pitch = 1f) => _sfx?.Play(group, volume, pitch);

    /// <summary>A sound that goes on at <paramref name="position"/> for as long as this is called every tick, heard out to
    /// <paramref name="range"/> blocks (<see cref="SfxManager.Hold"/>) at <paramref name="pitch"/>. Never sent: each side
    /// holds the loops of what it sees, and a server holds none.</summary>
    public void Hold(string group, Vector3 position, float volume = 1f, float range = AudioConfig.SfxRangeBlocks,
        float pitch = 1f) => _sfx?.Hold(group, position, volume, range, pitch);

    /// <summary>Forgets the queued sounds once the server has sent them.</summary>
    public void ClearPending() => _pending?.Clear();
}
