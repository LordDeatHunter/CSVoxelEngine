using System.Collections.Generic;

namespace VoxelEngine.Entities.Voices;

/// <summary>What a kind of mob sounds like besides being hit and dying (the entity file's <c>voice</c>), played by
/// <see cref="MobVoices"/> on every side that hears.</summary>
/// <param name="Idle">What it says to itself now and then, or null.</param>
/// <param name="Hum">The loop that goes with it, or null.</param>
/// <param name="Wings">The loop of its wings, or null.</param>
/// <param name="Clips">The sounds of its action clips.</param>
public sealed record EntityVoice(IdleCall? Idle, VoiceHum? Hum, VoiceWings? Wings, IReadOnlyList<ClipSound> Clips);

/// <summary>A sound group called from the nearest waking mob of the kind within <paramref name="Range"/> blocks of the
/// listener, every <paramref name="MinSeconds"/> to <paramref name="MaxSeconds"/>.</summary>
public sealed record IdleCall(string Sfx, float MinSeconds, float MaxSeconds, float Range, float Volume);

/// <summary>A loop held round each mob of the kind, heard out to <paramref name="Range"/> blocks.</summary>
public sealed record VoiceHum(string Sfx, float Range, float Volume);

/// <summary>The loop held round a flyer's beating wings (<see cref="WingBeats"/>), another one and louder while it is after
/// somebody, from <paramref name="HoverPitch"/> hanging in the air over 1 at its cruise speed to
/// <paramref name="DashPitch"/> in a dash.</summary>
public sealed record VoiceWings(string Sfx, string ChaseSfx, float Range, float Volume, float ChaseVolume, float HoverPitch,
    float DashPitch);

/// <summary>A sound group played <paramref name="Pitch"/> times as fast when the action clip <paramref name="Clip"/> passes
/// <paramref name="Seconds"/>, in the attack variant <paramref name="Attack"/> alone when it names one.</summary>
public sealed record ClipSound(string Clip, float Seconds, string Sfx, float Volume, float Pitch, int? Attack);
