using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>One setting. It is a switch, a choice from a list, or a button.</summary>
public sealed record Option(string Group, string Icon, string Name, Func<string> Help)
{
    public Func<bool>? On { get; init; }
    public Func<string>? Value { get; init; }
    public Func<List<string>>? Choices { get; init; }
    public Func<int>? At { get; init; }
    public Action<int>? Pick { get; init; }
    /// <summary>What OK does, when there is no choice to make.</summary>
    public Action? Do { get; init; }
    public Func<double?>? Progress { get; init; }
    /// <summary>The section of the settings that OK opens.</summary>
    internal string? Page { get; init; }
    /// <summary>The apps it is about, by their ids. It is among their own settings too.</summary>
    internal string[] Of { get; init; } = [];
    /// <summary>It has no effect now, for its plugin is off.</summary>
    internal bool Faint { get; init; }
    /// <summary>Shown above the explanation in place of the icon, and drawn again after each change.</summary>
    public Func<FrameworkElement>? Picture { get; init; }
}

/// <summary>What a menu is about, at its top: a film with its picture and how far it is, or the page that is open.</summary>
public sealed record MenuCard(string Title, string Detail, Task<BitmapSource?>? Picture = null, double Progress = 0, Brush? Fill = null, Func<double, FrameworkElement>? Mark = null)
{
    /// <summary>Makes what stands behind the title on its line, such as a rating. It is told how large the letters of the title are.</summary>
    public Func<double, FrameworkElement>? Beside { get; init; }
    /// <summary>Writes the line with the details itself, and is told how wide that may be. Still here for plugins that were built with it.</summary>
    [Obsolete("Use Beside for what stands behind the title.")]
    public Action<TextBlock, double>? Write { get; init; }
}

public sealed class MessageScreen : Screen
{
    private readonly ChipRow _chips = new() { Margin = new Thickness(0, 36, 0, 0), Active = true, HorizontalAlignment = HorizontalAlignment.Center };

    public MessageScreen(string title, string? detail = null, params (string Label, Action Do)[] actions)
    {
        var t = Ui.Label(title, 42, bold: true, maxWidth: 1100);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        var s = Ui.Stack(t);
        if (detail is not null)
        {
            var d = Ui.Label(detail, 24, Theming.Dim, maxWidth: 1000).Margin(0, 14, 0, 0);
            d.HorizontalAlignment = HorizontalAlignment.Center;
            d.TextAlignment = TextAlignment.Center;
            s.Children.Add(d);
        }
        foreach (var (label, act) in actions) _chips.Add(label, act);
        s.Children.Add(_chips);
        s.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(s);
    }

    /// <summary>There is something to choose, so nothing goes on by itself.</summary>
    internal bool Asks => _chips.Children.Count > 0;
    public override bool OnNav(Nav key) => _chips.OnNav(key);
}

/// <summary>Four digits, with the arrows or with number buttons.</summary>
public sealed class PinScreen : Screen
{
    private readonly int _length;
    private readonly TextBlock _dots = Ui.Label("", 90, Theming.Accent, true), _status = Ui.Label("", 24, Theming.Dim);
    private readonly ChipRow _keys = new() { Margin = new Thickness(0, 24, 0, 18), Active = true, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Func<string, Task<string?>> _enter;
    private string _pin = "";
    private bool _asking;

    /// <summary>"enter" answers with what was wrong, or null when this page is done.</summary>
    public PinScreen(string title, Func<string, Task<string?>> enter, int length = 4, string? help = null)
    {
        (_enter, _length) = (enter, length);
        var heading = Ui.Label(title, 42, bold: true);
        if (help is not null) _status.Text = help;
        foreach (var t in new[] { heading, _dots, _status }) t.HorizontalAlignment = HorizontalAlignment.Center;
        for (var i = 1; i <= 10; i++)
        {
            var digit = (i % 10).ToString();
            _keys.Add(digit, () => OnText(digit), 28);
        }
        _keys.Add("Delete", () => { if (!_asking && _pin.Length > 0) { _pin = _pin[..^1]; Paint(); } }, 28);
        var s = Ui.Stack(heading, _dots, _keys, _status);
        s.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(s);
        Paint();
    }

    public override bool OnText(string text) { Type(text); return true; }

    private async void Type(string text)
    {
        if (_asking || text.Length != 1 || !char.IsAsciiDigit(text[0])) return;
        _pin += text;
        _status.Text = "";
        Paint();
        if (_pin.Length < _length) return;
        _asking = true;
        _status.Text = "Checking…";
        _status.Text = await _enter(_pin) ?? "";
        (_pin, _asking) = ("", false);
        Paint();
    }

    private void Paint()
    {
        _dots.Inlines.Clear();
        for (var i = 0; i < _length; i++) _dots.Inlines.Add(new System.Windows.Documents.Run("● ") { Foreground = i < _pin.Length ? Theming.Accent : Theming.PanelHigh });
    }
    public override bool OnNav(Nav key) => _keys.OnNav(key);
}
