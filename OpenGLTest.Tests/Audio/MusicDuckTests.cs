using VoxelEngine.Audio;
using Xunit;

namespace VoxelEngine.Tests.Audio;

/// <summary>The ambience gives way to music (<see cref="MusicDuck"/>): it fades to silence, stays there and comes back, without
/// a jump and at the same pace whatever the frame rate.</summary>
public sealed class MusicDuckTests
{
    private const float Frame = 1f / 60f;

    private static void Run(MusicDuck duck, bool music, float seconds, float frame = Frame)
    {
        for (var t = 0f; t < seconds; t += frame) duck.Update(music, frame);
    }

    [Fact]
    public void TheAmbienceIsWholeWithoutMusicAndSilentUnderIt()
    {
        var duck = new MusicDuck();
        Assert.Equal(1f, duck.Level);
        Run(duck, music: false, 5f);
        Assert.Equal(1f, duck.Level);

        Run(duck, music: true, AudioConfig.MusicDuckOutSeconds + Frame);
        Assert.True(duck.MusicPlays);
        Assert.Equal(0f, duck.Level);
        Run(duck, music: true, 60f);
        Assert.Equal(0f, duck.Level);

        Run(duck, music: false, AudioConfig.MusicDuckInSeconds + Frame);
        Assert.False(duck.MusicPlays);
        Assert.Equal(1f, duck.Level);
    }

    [Fact]
    public void ItFadesWithoutAJumpEvenWhenTheMusicBreaksOffMidway()
    {
        var duck = new MusicDuck();
        var last = duck.Level;
        for (var i = 0; i < 600; i++)
        {
            // Music that comes and goes every half second
            duck.Update(i / 30 % 2 == 0, Frame);
            Assert.InRange(duck.Level, 0f, 1f);
            Assert.True(System.MathF.Abs(duck.Level - last) < 0.05f, $"{last} to {duck.Level}");
            last = duck.Level;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheFadeTakesAsLongAtAnyFrameRate(bool music)
    {
        MusicDuck Start()
        {
            var duck = new MusicDuck();
            if (!music) Run(duck, music: true, AudioConfig.MusicDuckOutSeconds + 1f);
            return duck;
        }
        var (slow, fast) = (Start(), Start());
        for (var i = 0; i < 10; i++) slow.Update(music, 0.1f);
        for (var i = 0; i < 200; i++) fast.Update(music, 0.005f);
        Assert.InRange(slow.Level, 0.01f, 0.99f);
        Assert.Equal(slow.Level, fast.Level, 3);
    }
}
