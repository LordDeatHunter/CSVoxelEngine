using System;
using System.IO;
using VoxelEngine.Saves;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus;

public sealed class MainMenuControllerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly string _serverPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
    private readonly WorldStore _store;
    private readonly ServerStore _servers;
    private long _now = 1_000;

    public MainMenuControllerTests()
    {
        // A strictly advancing clock so the store's most-recent-first order is deterministic.
        _store = new WorldStore(_root) { Clock = () => _now++ };
        _servers = new ServerStore(_serverPath) { Clock = () => _now++ };
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
        if (File.Exists(_serverPath))
            File.Delete(_serverPath);
    }

    private MainMenuController NewController(Func<int>? random = null) =>
        new(_store, _servers, random ?? (() => throw new InvalidOperationException("no random seed expected")));

    private static void TypeText(MainMenuController controller, string text)
    {
        foreach (var c in text)
            controller.Type(c);
    }

    private static MainMenuHit Hit(MainMenuHitKind kind, int row = -1) => new(kind, row);

    [Fact]
    public void CreateWithEmptyFieldsMakesAWorldTheStoreNamed()
    {
        var controller = NewController(() => 4242);
        controller.Click(Hit(MainMenuHitKind.Start));
        controller.Click(Hit(MainMenuHitKind.Create));
        Assert.Equal(MainMenuPage.Create, controller.View.Page);
        Assert.Equal(MenuField.Name, controller.View.Focus);

        Assert.Equal(MainMenuAction.Play, controller.Click(Hit(MainMenuHitKind.Confirm)));
        var request = controller.TakePlayRequest();
        Assert.NotNull(request);
        Assert.True(controller.PlayRequestIsNew);
        Assert.Equal(WorldNames.Normalize(""), request!.Name);
        Assert.Equal(4242, request.Seed);
        Assert.Contains(_store.List(), w => w.Slug == request.Slug);

        Assert.Null(controller.TakePlayRequest());
    }

    [Fact]
    public void PlayOnARowRequestsThatExistingWorld()
    {
        _store.Create("One", 1);
        _store.Create("Two", 2);
        var controller = NewController();
        controller.OpenWorlds();

        Assert.Equal(MainMenuAction.Play, controller.Click(Hit(MainMenuHitKind.Play, 1)));
        var request = controller.TakePlayRequest()!;
        Assert.Equal(controller.View.Worlds[1].Slug, request.Slug);
        Assert.False(controller.PlayRequestIsNew);

        Assert.Equal(MainMenuAction.None, controller.Click(Hit(MainMenuHitKind.Play, 7)));
        Assert.Null(controller.PlayRequest);
    }

    [Fact]
    public void DeleteNeedsTheConfirmClick()
    {
        _store.Create("One", 1);
        _store.Create("Two", 2);
        var controller = NewController();
        controller.OpenWorlds();
        var before = _store.List().Count;

        controller.Click(Hit(MainMenuHitKind.Delete, 0));
        Assert.Equal(MainMenuPage.ConfirmDelete, controller.View.Page);
        controller.Key(MenuKey.Enter);
        Assert.Equal(MainMenuPage.ConfirmDelete, controller.View.Page);
        Assert.Equal(before, _store.List().Count);

        controller.Click(Hit(MainMenuHitKind.CancelDelete));
        Assert.Equal(MainMenuPage.Worlds, controller.View.Page);
        Assert.Equal(before, controller.View.Worlds.Count);
        Assert.Equal(before, _store.List().Count);

        controller.Click(Hit(MainMenuHitKind.Delete, 0));
        controller.Key(MenuKey.Escape);
        Assert.Equal(MainMenuPage.Worlds, controller.View.Page);
        Assert.Equal(before, _store.List().Count);

        var doomed = controller.View.Worlds[0].Slug;
        controller.Click(Hit(MainMenuHitKind.Delete, 0));
        controller.Click(Hit(MainMenuHitKind.ConfirmDelete));
        Assert.Equal(MainMenuPage.Worlds, controller.View.Page);
        Assert.Equal(before - 1, controller.View.Worlds.Count);
        Assert.DoesNotContain(_store.List(), w => w.Slug == doomed);
    }

    /// <summary>
    /// PLAY refuses a world written by another save format with a notice and no request, while a
    /// world at the current format plays; the refused row can still be edited and deleted.
    /// </summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void PlayRefusesAWorldOfAnotherSaveFormat(int versionOffset)
    {
        var controller = NewController();
        controller.OpenWorlds();
        var otherVersion = WorldStore.CurrentVersion + versionOffset;
        controller.View.Worlds.Add(new WorldInfo("old", "Old", 1, 0, 0, otherVersion, "old"));
        controller.View.Worlds.Add(new WorldInfo("new", "New", 2, 0, 0, WorldStore.CurrentVersion, "new"));

        Assert.Equal(MainMenuAction.None, controller.Click(Hit(MainMenuHitKind.Play, 0)));
        Assert.Null(controller.PlayRequest);
        Assert.NotNull(controller.View.Notice);
        Assert.Equal(MainMenuPage.Worlds, controller.View.Page);

        controller.Click(Hit(MainMenuHitKind.Delete, 0));
        Assert.Equal(MainMenuPage.ConfirmDelete, controller.View.Page);
        controller.Key(MenuKey.Escape);

        Assert.Equal(MainMenuAction.Play, controller.Click(Hit(MainMenuHitKind.Play, 1)));
        Assert.Equal("new", controller.TakePlayRequest()!.Slug);
    }

    [Fact]
    public void PlayAndHostRefuseUnknownSavedTerrainBeforeRequestingAWorld()
    {
        var created = _store.Create("Unknown terrain", 17);
        var path = Path.Combine(created.Directory, WorldStore.MetadataFileName);
        var original = """{"Name":"Unknown terrain","Seed":17,"Version":2,"terrain":99}""";
        File.WriteAllText(path, original);
        var controller = NewController();

        controller.OpenWorlds();
        Assert.Equal(MainMenuAction.None, controller.Click(Hit(MainMenuHitKind.Play, 0)));
        Assert.Null(controller.PlayRequest);
        Assert.Contains("terrain", controller.View.Notice!, StringComparison.OrdinalIgnoreCase);

        controller.OpenHost();
        Assert.Equal(MainMenuAction.None, controller.Click(Hit(MainMenuHitKind.HostWorld, 0)));
        Assert.Null(controller.HostRequest);
        Assert.Contains("terrain", controller.View.Notice!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void EditOfUnknownTerrainShowsFailureWithoutRewritingMetadata()
    {
        var created = _store.Create("Unknown terrain", 17);
        var path = Path.Combine(created.Directory, WorldStore.MetadataFileName);
        var original = """{"Name":"Unknown terrain","Seed":17,"Version":2,"terrain":99}""";
        File.WriteAllText(path, original);
        var controller = NewController();

        controller.OpenWorlds();
        Assert.Equal(MainMenuAction.None, controller.Click(Hit(MainMenuHitKind.Edit, 0)));
        Assert.Equal(MainMenuPage.Edit, controller.View.Page);
        controller.View.Name.Clear();
        TypeText(controller, "Changed");
        Assert.Equal(MainMenuAction.None, controller.Key(MenuKey.Enter));

        Assert.Equal(MainMenuPage.Worlds, controller.View.Page);
        Assert.NotNull(controller.View.Notice);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Equal("Unknown terrain", Assert.Single(_store.List()).Name);
    }

    [Fact]
    public void ConnectOnARowCarriesTheServerAndTouchesIt()
    {
        _servers.Add("Alpha", "10.0.0.1", 25566);
        var controller = NewController();
        controller.Click(Hit(MainMenuHitKind.Multiplayer));

        Assert.Equal(MainMenuAction.Connect, controller.Click(Hit(MainMenuHitKind.Connect, 0)));
        var target = controller.TakeConnectRequest();
        Assert.True(target.HasValue);
        Assert.Equal("10.0.0.1", target!.Value.Address.Host);
        Assert.Equal(25566, target.Value.Address.Port);
    }

    [Fact]
    public void HostRefusesAWorldOfAnotherSaveFormatAndLockedWorlds()
    {
        var controller = NewController();
        controller.OpenHost();
        controller.View.Worlds.Add(new WorldInfo("old", "Old", 1, 0, 0, WorldStore.CurrentVersion - 1, "old"));
        Assert.Equal(MainMenuAction.None, controller.Click(Hit(MainMenuHitKind.HostWorld, 0)));
        Assert.Null(controller.HostRequest);
        Assert.NotNull(controller.View.Notice);

        _store.Create("Fine", 1);
        var locked = NewController();
        locked.LockWorlds("locked");
        locked.OpenHost();
        Assert.Equal(MainMenuAction.None, locked.Click(Hit(MainMenuHitKind.HostWorld, 0)));
        locked.Click(Hit(MainMenuHitKind.Create));
        Assert.Equal(MainMenuPage.Host, locked.View.Page);
    }
}
