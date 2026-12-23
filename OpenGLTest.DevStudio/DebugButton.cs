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
    TabQuests,
    TreeStepDown,
    TreeStepUp,
    TreeMature,
    TreeRegrow,
    // The button's Arg is the index into EntityPreviewState.Modes.
    EntityMode,
    // The button's Arg is the index into PlayerPreviewState.AllModes.
    PlayerMode,
    // Toggles AnimationClock.Loop of the timeline.
    Loop,
}
