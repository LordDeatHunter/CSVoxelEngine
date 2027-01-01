using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.UI.ChestFilter;

/// <summary>The magnifying glass's search screen, GL-free: whether it is up and the term being typed. What a click or key
/// does is <c>ChestFilterInput</c>, what is drawn <c>ChestFilterRenderer</c>. Main thread only.</summary>
public sealed class ChestFilterView
{
    public bool IsOpen { get; private set; }

    /// <summary>The term being typed.</summary>
    public TextFieldState Field { get; } = new(ChestConfig.FilterMaxLength);

    public PanelTransition Transition { get; } = new();

    /// <summary>Opens the screen on the term in force, selected so typing replaces it.</summary>
    public void Open(string term)
    {
        Field.Set(term);
        Field.SelectAll();
        IsOpen = true;
    }

    public void Close() => IsOpen = false;
}
