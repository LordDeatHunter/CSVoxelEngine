using VoxelEngine.Data;
using VoxelEngine.Player.Look;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>What a player's character is made of: how a look is saved, which style it shows and how its art is colored.</summary>
public sealed class PlayerLookTests
{
    public PlayerLookTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ALookSurvivesTheSettingsFile()
    {
        var look = PlayerLook.Default.With(LookSlot.Beard, "some_beard").With(LookColor.Hair, new Rgba(1, 2, 3))
            .With(LookColor.ShirtAccent, new Rgba(4, 5, 6)).With(BodyType.Female).WithBust(PlayerLook.MaxBust).With(LookSide.Left)
            .With(LookColor.LeftEye, new Rgba(7, 8, 9));

        Assert.Equal(look, PlayerLook.Load(look.Save()));
        foreach (var side in System.Enum.GetValues<LookSide>())
            Assert.Equal(side, PlayerLook.Load(look.WithClosedEye(side).Save()).ClosedEye);
        Assert.NotEqual(PlayerLook.Default, look);
    }

    [Fact]
    public void AnUnreadableLookKeepsWhatItCanAndTheDefaultsForTheRest()
    {
        var saved = PlayerLook.Default.With(LookColor.Skin, new Rgba(9, 9, 9)).Save();
        saved["hairColor"] = "chestnut";
        saved["shirt"] = new string('x', PlayerLook.MaxStyleLength + 1);
        saved["closedEye"] = "middle";
        saved.Remove("pants");

        Assert.Equal(PlayerLook.Default.With(LookColor.Skin, new Rgba(9, 9, 9)), PlayerLook.Load(saved));
    }
}
