namespace VoxelEngine.DevStudio;

/// <summary>What a button of the studio's own panels (<see cref="DevStudioUi"/>) does when clicked.</summary>
public enum DebugButton
{
    Save,
    ReloadDisplay,
    ResetPreview,
    FirstPerson,
    TabItems,
    TabEntities,
    TabTrees,
    TabMachines,
    TabStatues,
    TabQuests,
    TreeStepDown,
    TreeStepUp,
    TreeMature,
    TreeRegrow,
    // The button's Arg is the index into EntityPreviewState.Modes.
    EntityMode,
    // The button's Arg is the index into PlayerPreviewState.AllModes.
    PlayerMode,
    // The button's Arg is the index into MachinePreviewState.Modes.
    MachineMode,
    // Shows the selected machine's next facing.
    MachineFacing,
    // Lays the next gift into the shown statue's hands.
    StatueGift,
    // Toggles AnimationClock.Loop of the timeline.
    Loop,
}
