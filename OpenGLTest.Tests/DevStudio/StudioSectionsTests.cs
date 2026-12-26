using System;
using VoxelEngine.DevStudio;
using VoxelEngine.DevStudio.Machines;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.DevStudio;

/// <summary>DevStudio's sections (<see cref="StudioSections"/>): a name opens the section that has it, each list keeps its
/// own search, and a pick from a searched list selects the entry it showed.</summary>
public sealed class StudioSectionsTests
{
    public StudioSectionsTests() => TestContent.EnsureLoaded();

    private static StudioSections Sections() => new(new PlayerModel());

    [Fact]
    public void APrefixOpensItsSectionAndABareNameTheFirstThatHasIt()
    {
        var sections = Sections();
        void Opens(string name, StudioTab tab)
        {
            Assert.True(sections.SelectByName(name), name);
            Assert.Equal(tab, sections.Tab);
        }

        Opens("machine/alembic", StudioTab.Machines);
        Opens("cactus", StudioTab.Items);
        Opens("tree/cactus", StudioTab.Trees);
        Opens("statue/" + sections.Statues.Entries[0], StudioTab.Statues);
        Opens("entity/goblin", StudioTab.Entities);
        Assert.False(sections.SelectByName("machine/no_such_block"));
        Assert.Equal(StudioTab.Entities, sections.Tab);
    }

    [Fact]
    public void AMultiblocksNameOpensTheTabThatListsIt()
    {
        var sections = Sections();
        Assert.True(sections.SelectByName("machine/stamp_mill"));
        Assert.Equal(MachineGroup.Machines, sections.Machines.Group);
        Assert.True(sections.SelectByName("multiblock/stamp_mill"));
        Assert.Equal(MachineGroup.Multiblocks, sections.Machines.Group);
        sections.Machines.Show(MachineGroup.Machines);
        // Only the multiblocks have the bloomery
        Assert.True(sections.SelectByName("machine/bloomery"));
        Assert.Equal(MachineGroup.Multiblocks, sections.Machines.Group);
    }

    [Fact]
    public void EverySectionKeepsItsOwnSearchAndAPickSelectsWhatItShowed()
    {
        var sections = Sections();
        foreach (var tab in Enum.GetValues<StudioTab>())
        {
            sections.Tab = tab;
            Assert.Equal("", sections.Query);
            Assert.True(sections.VisibleCount > 0);
            sections.SetQuery(tab.ToString());
        }
        foreach (var tab in Enum.GetValues<StudioTab>())
        {
            sections.Tab = tab;
            Assert.Equal(tab.ToString(), sections.Query);
        }

        sections.Tab = StudioTab.Entities;
        sections.SetQuery("goblin");
        var picked = sections.Visible![^1];
        sections.Select(picked);
        Assert.Equal(picked, sections.SelectedEntry);
        Assert.Contains("goblin", sections.Entities.Selected!.Name + sections.Entities.Selected.DisplayName,
            StringComparison.OrdinalIgnoreCase);
    }
}
