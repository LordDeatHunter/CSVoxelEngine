using System;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Player;
using VoxelEngine.UI.Hud;
using Xunit;

namespace VoxelEngine.Tests.Magic;

/// <summary>
/// Why a cast did not start is told once a hold: a held button repeats its refused click many times a second, and only
/// the first refusal of the hold reaches the toast line; letting go lets the next hold be told; a cast or a pause
/// between casts is never told.
/// </summary>
[Collection("Worldgen seed")]
public sealed class CastRefusalNoticeTests : IDisposable
{
    private World? _world;

    public void Dispose()
    {
        _world?.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    [Fact]
    public void AClientWhoseMirroredPoolCannotPayIsToldWhyOnceAHold()
    {
        // A client predicts the server's verdict from its mirrored pool, so it tells the same as singleplayer
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        _world.ClientMirror.ApplyNetworkHealth(PlayerHealth.MaxHealth);
        _world.ClientMirror.ApplyNetworkMana(0, 100);
        StaffFixture.Hold(_world.Inventory, "crystal_staff", out _, out _);
        Assert.True(SpellCircle.TryParse("water:_,_,_,_", out var circle));
        Assert.Equal(CircleVerdict.Ok, HeldCircles.TryBind(_world.Inventory, 0, circle, creative: true));

        _world.RightClick.SetUseHeld(true);
        _world.RightClick.TryUseSelected(World.InteractionReach);
        Assert.Equal(CastRefusalNotice.TextOf(CastVerdict.NoMana), _world.Toast.Text);
        _world.Toast.Show("");
        _world.RightClick.TryUseSelected(World.InteractionReach);
        Assert.Equal("", _world.Toast.Text);
        _world.RightClick.SetUseHeld(false);
        _world.RightClick.SetUseHeld(true);
        _world.RightClick.TryUseSelected(World.InteractionReach);
        Assert.Equal(CastRefusalNotice.TextOf(CastVerdict.NoMana), _world.Toast.Text);
    }

    [Fact]
    public void ARefusalIsToldOnceAHoldAndAgainAfterLettingGo()
    {
        var notice = new CastRefusalNotice();
        var toast = new HudToast();
        Assert.True(notice.Refused(CastVerdict.NoMana, toast));
        Assert.Equal(CastRefusalNotice.TextOf(CastVerdict.NoMana), toast.Text);
        for (var i = 0; i < 10; i++) Assert.False(notice.Refused(CastVerdict.NoMana, toast));
        Assert.False(notice.Tell(CastRefusalNotice.SpellTableText, toast));
        notice.ButtonUp();
        Assert.True(notice.Tell(CastRefusalNotice.SpellTableText, toast));
        Assert.Equal(CastRefusalNotice.SpellTableText, toast.Text);
    }

    [Fact]
    public void EveryRefusalAPlayerCanFixHasWordsAndACastHasNone()
    {
        foreach (var verdict in new[] { CastVerdict.NoMana, CastVerdict.NoHealth, CastVerdict.InvalidRecipe })
            Assert.False(string.IsNullOrWhiteSpace(CastRefusalNotice.TextOf(verdict)));
        var notice = new CastRefusalNotice();
        var toast = new HudToast();
        Assert.False(notice.Refused(CastVerdict.Cast, toast));
        Assert.False(notice.Refused(CastVerdict.Cooldown, toast));
        Assert.Equal("", toast.Text);
        // Words-less verdicts do not use up the hold's one line
        Assert.True(notice.Refused(CastVerdict.NoHealth, toast));
    }
}
