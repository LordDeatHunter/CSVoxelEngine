using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Voices;

namespace VoxelEngine.Content;

/// <summary>Compiles an entity's <c>voice</c> object (<see cref="VoiceDefinition"/>). A wrong number, or a clip or event the
/// model does not have, refuses the entity; a sound group without clips warns and that part stays silent.</summary>
internal static class VoiceParser
{
    /// <summary>The voice of the entity file at <paramref name="path"/>, whose clips are <paramref name="clips"/>, or null
    /// when it names none.</summary>
    internal static EntityVoice? Parse(VoiceDefinition? voice, IReadOnlyList<AnimationClip> clips, string path)
    {
        if (voice == null) return null;
        var idle = voice.Idle is { } call && Known(call.Sfx, "idle", path) is { } callSfx
            ? new IdleCall(callSfx, Every(call.Every, path).Min, Every(call.Every, path).Max, Range(call.Range, "idle", path),
                Volume(call.Volume, "idle", path))
            : null;
        var hum = voice.Hum is { } loop && Known(loop.Sfx, "hum", path) is { } humSfx
            ? new VoiceHum(humSfx, Range(loop.Range, "hum", path), Volume(loop.Volume, "hum", path))
            : null;
        var wings = voice.Wings is { } beat ? WingsOf(beat, path) : null;
        var sounds = new List<ClipSound>();
        foreach (var (name, played) in voice.Clips ?? [])
            foreach (var clip in played)
                if (Known(clip.Sfx, $"clips.{name}", path) is { } sfx)
                    sounds.Add(new ClipSound(name, SecondsOf(name, clip, clips, path), sfx, Volume(clip.Volume, $"clips.{name}", path),
                        Pitch(clip.Pitch, $"clips.{name}", path), clip.Attack));
        return new EntityVoice(idle, hum, wings, sounds);
    }

    private static VoiceWings? WingsOf(VoiceDefinition.WingsDefinition beat, string path)
    {
        if (Known(beat.Sfx, "wings", path) is not { } sfx) return null;
        if (beat.Pitch is not [var hover, var dash])
            throw new InvalidOperationException($"Entity '{path}' needs voice.wings.pitch as [hovering, dashing].");
        var volume = Volume(beat.Volume, "wings", path);
        return new VoiceWings(sfx, beat.ChaseSfx == null ? sfx : Known(beat.ChaseSfx, "wings", path) ?? sfx, Range(beat.Range, "wings", path),
            volume, beat.ChaseVolume == null ? volume : Volume(beat.ChaseVolume, "wings", path), Pitch(hover, "wings", path),
            Pitch(dash, "wings", path));
    }

    private static float SecondsOf(string name, VoiceDefinition.ClipDefinition sound, IReadOnlyList<AnimationClip> clips, string path)
    {
        var clip = clips.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))
                   ?? throw new InvalidOperationException($"Entity '{path}' has voice.clips.{name}, but its model has no such clip.");
        var from = 0f;
        if (sound.Event is { } named)
        {
            var at = clip.Events.Where(e => string.Equals(e.Name, named, StringComparison.OrdinalIgnoreCase)).Select(e => (float?)e.Time).FirstOrDefault();
            from = at ?? throw new InvalidOperationException($"Entity '{path}' has voice.clips.{name}.event '{named}', which the clip does not raise.");
        }
        var seconds = from + (sound.At ?? 0f);
        if (!(seconds >= 0f && seconds < clip.Length))
            throw new InvalidOperationException($"Entity '{path}' has voice.clips.{name} at {seconds} s; the clip runs from 0 to {clip.Length} s.");
        return seconds;
    }

    private static string? Known(string? sfx, string part, string path)
    {
        if (string.IsNullOrWhiteSpace(sfx))
            throw new InvalidOperationException($"Entity '{path}' has voice.{part} without an sfx.");
        if (ContentRegistry.SfxGroups.ContainsKey(sfx)) return sfx;
        Log.Warn($"Entity '{path}' names voice.{part} group '{sfx}', which has no .wav files under assets/sfx; it stays silent.");
        return null;
    }

    private static (float Min, float Max) Every(float[]? every, string path) => every is [> 0f and var min, var max] && max >= min
        ? (min, max)
        : throw new InvalidOperationException($"Entity '{path}' needs voice.idle.every as [shortest, longest] seconds, both above 0.");

    private static float Range(float? range, string part, string path) => range is > AudioConfig.SfxFullVolumeBlocks and <= AudioConfig.SfxRangeBlocks
        ? range.Value
        : throw new InvalidOperationException($"Entity '{path}' needs voice.{part}.range above {AudioConfig.SfxFullVolumeBlocks} and at most {AudioConfig.SfxRangeBlocks} blocks.");

    private static float Volume(float? volume, string part, string path) => volume switch
    {
        null => 1f,
        > 0f and <= 1f => volume.Value,
        _ => throw new InvalidOperationException($"Entity '{path}' has voice.{part}.volume {volume}; expected above 0 and at most 1."),
    };

    private static float Pitch(float? pitch, string part, string path) => pitch switch
    {
        null => 1f,
        >= AudioConfig.VoiceMinPitch and <= AudioConfig.VoiceMaxPitch => pitch.Value,
        _ => throw new InvalidOperationException(
            $"Entity '{path}' has voice.{part}.pitch {pitch}; expected {AudioConfig.VoiceMinPitch} to {AudioConfig.VoiceMaxPitch}."),
    };
}
