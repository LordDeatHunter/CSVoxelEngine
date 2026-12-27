using VoxelEngine.Content.Spells;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Magic;

/// <summary>
/// The cast judgement: every refusal leaves the mana and the pacing untouched, an accepted cast bills exactly
/// the compiled cost (nothing in creative, nothing when only predicting) and starts the cooldown.
/// </summary>
public sealed class CastRulesTests
{
    private const double Now = 50.0;

    public CastRulesTests() => TestContent.EnsureLoaded();

    private static CastVerdict Cast(PlayerContext player, int slot, CastPacing pacing, double now = Now,
        bool spend = true) =>
        CastRules.TryCast(player, slot, pacing, now, 0.0, spend, out _);

    // Asserts the refusal and that it spent nothing, then that the fixed-up cast at the same moment goes
    // through, which it could not if the refusal had marked the pacing
    private static void AssertRefusedUntouched(PlayerContext player, int slot, CastPacing pacing,
        CastVerdict expected)
    {
        var mana = player.Health!.Mana.Current;
        Assert.Equal(expected, Cast(player, slot, pacing));
        Assert.Equal(mana, player.Health.Mana.Current);
    }

    private static PlayerContext BoundPlayer(out StaffItemSetup setup)
    {
        var inventory = StaffFixture.Holding("wooden_staff", out var staff, out var stack);
        var stats = StaffFixture.Bind(staff, stack, 0, out var parts);
        setup = new StaffItemSetup(staff, stack, stats, parts);
        return StaffFixture.Player(inventory);
    }

    private readonly record struct StaffItemSetup(StaffItem Staff, ItemStack Stack, SpellStats Stats,
        SpellPart[] Parts);

    [Fact]
    public void AnAcceptedCastBillsExactlyTheCompiledCostAndStartsTheCooldown()
    {
        var player = BoundPlayer(out var setup);
        var pacing = new CastPacing();
        var before = player.Health!.Mana.Current;
        Assert.True(setup.Stats.Cost > 0f);

        Assert.Equal(CastVerdict.Cast, CastRules.TryCast(player, 0, pacing, Now, 0.0, spend: true, out var cast));
        Assert.Equal(before - setup.Stats.Cost, player.Health.Mana.Current, 4);
        Assert.Equal(setup.Stats, cast.Stats);
        Assert.Same(setup.Staff, cast.Staff);
        Assert.Equal(0, cast.Slot);
        Assert.Equal(player.Eye, cast.Eye);
        Assert.Equal(player.Forward, cast.Direction);

        // The cooldown refuses at once and spends nothing; once it has passed the next cast goes through
        AssertRefusedUntouched(player, 0, pacing, CastVerdict.Cooldown);
        Assert.Equal(CastVerdict.Cast, Cast(player, 0, pacing, Now + SpellConfig.CastCooldownSeconds));
    }

    [Fact]
    public void ACastTheManaCannotCoverIsRefused()
    {
        var player = BoundPlayer(out _);
        var mana = player.Health!.Mana;
        Assert.True(mana.TrySpend(mana.Current, creative: false));
        var pacing = new CastPacing();
        AssertRefusedUntouched(player, 0, pacing, CastVerdict.NoMana);

        mana.Refill();
        Assert.Equal(CastVerdict.Cast, Cast(player, 0, pacing));
    }

    [Fact]
    public void APredictionNeverSpendsButStillRefusesAShortPool()
    {
        var player = BoundPlayer(out _);
        var mana = player.Health!.Mana;
        var before = mana.Current;
        var pacing = new CastPacing();

        Assert.Equal(CastVerdict.Cast, Cast(player, 0, pacing, spend: false));
        Assert.Equal(before, mana.Current);
        Assert.Equal(CastVerdict.Cooldown, Cast(player, 0, pacing, spend: false));

        mana.TrySpend(mana.Current, creative: false);
        Assert.Equal(CastVerdict.NoMana, Cast(player, 0, new CastPacing(), spend: false));
        Assert.Equal(0f, mana.Current);
    }
}
