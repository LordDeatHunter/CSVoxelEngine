using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Machines;

/// <summary>One chest or pipe beside the machine on its screen: its whole box, its heading (null where there is no room), its
/// picture, the grid of its slots (null unless it has the column alone), its caption and the glass to the machine.</summary>
public readonly record struct MachineLane(UiRect Box, UiRect? Heading, UiRect Picture, UiRect? Slots, UiRect Caption, UiRect Glass);
