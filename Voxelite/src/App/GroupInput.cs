using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Rendering;
using VoxelEngine.UI.Groups;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.App;

/// <summary>
/// The group button and card's input, the same over the quest book and the map screen (<see cref="GroupLayout"/>): the
/// button opens and closes the card; in it CREATE GROUP, JOIN (with the typed invite code, Enter too) and LEAVE GROUP go to
/// the server as a <see cref="NetMessage.GroupAction"/>, whose answer (<see cref="NetMessage.GroupState"/>) updates the
/// shared <see cref="GroupView"/>; a click outside the card closes it. While the code field has the keyboard the screens'
/// own keys rest (<see cref="GroupView.CodeFocused"/>). Owned by <see cref="GameplayInput"/>; main thread only.
/// </summary>
internal sealed class GroupInput(RenderManager renderManager, ClientSession session)
{
    /// <summary>The notice for a code that is not <see cref="PlayerGroups.CodeLength"/> characters long.</summary>
    internal static readonly string ShortCodeNotice = $"An invite code has {PlayerGroups.CodeLength} characters";

    internal GroupView View => session.Group;

    internal bool IsOpen => View.IsOpen;

    /// <summary>Whether a press at canvas point <paramref name="point"/> lands on the group controls, so the screen
    /// under them must not pan.</summary>
    internal bool Claims(Vector2 point, UiRect button) =>
        GroupLayout.Claims(point, renderManager.Ui.ScreenSize, button, View.IsOpen);

    /// <summary>A click (a press released without a pan) at canvas point <paramref name="point"/>; true when the group
    /// controls took it, so the screen under them must not act on it.</summary>
    internal bool Click(Vector2 point, UiRect button)
    {
        var canvas = renderManager.Ui.ScreenSize;
        if (button.Contains(point))
        {
            if (View.IsOpen) View.Close();
            else View.Open();
            return true;
        }
        if (!View.IsOpen) return false;
        if (!GroupLayout.Card(canvas).Contains(point) || GroupLayout.CloseButton(canvas).Contains(point))
        {
            View.Close();
            return true;
        }
        if (!View.Connected) return true;

        View.CodeFocused = false;
        if (View.InGroup)
        {
            if (GroupLayout.LeaveButton(canvas).Contains(point)) session.SendGroupAction(NetGroupAction.Leave);
            return true;
        }
        if (GroupLayout.CreateButton(canvas).Contains(point)) session.SendGroupAction(NetGroupAction.Create);
        else if (GroupLayout.CodeField(canvas).Contains(point)) View.CodeFocused = true;
        else if (GroupLayout.JoinButton(canvas).Contains(point)) Join();
        return true;
    }

    /// <summary>A typed character into the focused code field, folded to the code's capitals; anything a code never
    /// holds is refused.</summary>
    internal void Type(char c)
    {
        if (!View.CodeFocused) return;
        var upper = char.ToUpperInvariant(c);
        if (PlayerGroups.CodeAlphabet.Contains(upper)) View.Code.TryAppend(upper);
    }

    /// <summary>A key while the code field has the keyboard: Backspace edits, Enter joins.</summary>
    internal void HandleKey(Key key)
    {
        if (!View.CodeFocused) return;
        switch (key)
        {
            case Key.Backspace: View.Code.Backspace(); break;
            case Key.Enter or Key.KeypadEnter: Join(); break;
        }
    }

    // JOIN: a code of the right length goes to the server, which answers whether a group has it
    private void Join()
    {
        var code = PlayerGroups.Normalize(View.Code.Text);
        if (code.Length != PlayerGroups.CodeLength)
        {
            View.Notice = ShortCodeNotice;
            return;
        }
        session.SendGroupAction(NetGroupAction.Join, code);
    }
}
