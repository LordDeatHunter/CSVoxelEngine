using System.Numerics;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Riding;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Riding;

/// <summary>
/// The mount's HUD card: on every canvas a window and GUI scale can give, it stays on screen, inside the hotbar's band
/// (so above it nothing the player's own vitals, the toasts or the chat use moves), clear of the offhand slot and the
/// hotbar, and its icon, name and two bars stay inside it without touching each other.
/// </summary>
public sealed class MountCardLayoutTests
{
    // The windows the settings offer, at every GUI scale that fits, and a wide and a tall odd one
    public static TheoryData<float, float> Canvases()
    {
        var data = new TheoryData<float, float>();
        foreach (var (w, h) in GameSettings.Resolutions)
        foreach (var scale in GameSettings.GuiScales)
        {
            var window = new Vector2(w, h);
            var canvas = UiCanvas.CanvasSizeFor(window,
                UiCanvas.EffectiveScale(scale, window, UiCanvas.ReferenceSize));
            data.Add(canvas.X, canvas.Y);
        }
        data.Add(3440f, 1080f);
        data.Add(1920f, 1600f);
        return data;
    }

    private static float Left(UiRect r) => r.Center.X - r.Size.X * 0.5f;
    private static float Right(UiRect r) => r.Center.X + r.Size.X * 0.5f;
    private static float Top(UiRect r) => r.Center.Y - r.Size.Y * 0.5f;
    private static float Bottom(UiRect r) => r.Center.Y + r.Size.Y * 0.5f;

    [Theory]
    [MemberData(nameof(Canvases))]
    public void TheCardStaysOnScreenInTheHotbarBandAndClearOfEverySlot(float width, float height)
    {
        var screen = new Vector2(width, height);
        var card = MountCardLayout.Card(screen);

        Assert.True(card.Size.X > 0f);
        Assert.True(Left(card) >= 0f && Right(card) <= width && Bottom(card) <= height);
        // In the hotbar's band: nothing above the hotbar's top is covered
        Assert.True(Top(card) >= HotbarLayout.Top(screen) - 1e-3f);

        var offhand = HotbarLayout.SlotCenter(Inventory.OffhandIndex, screen);
        Assert.True(Right(card) < offhand.X - HotbarLayout.SlotSize * 0.5f, "the card covers the offhand slot");
        for (var slot = 0; slot < Inventory.SlotCount; slot++)
            Assert.True(Right(card) < HotbarLayout.SlotCenter(slot, screen).X - HotbarLayout.SlotSize * 0.5f);
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void TheIconNameAndBarsSitInsideTheCardWithoutTouching(float width, float height)
    {
        var card = MountCardLayout.Card(new Vector2(width, height));
        var icon = MountCardLayout.Icon(card);
        var (left, columnWidth) = MountCardLayout.Column(card);
        var (health, stamina) = MountCardLayout.BarCenters(card);
        var name = MountCardLayout.NameCenterY(card);

        Assert.True(Left(icon) >= Left(card) && Top(icon) >= Top(card) && Bottom(icon) <= Bottom(card));
        Assert.True(left >= Right(icon), "the bars run under the icon");
        Assert.True(columnWidth > 0f && left + columnWidth <= Right(card));
        Assert.True(Top(card) < name && name < health - MountCardLayout.HealthBarHeight * 0.5f, "the name sits on the bars");
        Assert.True(health + MountCardLayout.HealthBarHeight * 0.5f <= stamina - MountCardLayout.StaminaBarHeight * 0.5f,
            "the two bars overlap");
        Assert.True(stamina + MountCardLayout.StaminaBarHeight * 0.5f <= Bottom(card));
    }
}
