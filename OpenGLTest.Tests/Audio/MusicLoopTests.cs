using System;
using System.IO;
using VoxelEngine.Audio;
using VoxelEngine.Entities;
using Xunit;

namespace VoxelEngine.Tests.Audio;

/// <summary>A boss's music loops without a seam, comes and goes without a click, and a track that cannot play is left out.</summary>
public sealed class MusicLoopTests
{
    private const int Rate = SfxMixer.SampleRate;

    // A tone whose period does not divide a second, so that a jump to any other moment shows
    private static short[] Tone(double seconds, int silence = 0)
    {
        var samples = new short[(int)(seconds * Rate) * 2];
        for (var i = silence * 2; i < samples.Length; i++)
            samples[i] = (short)(12000 * Math.Sin((i / 2 - silence) * Math.Tau * 100 / Rate));
        return samples;
    }

    private static float LargestStep(MusicLoop loop, double seconds)
    {
        var buffer = new float[1764];
        float last = 0f, largest = 0f;
        for (var read = 0; read < seconds * Rate * 2; read += buffer.Length)
        {
            loop.Read(buffer, 0, buffer.Length);
            for (var i = 0; i < buffer.Length; i += 2)
            {
                largest = MathF.Max(largest, MathF.Abs(buffer[i] - last));
                last = buffer[i];
            }
        }
        return largest;
    }

    [Fact]
    public void ItsRoundsJoinWhateverSilenceTheFileStartsWith()
    {
        // A loop of whole periods, then on past its end, behind an encoder's silence
        const double loopSeconds = 1.0;
        var seam = LargestStep(new MusicLoop(Tone(loopSeconds + 0.6, silence: 1105), loopSeconds) { Target = 1f }, 5);
        var straight = LargestStep(new MusicLoop(Tone(6), 5.5) { Target = 1f }, 5);
        Assert.Equal(straight, seam, 0.002f);
    }

    [Fact]
    public void ItFadesInAndOutAndIsSilentOnlyThen()
    {
        var loop = new MusicLoop(Tone(2), 1.0);
        Assert.True(loop.IsSilent);
        loop.Target = 1f;
        var step = LargestStep(loop, AudioConfig.MusicFadeInSeconds + 0.5);
        Assert.False(loop.IsSilent);
        loop.Target = 0f;
        Assert.False(loop.IsSilent);
        Assert.True(LargestStep(loop, 0.1) <= step + 0.5f);
        LargestStep(loop, AudioConfig.MusicFadeOutSeconds + 0.2);
        Assert.True(loop.IsSilent);
        Assert.Equal(0f, LargestStep(loop, 0.1));
    }

    [Fact]
    public void EveryShippedTrackIsSomeBosssAndRunsOnPastItsLoop()
    {
        TestContent.EnsureLoaded();
        var tracks = MusicLibrary.Scan(Path.Combine(TestContent.FindAssetsRoot(), "sfx"));
        Assert.NotEmpty(tracks);
        Assert.All(tracks, track =>
        {
            Assert.Contains(EntityRegistry.ByName.Values, type => type.Music == track.Key);
            // Shorter, it would go round whole, with the encoder's silence in the middle of the music
            var seconds = AmbienceManager.Decode(track.Value.Path).Length / (double)(SfxMixer.SampleRate * SfxMixer.Channels);
            Assert.True(seconds > track.Value.LoopSeconds + AudioConfig.MusicLoopLeadSeconds, track.Key);
        });
    }

    [Fact]
    public void ATrackWithoutAFileOrALengthIsLeftOut()
    {
        var root = Directory.CreateTempSubdirectory("voxel-music").FullName;
        try
        {
            Assert.Empty(MusicLibrary.Scan(root));
            var folder = Directory.CreateDirectory(Path.Combine(root, AudioConfig.MusicFolder)).FullName;
            File.WriteAllText(Path.Combine(folder, "good.mp3"), "");
            File.WriteAllText(Path.Combine(folder, "endless.mp3"), "");
            File.WriteAllText(Path.Combine(folder, AudioConfig.MusicManifest),
                """{ "good": { "loopMs": 1500 }, "endless": { "loopMs": 0 }, "missing": { "loopMs": 1500 } }""");
            var track = Assert.Single(MusicLibrary.Scan(root));
            Assert.Equal(("good", 1.5), (track.Key, track.Value.LoopSeconds));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
