using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Hud;

/// <summary>A shared waypoint's card in the chat log as <see cref="ChatLogLayout"/> laid it out.</summary>
/// <param name="Message">The index into <see cref="ChatView.Messages"/> of the message it belongs to.</param>
/// <param name="Box">Its box, which is also what a click has to hit.</param>
/// <param name="Alpha">The alpha it draws with (its message's fade).</param>
public readonly record struct ChatLogCard(int Message, UiRect Box, float Alpha);
