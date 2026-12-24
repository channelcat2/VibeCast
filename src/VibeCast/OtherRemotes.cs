using System.Windows.Input;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Remotes that Windows takes for a keyboard, a media remote or something it doesn't know: infrared receivers, air mice and others. Gives the buttons that would do nothing
/// a meaning, from the start where it is known, and else the one that somebody chose. See <see cref="OtherButtons"/>.
/// </summary>
public sealed class OtherRemotes
{
    private const int GatherMs = 250;
    private readonly MainWindow _window;
    private readonly List<string> _caught = [];
    private readonly DispatcherTimer _gather = new() { Interval = TimeSpan.FromMilliseconds(GatherMs) };
    private bool _learning;

    public OtherRemotes(MainWindow window, Remotes remotes)
    {
        _window = window;
        remotes.Loose += OnHid;
        _gather.Tick += (_, _) =>
        {
            _gather.Stop();
            if (!_learning || _caught.Count == 0) return;
            Learning = false;
            Caught?.Invoke(OtherButtons.Best(_caught));
        };
    }

    /// <summary>The next button is the one to assign, and does nothing else.</summary>
    public bool Learning { get => _learning; set { _learning = value; _gather.Stop(); if (value) _caught.Clear(); } }
    /// <summary>The button that was pressed.</summary>
    public event Action<string>? Caught;
    /// <summary>One was pressed that has its meaning already.</summary>
    public event Action? Works;
    public event Action? Cancelled;

    private List<AssignedButton> All => _window.Settings.RemoteButtons;
    private ButtonAction? Chosen(string id) => All.FirstOrDefault(b => b.Id == id) is { } b ? (ButtonAction)b.Action : null;

    public void Assign(string id, ButtonAction? action)
    {
        All.RemoveAll(b => b.Id == id);
        if (action is { } a) All.Add(new(id, (int)a));
        _window.Settings.Save();
    }

    public static string Name(string id) => OtherButtons.Name(id, code => KeyInterop.KeyFromVirtualKey(code) switch
    {
        >= Key.D0 and <= Key.D9 and var k => ((char)('0' + (k - Key.D0))).ToString(),
        Key.Return => "Enter", Key.Back => "Backspace", Key.Next => "Page down", Key.Prior => "Page up", Key.None => $"Key {code}",
        var k => k.ToString(),
    });

    private void Catch(string id)
    {
        _caught.Add(id);
        if (!_gather.IsEnabled) _gather.Start();
    }

    /// <summary>Tells the page that this button needs no help.</summary>
    public void Refuse() { if (_learning && _caught.Count == 0) Works?.Invoke(); }

    private static (int Code, bool Ctrl, bool Shift, bool Alt, bool Win) Read(KeyEventArgs e)
    {
        var m = Keyboard.Modifiers;
        return (KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key), m.HasFlag(ModifierKeys.Control), m.HasFlag(ModifierKeys.Shift), m.HasFlag(ModifierKeys.Alt),
            m.HasFlag(ModifierKeys.Windows) || Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin));
    }

    /// <summary>While a button is awaited, every key goes here first. Media keys come again as a command of Windows, so they pass. True when it was taken.</summary>
    public bool Learn(KeyEventArgs e)
    {
        if (!_learning) return false;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is >= Key.BrowserBack and <= Key.LaunchApplication2) return false;
        if (e.IsRepeat || key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.None or Key.ImeProcessed or Key.DeadCharProcessed) return true;
        var (code, ctrl, shift, alt, win) = Read(e);
        LearnKey(key, code, ctrl, shift, alt, win);
        return true;
    }

    internal void LearnKey(Key key, int code, bool ctrl, bool shift, bool alt, bool win)
    {
        var plain = !(ctrl || shift || alt || win);
        if (plain && key == Key.Escape) { Learning = false; Cancelled?.Invoke(); }
        else if (plain && key is Key.Up or Key.Down or Key.Left or Key.Right or Key.Enter or Key.Back or Key.PageUp or Key.PageDown or Key.Apps or Key.F1) Refuse();
        else Catch(OtherButtons.Key(code, ctrl, shift, alt, win));
    }

    /// <summary>A key that somebody assigned, or a shortcut of Media Center. True when it did something.</summary>
    public bool OnKey(KeyEventArgs e, bool writing, bool playing)
    {
        var (code, ctrl, shift, alt, win) = Read(e);
        return OnKey(code, ctrl, shift, alt, win, e.IsRepeat, writing, playing);
    }

    internal bool OnKey(int code, bool ctrl, bool shift, bool alt, bool win, bool repeat, bool writing, bool playing)
    {
        if (writing && OtherButtons.Writes(code, ctrl, alt, win)) return false;
        var action = Chosen(OtherButtons.Key(code, ctrl, shift, alt, win))
            ?? (OtherButtons.IsStart(code, ctrl, shift, alt, win) ? ButtonAction.Home : playing && OtherButtons.Shortcut(code, ctrl, shift, alt, win) is { } b ? RemoteActions.For(b) : null);
        if (action is not { } a) return false;
        if (!repeat || RemoteActions.Repeats(a)) _window.RemoteActions.Act(a, code);
        return true;
    }

    /// <summary>A command of Windows, from whatever button it came. True when it was taken.</summary>
    public bool OnApp(int command)
    {
        if (_learning)
        {
            if (command is 1 or (>= 7 and <= 14) or 46 or 47 or (>= 49 and <= 52)) Refuse();
            else Catch(OtherButtons.App(command));
            return true;
        }
        if (Chosen(OtherButtons.App(command)) is not { } a) return false;
        _window.RemoteActions.Act(a);
        return true;
    }

    /// <summary>A button Windows passes on to nobody. Only counts while VibeCast is in front.</summary>
    internal void OnHid(int page, int usage, bool down)
    {
        if (!_window.TakesButtons) return;
        var id = OtherButtons.Hid(page, usage);
        if (_learning)
        {
            if (!down) return;
            if (OtherButtons.Silent(page, usage) is RemoteButton.Up or RemoteButton.Down or RemoteButton.Left or RemoteButton.Right or RemoteButton.Ok or RemoteButton.Back) Refuse();
            else if (page != OtherButtons.ConsumerPage || !Comes(usage)) Catch(id);
            return;
        }
        if (Chosen(id) is { } a)
        {
            if (RemoteActions.Button(a) is { } same) _window.RemoteActions.Press(same, down);
            else if (down) _window.RemoteActions.Act(a, told: true);
            else if (a is ButtonAction.Apps or ButtonAction.Home) _window.MenuHold.Up();
        }
        else if (OtherButtons.Silent(page, usage) is { } b) _window.RemoteActions.Press(b, down);
    }

    /// <summary>Windows makes a command or a key of it, which has a meaning already.</summary>
    private static bool Comes(int usage) => usage is 0xE2 or 0xE9 or 0xEA or (>= 0xB0 and <= 0xB7 and not 0xB2) or 0xCD or 0x9C or 0x9D or 0x223 or 0x224;
}
