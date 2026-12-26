using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What people write to each other, with keys to write on, at the right of the screen. A film goes on beside it.</summary>
public sealed class TalkView
{
    private const double Wide = 960;
    private const int Most = 60;

    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly ServerLink _link;
    private readonly OverlayWindow _overlay;
    private readonly TextBlock _title = Ui.Label("", 34, bold: true), _hint = Ui.Label("", 20, Theming.Dim);
    private readonly StackPanel _lines = new() { VerticalAlignment = VerticalAlignment.Bottom };
    private readonly WordPad _pad;
    private List<Message> _all = [];
    private string? _with;
    private int _turn;

    public bool IsOpen { get; private set; }
    /// <summary>Buttons are meant for this, or were a moment ago, so a game leaves them alone. Asked from its own thread.</summary>
    internal bool Takes => Volatile.Read(ref _takes) || Environment.TickCount64 - Volatile.Read(ref _closed) < 250;
    private bool _takes;
    private long _closed = -1000;
    /// <summary>When it was last open.</summary>
    internal long Used => IsOpen ? Environment.TickCount64 : _closed;
    internal Window Window => _overlay;
    /// <summary>Somebody writes on a real keyboard, so Space is a space.</summary>
    internal bool Writing => IsOpen && _pad.Real;

    internal TalkView(MainWindow window, Together together, ServerLink link)
    {
        (_window, _together, _link) = (window, together, link);
        _pad = new WordPad("Type a message", "Send", 300, true, Send);
        var body = new DockPanel();
        var foot = Ui.Stack(_pad, _hint.Margin(0, 8, 0, 0));
        DockPanel.SetDock(_title, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        body.Children.Add(_title);
        body.Children.Add(foot);
        body.Children.Add(new LookBorder { ClipToBounds = true, Margin = new Thickness(0, 18, 0, 22), Child = new Grid { Children = { _lines } } });
        _overlay = new OverlayWindow(window, new LookBorder { Background = Theming.Ground, BorderBrush = Theming.Frame, BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(44, 44, 44, 30), Child = body });
        InHand.Changed += Hint;
    }

    private void Hint() => _hint.Text = InHand.Say("Press Back to close this.");

    /// <param name="with">A person, or null for the party.</param>
    public async void Open(string? with)
    {
        (_with, _all, IsOpen) = (with, [], true);
        Volatile.Write(ref _takes, true);
        _window.PartyLog("messages open");
        System.Windows.Input.Keyboard.Focus(_window); // Not a browser under it.
        var turn = ++_turn;
        _title.Text = with is null ? "Party" : _together.Name(with);
        _pad.Set("");
        _pad.OnEscape();
        Hint();
        Fill("");
        Reposition();
        if (_link.Client is not { } c) return;
        try
        {
            var all = await c.Messages(with);
            if (turn != _turn || !IsOpen) return;
            // One may have come while these were on their way.
            _all = [.. all, .. _all.Where(m => all.All(o => o.Id != m.Id))];
            Fill(null);
        }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { if (turn == _turn) Fill("The server isn't responding."); }
    }

    /// <summary>A new message. True when it belongs to what is open.</summary>
    internal bool Take(Message m, string? with)
    {
        if (!IsOpen || with != _with) return false;
        if (_all.All(o => o.Id != m.Id)) { _all.Add(m); Fill(null); }
        return true;
    }

    /// <summary>The party may be over, or the server gone.</summary>
    internal void Refresh()
    {
        if (IsOpen && _with is null && _together.There && _together.Party is null) Close();
    }

    private async void Send(string text)
    {
        if (_link.Client is not { } c) return;
        var turn = _turn;
        try
        {
            var m = await c.Say(new(_with, text));
            if (turn != _turn || !IsOpen) return;
            var real = _pad.Real;
            _pad.Set("");
            if (!real) _pad.OnEscape();
            Take(m, _with);
        }
        // What was written stays, to try again.
        catch (ServerRefused e) { if (turn == _turn) Fill(e.Message); }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { if (turn == _turn) Fill("The server isn't responding. The message wasn't sent."); }
    }

    private void Fill(string? problem)
    {
        _lines.Children.Clear();
        Lines(_lines, _all.TakeLast(Most), _together, _link.Me?.Id, 620);
        if (problem is { Length: > 0 }) _lines.Children.Add(Ui.Label(problem, 22, Ui.Danger).Margin(0, 14, 0, 0));
        else if (problem is null && _all.Count == 0) _lines.Children.Add(Ui.Label("No messages yet.", 22, Theming.Dim));
    }

    /// <summary>Messages as bubbles, one's own at the right.</summary>
    internal static void Lines(Panel into, IEnumerable<Message> all, Together together, string? me, double wide)
    {
        string? last = null;
        var day = DateTime.Now.Date;
        foreach (var m in all.Where(m => m.To is not null || !together.Silenced(m.From)))
        {
            var mine = m.From == me;
            if (m.From != last)
            {
                var when = DateTimeOffset.FromUnixTimeMilliseconds(m.Time).LocalDateTime;
                var head = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 4) };
                if (!mine && together.Who(m.From) is { } p) head.Children.Add(Faces.Of(p, 36));
                head.Children.Add(Ui.Label($"{together.Name(m.From)}, {(when.Date == day ? $"{when:t}" : $"{when:d}")}", 18, Theming.Dim).Margin(mine ? 0 : 10, 5, 0, 0));
                into.Children.Add(head);
            }
            last = m.From;
            into.Children.Add(new LookBorder
            {
                Background = mine ? Theming.PanelHigh : Theming.Panel, CornerRadius = new CornerRadius(18), Padding = new Thickness(20, 9, 20, 11), Margin = new Thickness(0, 0, 0, 6),
                HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left, Child = Emoji.Words(m.Text, 24, maxWidth: wide),
            });
        }
    }

    public void OnNav(Nav key)
    {
        if (_pad.OnNav(key)) return;
        if (key is Nav.Back or Nav.Menu) Close();
    }
    public bool OnPad(PadButton b) => _pad.OnPad(b);
    public void OnText(string text) => _pad.OnText(text);
    /// <summary>What somebody spoke, to read before it is sent.</summary>
    internal void Dictate(string text) => _pad.Box.Fill(text);
    public void Paste() => _pad.Paste();

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Right - Wide * s, 0), Wide * s, view.Height, s);
        _overlay.Raise();
    }

    public event Action? Closed;
    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Volatile.Write(ref _closed, Environment.TickCount64);
        Volatile.Write(ref _takes, false);
        _window.PartyLog("messages closed");
        _turn++;
        _overlay.Hide();
        Closed?.Invoke();
    }

    internal string Describe() => $"talk open={IsOpen} with={_title.Text} typed={_pad.Text} lines={string.Join(" | ", _all.TakeLast(6).Select(m => $"{_together.Name(m.From)}: {m.Text}"))}";
}
