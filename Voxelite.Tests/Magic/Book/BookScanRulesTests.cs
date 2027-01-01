using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Book;
using VoxelEngine.Networking;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Magic.Book;

/// <summary>The Codex Arcana's scan rules (<see cref="BookScanRules"/>, <see cref="ScanProgress"/>).</summary>
public sealed class BookScanRulesTests
{
    public BookScanRulesTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;
    private static ushort Dirt => ContentRegistry.RequireBlock("dirt").Id;
    private static ushort Book => ContentRegistry.ItemIds["codex_arcana"];

    internal static void HoldBook(Inventory inventory)
    {
        Assert.True(inventory.Add(Book));
        for (var slot = 0; slot < Inventory.SlotCount && !HeldBook.IsHeld(inventory); slot++) inventory.Select(slot);
        Assert.True(HeldBook.IsHeld(inventory));
    }

    [Fact]
    public void AScanIntentSurvivesTheWireForEveryKindOfThing()
    {
        var eye = new Vector3(1.5f, 20.25f, -3.5f);
        var aim = Vector3.Normalize(new Vector3(0.3f, -0.5f, 0.8f));
        ScanTarget[] targets =
        [
            ScanTarget.Block(Stone, -40, 12, 7)!.Value,
            new ScanTarget(ScanTargetKind.Mob, ArcanaThings.Mob("deer")),
            ScanTarget.Moment(Moments.Order[^1])!.Value,
            ScanTarget.Item(Dirt)!.Value,
        ];
        foreach (var target in targets)
        foreach (var complete in new[] { false, true })
        {
            if (target.Kind == ScanTargetKind.Item && !complete) continue;
            var sent = WorldIntent.Scan(eye, aim, target, complete);
            using var writer = new PacketWriter(NetMessage.WorldIntent);
            WorldIntentCodec.Write(writer, 7, sent);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.WorldIntent, reader.Message);
            var read = WorldIntentCodec.Read(reader, out var seq);
            Assert.Equal(7, seq);
            Assert.Equal(sent.Kind, read.Kind);
            Assert.Equal((ScanTargetKind)sent.Slot, (ScanTargetKind)read.Slot);
            if (target.Kind == ScanTargetKind.Block) Assert.Equal((target.X, target.Y, target.Z), (read.X, read.Y, read.Z));
            if (target.Kind is ScanTargetKind.Moment or ScanTargetKind.Item) Assert.Equal(target.Id, read.Recipe);
        }
    }

    [Fact]
    public void AStudySurvivesTheWireAndThePlayerSave()
    {
        var inventory = Inventory.Empty();
        var thing = ArcanaThings.Of(Stone)!;
        inventory.Arcana.Scan(thing);
        inventory.Arcana.Scan(ArcanaThings.Of(Dirt)!);

        var overWire = Inventory.Empty();
        overWire.Arcana.Import(ArcanaStudyCodec.Decode(ArcanaStudyCodec.Encode(inventory.Arcana.Export())));
        Assert.Equal(inventory.Arcana.Scanned, overWire.Arcana.Scanned);
        Assert.Equal(ScanVerdict.AlreadyScanned, overWire.Arcana.Judge(thing).Verdict);

        var bytes = VoxelEngine.Saves.PlayerSaveCodec.ToBytes(new VoxelEngine.Saves.PlayerSaveData { Arcana = inventory.Arcana.Export() });
        var restored = Inventory.Empty();
        restored.Arcana.Import(VoxelEngine.Saves.PlayerSaveCodec.TryParse(bytes)!.Arcana);
        Assert.Equal(inventory.Arcana.Scanned, restored.Arcana.Scanned);
        foreach (var aspect in ArcanaRegistry.Catalog.Base)
            Assert.Equal(inventory.Arcana.Progress(aspect, 1), restored.Arcana.Progress(aspect, 1));
    }
}
