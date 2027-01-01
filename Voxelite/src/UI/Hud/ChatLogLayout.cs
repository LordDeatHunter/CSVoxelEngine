using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Map.Waypoints;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// GL-free layout of the chat log, shared by the draw (<see cref="VoxelEngine.Rendering.Overlays.ChatRenderer"/>) and the
/// click hit-test so they cannot drift: which messages show, how each wraps into lines (newest at the bottom, the last
/// <see cref="ChatLayout.VisibleMessages"/> lines), each line's place and fade, and where a message's link lies on each
/// line it spans. Measured through an injected <see cref="TextMeasure"/>. Main thread only; reuses its lists.
/// </summary>
public sealed class ChatLogLayout
{
    /// <summary>A message whose alpha is at or under this has faded out: it is skipped, so the log shrinks with it.</summary>
    public const float HiddenAlpha = 0.004f;

    private readonly List<ChatLogLine> _lines = new();
    private readonly List<(int Start, int Length)> _ranges = new();

    /// <summary>The lines of the last <see cref="Build"/>: [0] is the newest and sits at the bottom.</summary>
    public IReadOnlyList<ChatLogLine> Lines => _lines;

    private readonly List<ChatLogCard> _cards = new();

    /// <summary>The shared waypoints' cards of the last <see cref="Build"/>; each covers <see cref="ChatLayout.CardLines"/>
    /// empty <see cref="Lines"/>.</summary>
    public IReadOnlyList<ChatLogCard> Cards => _cards;

    /// <summary>What stands before the server's own words.</summary>
    public const string ServerPrefix = "[Server] ";

    /// <summary>The text a message shows: "Sender: Text" for a player's line, "[Server] Text" for the server's own, the
    /// text alone otherwise. A shared waypoint's line only says who shared it: its card shows the rest.</summary>
    public static string DisplayText(in ChatMessage message) => message.Kind switch
    {
        ChatKind.Player when message.Waypoint != null => $"{message.Sender} shared a waypoint",
        ChatKind.Player => $"{message.Sender}: {message.Text}",
        ChatKind.Server => ServerPrefix + message.Text,
        _ => message.Text,
    };

    /// <summary>Where the message's <see cref="ChatMessage.Text"/> starts inside its <see cref="DisplayText"/>.</summary>
    public static int TextOffset(in ChatMessage message) => message.Kind switch
    {
        ChatKind.Player => message.Sender.Length + 2,
        ChatKind.Server => ServerPrefix.Length,
        _ => 0,
    };

    /// <summary>
    /// Lays the log out for <paramref name="view"/> on a <paramref name="screen"/>-sized canvas: walks the messages newest
    /// first, skips a faded one, wraps each to <see cref="ChatLayout.MaxWidth"/> and stacks its lines bottom-up until the
    /// log holds <see cref="ChatLayout.VisibleMessages"/> lines, so a long message is wrapped rather than cut off.
    /// </summary>
    public void Build(ChatView view, Vector2 screen, TextMeasure measure)
    {
        _lines.Clear();
        _cards.Clear();
        var messages = view.Messages;
        for (var m = messages.Count - 1; m >= 0 && _lines.Count < ChatLayout.VisibleMessages; m--)
        {
            var alpha = view.AlphaAt(m);
            if (alpha <= HiddenAlpha) continue;
            var message = messages[m];
            if (message.Waypoint != null)
            {
                // A card with no room left whole is not shown, nor anything over it
                if (_lines.Count + ChatLayout.CardLines > ChatLayout.VisibleMessages) return;
                _cards.Add(new ChatLogCard(m, ChatLayout.Card(screen, view.IsOpen, _lines.Count), alpha));
                for (var i = 0; i < ChatLayout.CardLines; i++)
                    _lines.Add(new ChatLogLine(m, "", ChatLayout.LineTop(screen, view.IsOpen, _lines.Count), alpha, 0, 0, 0f, 0f));
            }
            var display = DisplayText(message);
            _ranges.Clear();
            TextWrap.WrapRanges(display, ChatLayout.MaxWidth, measure, _ranges);

            // The link's span in the display text, [a, b); empty when the message has none
            int a = 0, b = 0;
            if (message.Link is { } link)
            {
                a = link.Start + TextOffset(message);
                b = a + link.Length;
            }

            // Wrapped top to bottom, collected bottom-up: push the message's last line first
            for (var l = _ranges.Count - 1; l >= 0 && _lines.Count < ChatLayout.VisibleMessages; l--)
            {
                var (s, length) = _ranges[l];
                var e = s + length;
                var top = ChatLayout.LineTop(screen, view.IsOpen, _lines.Count);
                int linkStart = 0, linkEnd = 0;
                float linkLeft = 0f, linkRight = 0f;
                var from = Math.Max(s, a);
                var to = Math.Min(e, b);
                if (to > from)
                {
                    linkStart = from - s;
                    linkEnd = to - s;
                    linkLeft = ChatLayout.Left + measure(display.AsSpan(s, linkStart));
                    linkRight = ChatLayout.Left + measure(display.AsSpan(s, linkEnd));
                }
                _lines.Add(new ChatLogLine(m, display.Substring(s, length), top, alpha, linkStart, linkEnd, linkLeft,
                    linkRight));
            }
        }
    }

    /// <summary>The shared waypoint whose card is under <paramref name="canvasPoint"/>, or null. Build with the same
    /// <paramref name="view"/> first.</summary>
    public WaypointShare? WaypointAt(ChatView view, Vector2 canvasPoint)
    {
        foreach (var card in _cards)
            if (card.Box.Contains(canvasPoint)) return view.Messages[card.Message].Waypoint;
        return null;
    }

    /// <summary>The link under <paramref name="canvasPoint"/> on the lines of the last <see cref="Build"/>, or null. Build
    /// with the same <paramref name="view"/> first.</summary>
    public ChatLink? LinkAt(ChatView view, Vector2 canvasPoint)
    {
        foreach (var line in _lines)
        {
            if (!line.HasLink) continue;
            if (canvasPoint.Y < line.Top || canvasPoint.Y >= line.Top + ChatLayout.LineHeight) continue;
            if (canvasPoint.X < line.LinkLeft || canvasPoint.X > line.LinkRight) continue;
            return view.Messages[line.Message].Link;
        }
        return null;
    }
}
