using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace VibeCast;

/// <summary>
/// Controls drawn over the video. A separate window, because nothing in the main window can appear above native video.
/// It is hidden while a film plays, so Windows has only the video to compose.
/// </summary>
public sealed class OverlayWindow : Window
{
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly Window _main;

    /// <param name="glass">Windows puts it together with what is under it, which is much faster while something moves in it. Clicks don't fall through where nothing
    /// is, and it needs a graphics card.</param>
    public OverlayWindow(Window owner, FrameworkElement content, bool glass = false)
    {
        Glass = glass;
        _main = owner;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = !glass;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        ResizeMode = ResizeMode.NoResize;
        Content = new Grid { LayoutTransform = _scale, Children = { content } };
        // Never take the keyboard away from the main window.
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLongPtrW(h, -20, GetWindowLongPtrW(h, -20) | 0x08000000 | 0x80);
            if (glass) Glasslike.Make(HwndSource.FromHwnd(h));
        };
    }

    internal bool Glass { get; }

    /// <summary>Place and size in screen units. The scale matches the main window's.</summary>
    public void ShowAt(Point topLeft, double width, double height, double scale)
    {
        (_scale.ScaleX, _scale.ScaleY) = (scale, scale);
        (Left, Top, Width, Height) = (topLeft.X, topLeft.Y, width, height);
        // Only allowed once the main window is on screen. Above the windows of other programs it stands alone, or it would bring the main window up with it.
        if (Topmost) Owner = null; else Owner ??= _main;
        _turn++;
        if (IsVisible)
        {
            if (_leaving && Content is UIElement back) Ui.Animate(back, OpacityProperty, 1, 120);
            _leaving = false;
            return;
        }
        _leaving = false;
        if (Content is UIElement content)
        {
            content.BeginAnimation(OpacityProperty, null);
            content.Opacity = Glass ? 1 : 0; // Its first picture is an empty one.
            if (!Glass) Ui.Animate(content, OpacityProperty, 1, 220, 0, AppearAfter);
            AppearAfter = 0;
        }
        if (!Glass) { Show(); return; }
        // Windows shows it once WPF has drawn something, so that nothing black flashes up.
        var (window, pictures, turn) = (new WindowInteropHelper(this).EnsureHandle(), 0, _turn);
        Glasslike.Hide(window, true);
        Show();
        CompositionTarget.Rendering += Drawn;
        void Drawn(object? s, EventArgs e)
        {
            if (++pictures < 3 && turn == _turn) return;
            CompositionTarget.Rendering -= Drawn;
            Glasslike.Hide(window, false);
        }
    }

    private int _turn;
    private bool _leaving;
    /// <summary>It is up, and not on its way out.</summary>
    internal bool Open => IsVisible && !_leaving;

    /// <summary>Fades out, and is hidden once nothing of it is left. Shown again meanwhile, it stays.</summary>
    internal async void Vanish(int ms)
    {
        if (!Open) return;
        _leaving = true;
        var turn = ++_turn;
        if (Content is UIElement content) Ui.Animate(content, OpacityProperty, 0, ms);
        await System.Threading.Tasks.Task.Delay(ms + 20);
        if (turn != _turn) return;
        _leaving = false;
        Hide();
    }

    /// <summary>Gives its content back, for another window.</summary>
    internal void Release() { if (Content is Grid all) all.Children.Clear(); }

    /// <summary>Off the screen without waiting for anything, so that no click lands on it. It is still shown as far as WPF knows, and comes back at once.</summary>
    internal void Park() => Left = -32000;

    /// <summary>How long it waits, in milliseconds, before it fades in the next time it is shown.</summary>
    public int AppearAfter { get; set; }

    /// <summary>The mouse goes through all of it, to what lies under it. Once it has a window.</summary>
    internal void LetClicksThrough() { var h = new WindowInteropHelper(this).Handle; SetWindowLongPtrW(h, -20, GetWindowLongPtrW(h, -20) | 0x20); }

    /// <summary>In front of the program's other windows, without taking the keyboard.</summary>
    public void Raise() => SetWindowPos(new WindowInteropHelper(this).Handle, 0, 0, 0, 0, 0, Topmost ? 0x213u : 0x13);

    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] private static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32")] private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
}
