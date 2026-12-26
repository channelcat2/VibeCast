using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What somebody can do about a note.</summary>
/// <param name="Still">False once it makes no sense any more.</param>
internal sealed record NoteAct(string Label, Action Do, Func<bool>? Still = null);

/// <summary>
/// A few words at the top right for a moment, such as that somebody wrote. Lies over films and websites too. It takes no buttons for itself: a click
/// or the button of the party does what it offers, and for a remote that is the first thing in the menu.
/// </summary>
public sealed class NoteView
{
    private const double Wide = 640, High = 132;
    private const int LateMs = 20_000;

    private readonly MainWindow _window;
    private readonly OverlayWindow _overlay;
    private readonly LookBorder _face = new() { Width = 76, Height = 76, VerticalAlignment = VerticalAlignment.Center }, _key = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }, _box;
    private readonly TextBlock _title = Ui.Label("", 25, bold: true), _text = Ui.Label("", 21, Theming.Dim), _label = Ui.Label("", 20, Theming.OnAccent, true);
    private readonly StackPanel _offer;
    private readonly TranslateTransform _come = new();
    private readonly DispatcherTimer _leave = new();
    private readonly NoteStay _stay = new();
    private NoteAct? _act;
    private long _until;

    public bool IsOpen { get; private set; }
    internal Window Window => _overlay;
    internal string Said => IsOpen ? $"{_title.Text} / {_text.Text}{(_act is { } a ? $" [{a.Label}]" : "")}" : "";
    internal string Title => _title.Text;
    /// <summary>What it offers, also for a moment after it is gone.</summary>
    internal NoteAct? Waits => _act is { } a && Environment.TickCount64 < _until && a.Still?.Invoke() != false ? a : null;

    public NoteView(MainWindow window)
    {
        _window = window;
        (_title.TextWrapping, _title.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        (_text.MaxHeight, _text.TextTrimming) = (58, TextTrimming.CharacterEllipsis);
        _label.TextWrapping = TextWrapping.NoWrap;
        var words = Ui.Stack(_title, _text.Margin(0, 2, 0, 0));
        words.VerticalAlignment = VerticalAlignment.Center;
        _offer = Ui.Stack(new LookBorder { Background = Theming.Accent, CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 5, 16, 7), Child = _label, HorizontalAlignment = HorizontalAlignment.Center }, _key.Margin(0, 8, 0, 0));
        (_offer.VerticalAlignment, _offer.Margin) = (VerticalAlignment.Center, new Thickness(18, 0, 0, 0));
        DockPanel.SetDock(_face, Dock.Left);
        DockPanel.SetDock(_offer, Dock.Right);
        _box = new LookBorder
        {
            Background = Theming.Ground, BorderBrush = Theming.Frame, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(30), Padding = new Thickness(24, 12, 24, 14), RenderTransform = _come,
            Child = new DockPanel { Children = { _face, _offer, words.Margin(22, 0, 0, 0) } },
        };
        _box.MouseEnter += (_, _) => { if (_act is null && !Leads) return; _box.BorderBrush = Theming.Accent; };
        _box.MouseLeave += (_, _) => { _box.BorderBrush = Theming.Frame; };
        _box.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (Use() || !Leads) return; Close(); _window.Together.OpenPanel(); };
        _overlay = new OverlayWindow(window, _box);
        _leave.Tick += (_, _) =>
        {
            // Never held by a pointer that only lies there, which may be hidden.
            if (!_stay.More(_box.IsMouseOver && !Pointer.Hidden && (_act is not null || Leads), Pointer.Place)) { Close(); return; }
            _leave.Interval = TimeSpan.FromMilliseconds(NoteStay.MoreMs);
        };
        InHand.Changed += () => { if (IsOpen) Offer(); };
    }

    /// <summary>It is about the party, so that a click can lead there.</summary>
    private bool Leads => _party && _window.Together.There;
    private bool _party;

    /// <summary>Does what it offers. False when there is nothing.</summary>
    internal bool Use()
    {
        if (Waits is not { } a) return false;
        _act = null;
        Close();
        a.Do();
        return true;
    }

    /// <param name="stays">How long it stays, for something that is over at a certain moment. Whoever shows it closes it then.</param>
    internal void Show(Person? who, string title, string text, string? icon = null, NoteAct? act = null, TimeSpan? stays = null)
    {
        if (_window.WindowState == WindowState.Minimized) return;
        _face.Child = who is not null ? Faces.Of(who, 76) : MenuIcons.Draw(icon ?? MenuIcons.People, 52, Theming.Accent);
        (_title.Text, _text.Text, _act, _party) = (title, text, act, icon is null);
        _text.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _box.Cursor = act is not null || Leads ? Cursors.Hand : null;
        Offer();
        if (!IsOpen) Ui.Animate(_come, TranslateTransform.XProperty, 0, 300, 50);
        IsOpen = true;
        Reposition();
        _leave.Stop();
        _leave.Interval = stays ?? TimeSpan.FromSeconds((act is null ? 4 : 7) + Math.Min(6, text.Length / 20.0)); // Long enough to read it, and to reach for the button.
        _stay.Begin(Pointer.Place);
        _until = Environment.TickCount64 + (long)_leave.Interval.TotalMilliseconds + LateMs;
        _leave.Start();
    }

    /// <summary>What it offers, with the button that does it.</summary>
    private void Offer()
    {
        _offer.Visibility = _act is null ? Visibility.Collapsed : Visibility.Visible;
        if (_act is not { } a) return;
        _label.Text = a.Label;
        _key.Child = InHand.With switch
        {
            Hand.Mouse => null,
            Hand.Controller when !_window.InGame => PadGlyph.Draw(InHand.Pad, 34, PadButton.View),
            Hand.Keyboard => Ui.Badge("Hold Esc", 18),
            _ => Ui.Label("In the menu", 17, Theming.Dim),
        };
        _key.Visibility = _key.Child is null ? Visibility.Collapsed : Visibility.Visible;
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Right - (Wide + 44) * s, (44 + _window.Together.Card.Height) * s), Wide * s, High * s, s);
        _overlay.Raise();
    }

    public void Close()
    {
        _leave.Stop();
        if (!IsOpen) return;
        IsOpen = false;
        _box.BorderBrush = Theming.Frame;
        Ui.Animate(_come, TranslateTransform.XProperty, 40, 200);
        _overlay.Vanish(200);
    }
}
