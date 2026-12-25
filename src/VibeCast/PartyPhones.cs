using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using QRCoder;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The code on the screen that a phone scans to take part in the party: for one's own phone, or for guests. It is there as long as somebody looks at it.</summary>
internal sealed class PartyPhones
{
    internal const string Icon = "M8 2.5H16A2 2 0 0 1 18 4.5V19.5A2 2 0 0 1 16 21.5H8A2 2 0 0 1 6 19.5V4.5A2 2 0 0 1 8 2.5M11 18.5H13";
    /// <summary>The server gives one's own code for ten minutes, and the same one until half of that is over.</summary>
    private static readonly TimeSpan Again = TimeSpan.FromMinutes(4), AfterWrong = TimeSpan.FromSeconds(15);

    private readonly Together _together;
    private readonly ServerLink _link;
    private readonly DispatcherTimer _again = new() { Interval = Again };
    private HashSet<string> _had = [];
    private int _asked;

    internal bool On { get; private set; }
    internal bool Guest { get; private set; }
    /// <summary>What the picture holds. Null until the server has answered.</summary>
    internal string? Link { get; private set; }
    /// <summary>Its certificate is one that phones don't know, so their browser warns.</summary>
    internal bool Warns { get; private set; }
    internal string? Wrong { get; private set; }
    /// <summary>One's own phone just used the code, which is gone with that.</summary>
    internal bool Connected { get; private set; }
    internal event Action? Changed;

    internal PartyPhones(Together together, ServerLink link)
    {
        (_together, _link) = (together, link);
        _again.Tick += (_, _) => Ask();
        together.Changed += Look;
    }

    internal void Show(bool guest)
    {
        (On, Guest, Link, Wrong, Connected) = (true, guest, null, null, false);
        _had = Mine();
        Ask();
        Changed?.Invoke();
    }

    internal void Close()
    {
        if (!On) return;
        (On, Link, Wrong, Connected) = (false, null, null, false);
        _asked++;
        _again.Stop();
    }

    private HashSet<string> Mine() => [.. _together.Party?.Phones?.Where(p => p.Of is not null && p.Of == _link.Me?.Id).Select(p => p.Id) ?? []];

    private void Look()
    {
        if (!On || Guest || Connected) return;
        var now = Mine();
        var came = Link is not null && now.Except(_had).Any();
        _had = now;
        if (!came) return;
        (Connected, Link) = (true, null);
        _again.Stop();
        Changed?.Invoke();
    }

    private async void Ask()
    {
        var mine = ++_asked;
        _again.Stop();
        PhonePass? pass = null;
        string? wrong = null;
        var client = _link.Client;
        try { pass = client is null ? null : await client.Phone(Guest); }
        catch (ServerRefused e) { wrong = e.Status == System.Net.HttpStatusCode.NotFound ? "The server needs a newer version of VibeCast for this." : e.Message; }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { }
        if (!On || mine != _asked) return;
        (Link, Warns, Wrong) = (pass?.Link(client!.Address), pass is { Address: null }, pass is null ? wrong ?? "The server isn't responding." : null);
        _again.Interval = pass is null ? AfterWrong : Again;
        _again.Start();
        Changed?.Invoke();
    }

    /// <summary>The code, or why there is none, and what it is for beside it.</summary>
    internal FrameworkElement Body(string about)
    {
        const double size = 300;
        FrameworkElement code;
        if (Link is { } link) code = Draw(link, size);
        else
        {
            var words = Connected ? Ui.Stack(MenuIcons.Draw(MenuIcons.Check, 96, Ui.Accent, 2.6), Ui.Label("Your phone is connected", 24, bold: true).Margin(0, 14, 0, 0)) : Ui.Stack(Ui.Label(Wrong ?? "Getting the code…", 21, Ui.Dim, maxWidth: size - 60));
            foreach (FrameworkElement w in words.Children) w.HorizontalAlignment = HorizontalAlignment.Center;
            words.VerticalAlignment = VerticalAlignment.Center;
            code = new System.Windows.Controls.Border { Width = size, Height = size, CornerRadius = new CornerRadius(22), Background = Ui.PanelHigh, Child = words };
        }
        var said = Ui.Label(about, 25, Ui.Dim, maxWidth: 520).Margin(36, 0, 0, 0);
        said.VerticalAlignment = VerticalAlignment.Center;
        return new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { code, said } };
    }

    /// <summary>The code, dark on white with the white edge that cameras need.</summary>
    internal static FrameworkElement Draw(string link, double size)
    {
        using var made = QRCodeGenerator.GenerateQrCode(link, QRCodeGenerator.ECCLevel.M);
        var dots = made.ModuleMatrix; // With an edge of four around it.
        var all = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var g = all.Open())
            for (var y = 0; y < dots.Count; y++)
                for (var x = 0; x < dots.Count; x++)
                {
                    if (!dots[y][x]) continue;
                    var from = x;
                    while (x + 1 < dots.Count && dots[y][x + 1]) x++;
                    g.BeginFigure(new Point(from, y), true, true);
                    g.PolyLineTo([new(x + 1, y), new(x + 1, y + 1), new(from, y + 1)], false, false);
                }
        all.Freeze();
        // Whole points of the screen for each dot would leave gaps on scaled displays, so the shape is drawn as one.
        return new Code(all, dots.Count) { Width = size, Height = size };
    }

    private sealed class Code(Geometry dots, int across) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(Brushes.White, null, new Rect(RenderSize), 22, 22);
            dc.PushTransform(new ScaleTransform(ActualWidth / across, ActualHeight / across));
            dc.DrawGeometry(Brushes.Black, null, dots);
            dc.Pop();
        }
    }
}
