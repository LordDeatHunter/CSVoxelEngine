using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus;

public sealed class RespawnPromptTests
{
    private static RespawnPrompt DeadFor(float seconds)
    {
        var prompt = new RespawnPrompt();
        prompt.Update(seconds, dead: true);
        return prompt;
    }

    [Fact]
    public void ARespawnCannotBeAskedForWhileAliveOrBeforeTheScreenShows()
    {
        var alive = new RespawnPrompt();
        alive.Update(10f, dead: false);
        Assert.False(alive.Request());

        var early = DeadFor(RespawnPrompt.DelaySeconds * 0.5f);
        Assert.False(early.Request());
        Assert.False(early.Requested);
    }

    [Fact]
    public void AskingCountsOncePerDeathAndComingBackClearsIt()
    {
        var prompt = DeadFor(RespawnPrompt.DelaySeconds);
        Assert.True(prompt.Request());
        Assert.True(prompt.Requested);
        Assert.False(prompt.Request());

        prompt.Update(0.1f, dead: false);
        Assert.False(prompt.Requested);
        Assert.False(prompt.IsShowing);

        // The next death starts from zero
        prompt.Update(RespawnPrompt.DelaySeconds * 0.5f, dead: true);
        Assert.False(prompt.IsShowing);
    }
}
