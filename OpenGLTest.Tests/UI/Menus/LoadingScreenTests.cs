using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus;

public sealed class LoadingScreenTests
{
    private const float Dt = 1f / 60f;

    [Fact]
    public void CompletionFillsTheBarThenRevealsTheGame()
    {
        var fresh = new LoadingScreenView();
        Assert.True(fresh.IsFinished);

        var view = new LoadingScreenView();
        view.Begin(LoadingScreenKind.Loading, "w", "c", "picture.png");
        Assert.False(view.IsFinished);
        Assert.Equal("picture.png", view.BackdropPath);

        view.Update(0.4f, complete: true, 0f);
        Assert.Equal(1f, view.ShownProgress);
        Assert.True(view.Complete);
        Assert.Equal(0f, view.RevealProgress);
        Assert.Equal(1f, view.CardAlpha);
        Assert.False(view.IsFinished);

        var previous = 0f;
        for (var i = 0; i < 600 && !view.IsFinished; i++)
        {
            view.Update(1f, true, Dt);
            Assert.True(view.RevealProgress >= previous);
            previous = view.RevealProgress;
        }
        Assert.True(view.IsFinished);
        Assert.Equal(1f, view.RevealProgress);
        Assert.Equal(0f, view.CardAlpha);

        view.Begin(LoadingScreenKind.Saving, "w", "c", null);
        Assert.False(view.IsFinished);
        Assert.False(view.Complete);
        Assert.False(view.IsRevealing);
        Assert.Equal(0f, view.ShownProgress);
        Assert.Equal(0f, view.RevealProgress);
        Assert.Null(view.BackdropPath);

        // A save has no reveal: it ends at once
        view.Finish();
        Assert.True(view.IsFinished);
        Assert.False(view.IsRevealing);
    }
}
