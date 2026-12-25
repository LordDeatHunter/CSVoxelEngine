using System;
using System.IO;
using VoxelEngine.Audio;
using Xunit;

namespace VoxelEngine.Tests.Audio;

public sealed class AmbienceTests
{
    private const float Frame = 1f / 60f;

    [Fact]
    public void NoClipStartsUnderground()
    {
        var scheduler = new AmbienceScheduler(new Random(1));
        for (var i = 0; i < 60 * 600; i++)
            Assert.False(scheduler.Tick(Frame, 1f, 0f, musicPlays: false, out _));
    }

    [Fact]
    public void NoClipStartsUnderMusicAndTheNextComesSoonAfterIt()
    {
        var scheduler = new AmbienceScheduler(new Random(5));
        for (var i = 0; i < 60 * 600; i++)
            Assert.False(scheduler.Tick(Frame, 1f, 1f, musicPlays: true, out _));

        var seconds = 0f;
        while (!scheduler.Tick(Frame, 1f, 1f, musicPlays: false, out _))
            seconds += Frame;
        Assert.True(seconds <= AudioConfig.AmbienceRetrySeconds + Frame, $"waited {seconds} s");
    }

    [Fact]
    public void AClipStillPlayingWhenTheMusicEndsIsNotOverlaidByAnother()
    {
        const float clip = 40f, music = 15f;
        var scheduler = new AmbienceScheduler(new Random(6));
        scheduler.Started(clip, night: false);
        var seconds = 0f;
        while (!scheduler.Tick(Frame, 1f, 1f, musicPlays: seconds < music, out _))
            seconds += Frame;
        // The clip ran on unheard, so the next one is due by its end and no earlier than their fades overlap
        Assert.True(seconds >= clip + AudioConfig.DayAmbienceGapMinSeconds - 1f, $"the next clip came after {seconds} s");
    }

    [Fact]
    public void ClipsKeepComingInTheOpen()
    {
        var scheduler = new AmbienceScheduler(new Random(2));
        var starts = 0;
        for (var i = 0; i < 60 * 600; i++)
        {
            if (!scheduler.Tick(Frame, 1f, 1f, musicPlays: false, out var night)) continue;
            starts++;
            scheduler.Started(5f, night);
        }
        Assert.True(starts > 10, $"{starts} clips in ten minutes");
    }

    [Fact]
    public void SteppingOutOfACaveBringsTheAmbienceBackSoon()
    {
        var scheduler = new AmbienceScheduler(new Random(3));
        for (var i = 0; i < 60 * 120; i++)
            scheduler.Tick(Frame, 1f, 0f, musicPlays: false, out _);

        var seconds = 0f;
        while (!scheduler.Tick(Frame, 1f, 1f, musicPlays: false, out _))
            seconds += Frame;
        Assert.True(seconds <= AudioConfig.AmbienceRetrySeconds + Frame, $"waited {seconds} s");
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.5f)]
    [InlineData(0.999f)]
    public void FullDayPicksDayAndFullNightPicksNight(float roll)
    {
        Assert.False(AmbienceScheduler.IsNightPick(1f, roll));
        Assert.True(AmbienceScheduler.IsNightPick(0f, roll));
    }

    [Fact]
    public void DuskMixesBothPools()
    {
        Assert.False(AmbienceScheduler.IsNightPick(0.5f, 0.25f));
        Assert.True(AmbienceScheduler.IsNightPick(0.5f, 0.75f));
    }

    [Fact]
    public void PickNeverRepeatsThePreviousClip()
    {
        var random = new Random(4);
        var previous = -1;
        var seen = new bool[5];
        for (var i = 0; i < 500; i++)
        {
            var pick = AmbienceScheduler.PickClip(seen.Length, previous, random);
            Assert.NotEqual(previous, pick);
            Assert.InRange(pick, 0, seen.Length - 1);
            seen[pick] = true;
            previous = pick;
        }
        Assert.All(seen, Assert.True);
        Assert.Equal(0, AmbienceScheduler.PickClip(1, 0, random));
    }

    [Fact]
    public void OutdoorShareFadesUndergroundAndUnderWater()
    {
        Assert.Equal(1f, AmbienceManager.OutdoorShare(1f, 0f));
        Assert.Equal(0f, AmbienceManager.OutdoorShare(0f, 0f));
        Assert.Equal(0f, AmbienceManager.OutdoorShare(1f, 1f));
        Assert.InRange(AmbienceManager.OutdoorShare(0.5f, 0.5f), 0.01f, 0.99f);
    }

    [Fact]
    public void MissingClipsDisableGracefully()
    {
        using var ambience = new AmbienceManager("no-such-ambience-root");
        Assert.False(ambience.Enabled);
        ambience.Update(1f, 1f, 0f, new MusicDuck(), Frame);
        Assert.Equal(0f, ambience.Volume);
    }

    [Theory]
    [InlineData("day")]
    [InlineData("night")]
    public void ShippedClipsDecodeWithoutOsCodecs(string folder)
    {
        // The configured root is relative to the game's working directory, whose assets/ the fixture finds
        var root = Path.Combine(TestContent.FindAssetsRoot(), AudioConfig.AmbienceRoot["assets/".Length..]);
        var paths = AmbienceManager.ClipPaths(Path.Combine(root, folder));
        Assert.NotEmpty(paths);
        foreach (var path in paths)
        {
            // A few seconds prove the format and the decoder; the whole clip only costs time
            var samples = AmbienceManager.Decode(path, maxSamples: 4 * SfxMixer.SampleRate * SfxMixer.Channels);
            Assert.True(samples.Length % 2 == 0, path);
            Assert.Contains(samples, s => s != 0);
        }
    }
}
