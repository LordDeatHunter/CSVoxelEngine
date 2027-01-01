using System;

namespace VoxelEngine.DevStudio.Machines;

/// <summary>
/// The MACHINES section, GL-free: its two tabs' models (<see cref="MachinePreviewState"/>), which one is shown, and the one
/// timeline that plays it. A tab keeps its selection while the other is shown.
/// </summary>
public sealed class MachineSection
{
    /// <summary>Prefix that pins a name lookup to this section (<c>machine/sawmill</c>): a machine is an item too. A name
    /// only the MULTIBLOCKS tab has opens it there.</summary>
    public const string NamePrefix = "machine/";

    /// <summary>Prefix that pins a name lookup to the MULTIBLOCKS tab (<c>multiblock/stamp_mill</c>, on both tabs).</summary>
    public const string MultiblockPrefix = "multiblock/";

    private readonly MachinePreviewState _machines = new(MachineGroup.Machines);
    private readonly MachinePreviewState _multiblocks = new(MachineGroup.Multiblocks);

    public MachineSection() => Clock.Attach(Shown);

    /// <summary>The tab shown; <see cref="Show"/> switches it.</summary>
    public MachineGroup Group { get; private set; }

    /// <summary>The shown tab's model.</summary>
    public MachinePreviewState Shown => Of(Group);

    public AnimationClock Clock { get; } = new();

    public MachinePreviewState Of(MachineGroup group) => group == MachineGroup.Multiblocks ? _multiblocks : _machines;

    /// <summary>Shows a tab, its timeline from the start.</summary>
    public void Show(MachineGroup group)
    {
        Group = group;
        Clock.Attach(Shown);
    }

    /// <summary>Selects an entry of the shown tab, its timeline from the start.</summary>
    public void Select(int index)
    {
        Shown.Select(index);
        Clock.Reset();
    }

    /// <summary>Whether <paramref name="name"/> carries one of the section's prefixes.</summary>
    public static bool Owns(string name) =>
        name.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase)
        || name.StartsWith(MultiblockPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Selects the block a prefixed <paramref name="name"/> names (its file or display name) and shows its
    /// tab. False, with nothing changed, when there is none.</summary>
    public bool SelectByName(string name)
    {
        if (!Owns(name)) return false;
        var multiblock = name.StartsWith(MultiblockPrefix, StringComparison.OrdinalIgnoreCase);
        var block = name[(name.IndexOf('/') + 1)..];
        if (!multiblock && _machines.SelectByName(block))
        {
            Show(MachineGroup.Machines);
            return true;
        }
        if (!_multiblocks.SelectByName(block)) return false;
        Show(MachineGroup.Multiblocks);
        return true;
    }
}
