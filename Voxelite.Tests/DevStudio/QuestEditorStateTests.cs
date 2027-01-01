using System;
using System.IO;
using VoxelEngine.Content.Definitions;
using VoxelEngine.DevStudio;
using Xunit;
using static VoxelEngine.Tests.Support.QuestFixtures;

namespace VoxelEngine.Tests.DevStudio;

/// <summary>The QUESTS tab's edit rules: links stay consistent through deletes and renames, a link that could never
/// unlock is refused, a broken quest is reported, not thrown, and never saved, a quest file follows its id only on save,
/// a quest saves or reverts on its own while every other edit stays pending, undo steps back through the edits, and a quest
/// moved between pages keeps every line on one page.</summary>
public sealed class QuestEditorStateTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("dev-studio-quests").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    // Writes each quest to its own <id>.json in the test folder
    private void Write(params QuestDefinition[] quests)
    {
        foreach (var quest in quests) QuestWriter.Save(PathOf(quest.Id!), quest);
    }

    // The editor over the test folder, after writing the given quests into it
    private QuestEditorState Editor(params QuestDefinition[] quests)
    {
        Write(quests);
        TestContent.EnsureLoaded();
        return QuestEditorState.Load(_folder);
    }

    private string PathOf(string id) => QuestDocument.PathOf(_folder, id);

    [Fact]
    public void DeletingAQuestRemovesEveryLinkToItButItsFileOnlyOnSave()
    {
        var editor = Editor(Quest("root", null, Break("stone")), Quest("a", ["root"], Break("stone")),
            Quest("b", ["root", "a"], Break("stone")));

        editor.DeleteQuest("a");

        Assert.Null(editor.Find("a"));
        Assert.Equal(["root"], editor.Find("b")!.Quest.Parents);
        Assert.True(editor.IsQuestDirty("b"));
        Assert.True(File.Exists(PathOf("a")));
        Assert.Null(editor.Error);

        editor.Save();
        Assert.False(File.Exists(PathOf("a")));
        Assert.False(editor.Dirty);
    }

    [Fact]
    public void ALinkToItselfOrOneClosingACycleIsRefusedAndChangesNothing()
    {
        var editor = Editor(Quest("root", null, Break("stone")), Quest("a", ["root"], Break("stone")), Quest("b", ["a"], Break("stone")));

        Assert.NotNull(editor.AddParent("a", "a"));
        Assert.NotNull(editor.AddParent("root", "b"));
        Assert.Null(editor.Find("root")!.Quest.Parents);
        Assert.False(editor.Dirty);
        Assert.Null(editor.Error);
    }

    [Fact]
    public void ARenamedQuestsFileMovesOnSave()
    {
        var editor = Editor(Quest("root", null, Break("stone")), Quest("a", ["root"], Break("stone")));
        editor.RenameQuest("root", "start");
        Assert.True(File.Exists(PathOf("root")));

        editor.Save();

        Assert.False(File.Exists(PathOf("root")));
        Assert.True(File.Exists(PathOf("start")));
        Assert.Equal(["start"], QuestDocument.Load(PathOf("a")).Quest.Parents);
        Assert.False(editor.Dirty);
    }

    [Fact]
    public void AQuestSaveTheFilesCouldNotLoadIsRefused()
    {
        var editor = Editor(Quest("root", null, Break("stone")), Quest("a", ["root"], Break("stone")));
        editor.RenameQuest("root", "start");

        // On disk, a still names root: saving the rename alone would orphan it
        editor.SaveQuest("start");

        Assert.True(File.Exists(PathOf("root")));
        Assert.False(File.Exists(PathOf("start")));
        Assert.True(editor.IsQuestDirty("start"));
    }
}
