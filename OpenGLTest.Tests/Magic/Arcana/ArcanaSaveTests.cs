using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana;

/// <summary>
/// The arcana's save forms: a staff's circles ride its tool save beside today's binding, a staff the circle no longer fits
/// drops it, a player's study rides <c>player.json</c> on a server as in singleplayer, and with no circle bound the
/// inventory's wire form is the same as before the arcana existed.
/// </summary>
public sealed class ArcanaSaveTests
{
    public ArcanaSaveTests() => TestContent.EnsureLoaded();

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    private static StaffItem Staff(string name) => (StaffItem)ItemRegistry.TryGet(ContentRegistry.ItemIds[name])!;

    private static ItemStack Held(Inventory inventory, ushort id) =>
        inventory.GetToolStack(inventory.ToolEntries().First(t => t.ItemId == id).InstanceId)!;

    [Fact]
    public void AStaffsCirclesRoundTripBesideItsBoundSpells()
    {
        var staff = Staff("crystal_staff");
        var source = Inventory.Empty();
        Assert.True(source.Add(staff.Id));
        var stack = Held(source, staff.Id);
        var spells = new StaffComponent([null, null], 1);
        stack.Set(spells);
        var circle = SpellCircle.Of(Catalog.Base[0], 2).With(1, new ArcanaOrb(Catalog.Fused[0])).With(3, new ArcanaOrb(Catalog.Base[5]));
        var circles = default(StaffCirclesComponent).With(2, circle);
        stack.Set(circles);

        var bytes = PlayerSaveCodec.ToBytes(new PlayerSaveData { Inventory = source.Export() });
        var restored = Inventory.Empty();
        restored.Import(PlayerSaveCodec.TryParse(bytes)!.Inventory!);
        var back = Held(restored, staff.Id);
        Assert.Equal(circles, back.Get<StaffCirclesComponent>());
        Assert.Equal(circle, back.Get<StaffCirclesComponent>().CircleAt(2));
        Assert.Equal(spells.Selected, back.Get<StaffComponent>().Selected);
    }

    [Fact]
    public void ACircleTheStaffCannotHoldIsDroppedOnLoad()
    {
        var staff = Staff("wooden_staff");
        var force = Catalog.Base.First(a => a.Group == AspectGroup.Force);
        var tool = new PlayerSaveData.ToolData
        {
            InstanceId = 1,
            Name = SaveNames.NameOf(staff.Id),
            Staff = new PlayerSaveData.StaffData
            {
                Circles = [SpellCircle.Of(force).ToText(), null, SpellCircle.Of(Catalog.Base[0]).ToText(), "fire:quartz,_,_,_"],
            },
        };
        var dropped = new List<string>();
        var stack = InventorySaveCodec.ImportInstance(1, tool, dropped)!;
        Assert.Equal(0, stack.Get<StaffCirclesComponent>().BoundCount);
        Assert.Equal(3, dropped.Count);
    }

    [Fact]
    public void WithNoCircleBoundTheInventorysWireFormCarriesNoArcanaField()
    {
        var inventory = Inventory.Empty();
        foreach (var staff in ItemRegistry.All.OfType<StaffItem>()) inventory.Add(staff.Id);
        var json = Encoding.UTF8.GetString(InventoryNetCodec.Encode(inventory.Export()));
        Assert.DoesNotContain("\"Circles\"", json);
        Assert.DoesNotContain("\"Orb\"", json);
        Assert.DoesNotContain("Arcana", json);
    }

    [Fact]
    public void AGasFillOnlyRestoresOnAPartlyFilledOrb()
    {
        var item = ItemRegistry.All.OfType<StaffItem>().First();
        var stack = new ItemStack(1, item);
        Assert.Null(ArcanaStackCodec.ExportFill(stack));
        var dropped = new List<string>();
        ArcanaStackCodec.ImportFill(stack, new PlayerSaveData.OrbFillData { Aspect = Catalog.Base[0].Id, Amount = 5 }, dropped);
        Assert.False(stack.Has<OrbFillComponent>());
        Assert.Single(dropped);
    }

    [Fact]
    public void EveryArcanaComponentIsCoveredByTheCodec()
    {
        Assert.Contains(typeof(StaffCirclesComponent), InventorySaveCodec.HandledComponentTypes);
        Assert.Contains(typeof(OrbFillComponent), InventorySaveCodec.HandledComponentTypes);
    }

    [Fact]
    public void AServerPlayersStudyRidesItsSave()
    {
        var player = new ServerPlayer(1, "scholar", Vector3.Zero);
        player.Restore(null, allowCreative: false);
        foreach (var key in VoxelEngine.Tests.Content.Arcana.ArcanaCoverageReport.Keys().Take(60))
            player.Inventory.Arcana.Scan(key);
        Assert.True(CircleCompiler.TryCompile(SpellCircle.Of(Catalog.Base[0]), out var reading, out _));
        player.Inventory.Arcana.Discover(reading);
        player.Inventory.Arcana.Rename(reading.Key, "Spark");

        var bytes = PlayerSaveCodec.ToBytes(player.Capture());
        var restored = new ServerPlayer(2, "scholar", Vector3.Zero);
        restored.Restore(PlayerSaveCodec.TryParse(bytes), allowCreative: false);

        var (a, b) = (player.Inventory.Arcana, restored.Inventory.Arcana);
        Assert.NotEmpty(a.Scanned);
        Assert.Equal(a.Scanned.Order(), b.Scanned.Order());
        Assert.All(Catalog.All, aspect => Assert.Equal(a.Knows(aspect, 1), b.Knows(aspect, 1)));
        Assert.Equal("Spark", b.NameOf(reading.Key));
    }
}
