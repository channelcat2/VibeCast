using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A few sliders for what one is in the mood for. The wall beside them changes with each move.</summary>
internal sealed class MoodWay : WallWay
{
    public override string Id => "mood";
    public override string Name => "Mood";
    public override string About => "Set the mood with a few sliders, and the wall fills with what fits.";
    public override string Mark => "M4 6.2h8.3a2.8 2.8 0 0 1 5.4 0H20v1.7h-2.3a2.8 2.8 0 0 1-5.4 0H4zM4 16.1h2.3a2.8 2.8 0 0 1 5.4 0H20v1.7h-8.3a2.8 2.8 0 0 1-5.4 0H4zM15 5.9a1.1 1.1 0 1 0 0 2.3 1.1 1.1 0 0 0 0-2.3zM9 15.8a1.1 1.1 0 1 0 0 2.3 1.1 1.1 0 0 0 0-2.3z";
    public override Mood Mood => Tone();

    /// <summary>Each goes from -1 to 1 in steps. In the middle it does not matter.</summary>
    private sealed class Dial(string low, string high, float step)
    {
        public readonly string Low = low, High = high;
        public readonly float Step = step;
        public float Value;
        public readonly TextBlock From = Ui.Label(low, 21), To = Ui.Label(high, 21);
        public readonly Border Knob = new() { Width = 26, Height = 26, CornerRadius = new(13), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
        public readonly Border Fill = new() { Height = 6, CornerRadius = new(3), Background = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left };
        public readonly Border Box = new() { CornerRadius = new(16), Padding = new(24, 13, 24, 17), BorderThickness = new(2), BorderBrush = Brushes.Transparent };
    }
    private const double Track = 372;
    private readonly Dial[] _dials = [new("Dark", "Light", 0.25f), new("Calm", "Intense", 0.25f), new("Well known", "Hidden gem", 0.25f), new("Classic", "New", 0.25f), new("Short", "Long", 0.25f), new("Films", "Series", 1)];
    private readonly StackPanel _panel = new() { Width = 424, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    private int _dial;
    private bool _wall;

    public MoodWay(DiscoverScreen page) : base(page)
    {
        foreach (var d in _dials)
        {
            var track = new Grid { Width = Track, Height = 26, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 9, 0, 0) };
            track.Children.Add(new Border { Height = 6, CornerRadius = new(3), Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)) });
            track.Children.Add(new Rectangle { Width = 2, Height = 14, Fill = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)) });
            track.Children.Add(d.Fill);
            track.Children.Add(d.Knob);
            d.To.HorizontalAlignment = HorizontalAlignment.Right;
            d.Box.Child = Ui.Stack(new Grid { Width = Track, HorizontalAlignment = HorizontalAlignment.Left, Children = { d.From, d.To } }, track);
            d.Box.Background = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255));
            var it = d;
            void By(System.Windows.Input.MouseEventArgs e) { _dial = Array.IndexOf(_dials, it); _wall = false; Set(it, (float)Math.Clamp(e.GetPosition(track).X / Track * 2 - 1, -1, 1)); }
            d.Box.MouseLeftButtonDown += (_, e) => { e.Handled = true; d.Box.CaptureMouse(); By(e); };
            d.Box.MouseMove += (_, e) => { if (d.Box.IsMouseCaptured) By(e); };
            d.Box.MouseLeftButtonUp += (_, e) => { e.Handled = true; d.Box.ReleaseMouseCapture(); };
            _panel.Children.Add(d.Box);
        }
        Look();
    }

    public override FrameworkElement Controls => _panel;
    protected override Vector3 Middle => new(0.95f, 0.38f, 0);
    private const int Shown = 21;

    private Mood Tone()
    {
        var (light, tense) = ((_dials?[0].Value ?? 0) * 0.5f + 0.5f, (_dials?[1].Value ?? 0) * 0.5f + 0.5f);
        var one = Vector3.Lerp(Vector3.Lerp(Rgb(0x1E3A8A), Rgb(0x9A1030), tense), Vector3.Lerp(Rgb(0x2AB8A0), Rgb(0xFF9A2A), tense), light);
        return new(Vector3.Lerp(Rgb(0x05060E), Rgb(0x1E1A30), light), one, Vector3.Lerp(Rgb(0x5A2A9A), Rgb(0xFFC860), light * 0.8f));
    }

    private void Set(Dial d, float to)
    {
        to = MathF.Round(to / d.Step) * d.Step;
        if (to != d.Value) { d.Value = to; Fill(); Build(0.75f); Page.Do(s => { s.Select(-1); s.Tint(Tone()); s.Look(Sight(true), 0.5f); }); Page.Tell(-1); }
        Look();
        Page.Hint();
    }

    private void Look()
    {
        foreach (var d in _dials)
        {
            var x = (d.Value + 1) / 2 * (Track - 26);
            d.Knob.Margin = new(x, 0, 0, 0);
            var middle = Track / 2;
            (d.Fill.Width, d.Fill.Margin) = (Math.Abs(x + 13 - middle), new(Math.Min(x + 13, middle), 0, 0, 0));
            var on = !_wall && d == _dials[_dial] && Inside;
            d.Box.Background = new SolidColorBrush(Color.FromArgb((byte)(on ? 46 : 0), 255, 255, 255));
            d.Box.BorderBrush = on ? Ui.Accent : Brushes.Transparent;
            d.From.Opacity = d.Value > 0 ? 0.4 : d.Value < 0 ? 1 : 0.75;
            d.To.Opacity = d.Value < 0 ? 0.4 : d.Value > 0 ? 1 : 0.75;
        }
    }

    private float Fits(AtlasTitle t)
    {
        static float Near(float wants, float has) => wants == 0 ? 0 : -Math.Abs(wants - has) * (0.4f + Math.Abs(wants));
        var length = t.Series ? 0.4f : t.Minutes == 0 ? 0 : Math.Clamp((t.Minutes - 110) / 45f, -1, 1);
        var age = Math.Clamp((t.Year - 1990) / 34f, -1, 1);
        // In the middle: what people know.
        var known = _dials[2].Value == 0 ? t.Fame * 0.9f : _dials[2].Value < 0 ? Near(_dials[2].Value, 1 - t.Fame * 2) * 1.6f : -Math.Abs(t.Fame - (0.86f - _dials[2].Value * 0.34f)) * 2.6f + t.Awards * 0.02f;
        return Near(_dials[0].Value, t.Light) * 1.3f + Near(_dials[1].Value, t.Tense) * 1.3f + known + Near(_dials[3].Value, age) * 1.2f + Near(_dials[4].Value, length) * 0.9f + Page.Taste.Likely(t.Index) * 0.5f
            - (Page.Taste.Knows(t.Index) ? 0.6f : 0) - (_dials[5].Value != 0 && t.Series != _dials[5].Value > 0 ? 50 : 0) + (t.Index * 7919 % 101) * 0.0012f;
    }

    private void Fill()
    {
        // Not the same series of films again and again.
        var names = new HashSet<string>();
        Titles = Atlas.Titles.Where(t => t.Fame > 0.35f && t.Year <= DateTime.Today.Year).OrderByDescending(Fits).Where(t => names.Add(t.Name.Split(':')[0].TrimEnd(' ', '1', '2', '3', '4', '5', '6', '7', '8', '9', 'I', 'V'))).Take(Shown).Select(t => t.Index).ToList();
        Index = 10;
    }

    protected override Sight Sight(bool inside) => inside ? new(new(0, 0.1f, 7.2f), new(0, 0, 0), 0.016f, -1.32f, 40) : new(new(1f, -0.45f, 8.4f), new(1f, -0.55f, 0), 0.016f, -1.32f, 40);

    public override void Show() { _wall = false; if (Titles.Count == 0) Fill(); base.Show(); Look(); }
    public override void Enter() { base.Enter(); Page.Do(s => s.Select(-1)); Page.Tell(-1); Look(); }

    public override bool OnNav(Nav key)
    {
        if (_wall)
        {
            if (key == Nav.Back || key == Nav.Left && Index / Rows == 0) { _wall = false; Page.Do(s => s.Select(-1)); Page.Tell(-1); Look(); Page.Hint(); return true; }
            return base.OnNav(key);
        }
        var d = _dials[_dial];
        switch (key)
        {
            case Nav.Up or Nav.Down: _dial = Math.Clamp(_dial + (key == Nav.Up ? -1 : 1), 0, _dials.Length - 1); Look(); return true;
            case Nav.Left: Set(d, Math.Max(-1, d.Value - d.Step)); return true;
            case Nav.Right: Set(d, Math.Min(1, d.Value + d.Step)); return true;
            case Nav.Select: _wall = true; Focus(Index); Look(); Page.Hint(); return true;
        }
        return false;
    }
    public override void Click(int title) { _wall = true; base.Click(title); Look(); Page.Hint(); }
    public override bool Zoom(int by) => true;
    public override IEnumerable<(string, string)> Hints => _wall ? [("OK", "Details"), ("Back", "Sliders")] : [("←  →", "Change"), ("OK", "Choose a title")];
}
