using System.Windows;
using System.Windows.Controls;

namespace VibeCast;

/// <summary>
/// A page of a plugin over whatever is on. Over VibeCast's own pages it is a part of the window, which moves as smoothly as they do. A film, a website
/// or a game has a window of its own that lies over those, so there it gets one too.
/// </summary>
internal sealed class OverPage
{
    private readonly MainWindow _window;
    private readonly Grid _layer;
    private readonly OverlayWindow _overlay;
    private readonly Grid _above = new();
    private readonly System.Windows.Threading.DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private Action? _closed;
    public event Action? Closed;

    /// <param name="layer">Where it lies in the window.</param>
    public OverPage(MainWindow window, Grid layer)
    {
        (_window, _layer, _overlay) = (window, layer, new OverlayWindow(window, _above));
        _tick.Tick += (_, _) => Settle();
    }

    public Screen? Page { get; private set; }
    public bool IsOpen => Page is not null;
    /// <summary>It has a window of its own now.</summary>
    internal bool Apart => _above.Children.Count > 0;
    internal Window Window => _overlay;

    public void Open(Screen page, Action? closed)
    {
        Close();
        var home = _window.KeepHome(); // Without this page over it, for something may be opened from here.
        (Page, _closed) = (page, closed);
        (_window.NeedsWindow ? _above : _layer).Children.Add(page);
        Reposition();
        System.Windows.Input.Keyboard.Focus(_window); // A website would keep what is typed.
        _tick.Start();
        _window.Playback.Covered(true);
        page.SetActive(true);
        page.OnShown();
        if (!home.IsCompleted) _ = Late(home);
    }

    /// <summary>It is seen once the picture of the home page under it has been taken. It already hears every button.</summary>
    private async Task Late(Task home)
    {
        _layer.Opacity = 0;
        await Task.WhenAny(home, Task.Delay(250));
        _layer.Opacity = 1;
    }

    /// <summary>What lies under it changed, so it may need its own window now, or none any more.</summary>
    public void Settle()
    {
        if (Page is not { } page || _window.NeedsWindow == Apart) return;
        var (from, to) = Apart ? (_above, _layer) : (_layer, _above);
        from.Children.Remove(page);
        to.Children.Add(page);
        if (!Apart) _overlay.Hide();
        Reposition();
    }

    public void Reposition()
    {
        if (!Apart) return;
        var (s, f) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(f.X, 0), f.Width, f.Height, s);
        _overlay.Raise();
    }

    public void Close()
    {
        if (Page is not { } page) return;
        var closed = _closed;
        (Page, _closed) = (null, null);
        _tick.Stop();
        page.SetActive(false);
        _layer.Children.Remove(page);
        _above.Children.Remove(page);
        _overlay.Hide();
        _window.Playback.Covered(false);
        try { page.Close(); closed?.Invoke(); }
        catch (Exception e) { PluginManager.Log("over", $"a page did not close well: {e}"); }
        Closed?.Invoke();
    }

    /// <summary>True when it was meant for this. Nothing gets past it, or it would move what lies under it.</summary>
    public bool OnNav(Nav key)
    {
        if (Page is not { } page) return false;
        if (key == Nav.Escape) { if (!page.OnEscape()) Close(); return true; }
        if (!page.OnNav(key) && key == Nav.Back) Close();
        return true;
    }
}
