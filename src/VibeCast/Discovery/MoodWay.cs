using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Finds something by mood. It asks one small question after another, each with two answers made of posters, and the wall below changes with every answer
/// and even while one only considers it. The answers move sliders, which can be opened at any time to set everything by hand.
/// </summary>
internal sealed class MoodWay : WallWay
{
    public override string Id => "mood";
    public override string Name => "Mood";
    public override string About => "Pick what you feel like, step by step, and watch the posters change.";
    public override string Mark => "M4 6.2h8.3a2.8 2.8 0 0 1 5.4 0H20v1.7h-2.3a2.8 2.8 0 0 1-5.4 0H4zM4 16.1h2.3a2.8 2.8 0 0 1 5.4 0H20v1.7h-8.3a2.8 2.8 0 0 1-5.4 0H4zM15 5.9a1.1 1.1 0 1 0 0 2.3 1.1 1.1 0 0 0 0-2.3zM9 15.8a1.1 1.1 0 1 0 0 2.3 1.1 1.1 0 0 0 0-2.3z";
    public override Mood Mood => Tone(_wish);

    /// <summary>Where the focus is: on the buttons above, on a question or the sliders, or on the posters that were found.</summary>
    private enum Spot { Buttons, Ask, Wall }
    private Spot _spot = Spot.Ask;
    private bool _sliders;
    private MoodWish _wish = new();
    private readonly Moods _moods;
    /// <summary>0 is what fits best, and every other number is another mix.</summary>
    private int _shuffle;
    private const int Some = 33, Most = 330, First = 16; // In the middle of the first ones.
    private int _count = Some;

    // The questions.
    private readonly List<(MoodStep Step, MoodWish Before)> _answered = [];
    /// <summary>Which answer has the focus: -1 is left, 1 is right, and 0 is that it does not matter.</summary>
    private int _side;
    private List<int> _left = [], _right = [];
    private readonly TextBlock _asks = Ui.Label("", 42, bold: true), _said = Ui.Label("", 22, Ui.Dim);
    private readonly ChipRow _either = new() { HoverFocus = false }, _buttons = new() { HoverFocus = false };
    private readonly Chip _mode;
    private readonly Grid _all = new(), _step = new();

    // The sliders.
    /// <summary>In the middle a slider does not matter.</summary>
    private sealed class Dial(MoodSlider kind, string low, string high, float step = 0.25f, bool turned = false)
    {
        public readonly MoodSlider Kind = kind;
        public readonly float Step = step;
        public readonly TextBlock From = Ui.Label(low, 21), To = Ui.Label(high, 21);
        public readonly Border Knob = new() { Width = 26, Height = 26, CornerRadius = new(13), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
        public readonly Border Fill = new() { Height = 6, CornerRadius = new(3), Background = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left };
        public readonly Border Box = Frame();
        public float Of(MoodWish w) => turned ? -w[Kind] : w[Kind];
        public MoodWish Set(MoodWish w, float to) => w.With(Kind, turned ? -to : to);
    }
    private static Border Frame() => new() { CornerRadius = new(16), Padding = new(24, 11, 24, 15), BorderThickness = new(2), BorderBrush = Brushes.Transparent, Background = Brushes.Transparent };
    private const double Track = 372;
    private readonly Dial[] _dials = [new(MoodSlider.Think, "Fun", "Thought-provoking"), new(MoodSlider.Light, "Light", "Dark", turned: true), new(MoodSlider.Tense, "Calm", "Intense"),
        new(MoodSlider.Hidden, "Well known", "Hidden gem"), new(MoodSlider.Age, "Classic", "New"), new(MoodSlider.Length, "Short", "Long"), new(MoodSlider.Series, "Films", "Series", 1)];
    private readonly Border _seenBox = Frame();
    private readonly TextBlock _seen = Ui.Label("", 21, bold: true);
    private readonly StackPanel _panel = new() { Width = 424, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(52, 122, 0, 0) };
    private int _dial;
    /// <summary>What was watched comes last, and only when something was.</summary>
    private int Dials => _dials.Length + (Page.Taste.Any ? 1 : 0);
    private static readonly (SeenWhen Seen, string Name)[] Seens = [(SeenWhen.Any, "New or seen before"), (SeenWhen.New, "New to you"), (SeenWhen.Before, "Seen before"), (SeenWhen.Recently, "Seen recently"), (SeenWhen.Long, "It's been a while")];

    public MoodWay(DiscoverScreen page) : base(page)
    {
        _moods = new(Atlas, page.Taste);
        Index = First;
        Button("Randomize", Randomize);
        Button("See more", More);
        _mode = Button("Sliders", Turn);
        Button("Start over", Restart);
        (_buttons.HorizontalAlignment, _buttons.VerticalAlignment, _buttons.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Top, new(72, 36, 0, 0));
        (_asks.HorizontalAlignment, _asks.VerticalAlignment, _asks.Margin) = (HorizontalAlignment.Center, VerticalAlignment.Top, new(0, 100, 0, 0));
        (_said.HorizontalAlignment, _said.VerticalAlignment, _said.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Top, new(0, 45, 72, 0));
        var either = _either.Add("Either", () => { Side(0); Answer(); }, 24);
        either.Margin = default;
        (_either.HorizontalAlignment, _either.VerticalAlignment, _either.Margin) = (HorizontalAlignment.Center, VerticalAlignment.Top, new(0, 325, 0, 0));
        foreach (var e in new UIElement[] { _asks, _either }) _step.Children.Add(e);

        foreach (var d in _dials)
        {
            var track = new Grid { Width = Track, Height = 26, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            track.Children.Add(new Border { Height = 6, CornerRadius = new(3), Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)) });
            track.Children.Add(new Rectangle { Width = 2, Height = 14, Fill = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)) });
            track.Children.Add(d.Fill);
            track.Children.Add(d.Knob);
            d.To.HorizontalAlignment = HorizontalAlignment.Right;
            d.Box.Child = Ui.Stack(new Grid { Width = Track, HorizontalAlignment = HorizontalAlignment.Left, Children = { d.From, d.To } }, track);
            var it = d;
            void By(System.Windows.Input.MouseEventArgs e) { _dial = Array.IndexOf(_dials, it); if (_spot != Spot.Ask) To(Spot.Ask); Set(it, (float)Math.Clamp(e.GetPosition(track).X / Track * 2 - 1, -1, 1)); }
            d.Box.MouseLeftButtonDown += (_, e) => { e.Handled = true; d.Box.CaptureMouse(); By(e); };
            d.Box.MouseMove += (_, e) => { if (d.Box.IsMouseCaptured) By(e); };
            d.Box.MouseLeftButtonUp += (_, e) => { e.Handled = true; d.Box.ReleaseMouseCapture(); };
            _panel.Children.Add(d.Box);
        }
        TextBlock Arrow(string s, HorizontalAlignment at) { var t = Ui.Label(s, 26, Ui.Dim); t.HorizontalAlignment = at; return t; }
        _seen.HorizontalAlignment = HorizontalAlignment.Center;
        _seenBox.Child = new Grid { Width = Track, HorizontalAlignment = HorizontalAlignment.Left, Children = { Arrow("‹", HorizontalAlignment.Left), _seen, Arrow("›", HorizontalAlignment.Right) } };
        _seenBox.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _seenBox.MouseLeftButtonUp += (_, e) => { e.Handled = true; _dial = _dials.Length; if (_spot != Spot.Ask) To(Spot.Ask); See(e.GetPosition(_seenBox).X < _seenBox.ActualWidth / 2 ? -1 : 1, round: true); };
        _panel.Children.Add(_seenBox);
        foreach (var e in new UIElement[] { _step, _panel, _said, _buttons }) _all.Children.Add(e);
    }

    private Chip Button(string name, Action does)
    {
        var chip = _buttons.Add(name, () => { if (_spot != Spot.Buttons) To(Spot.Buttons); does(); }, 20);
        (chip.Padding, chip.Margin) = (new(18, 7, 18, 9), new(0, 0, 8, 0));
        return chip;
    }

    public override FrameworkElement Controls => _all;
    public override Thickness Room => default;

    private static Mood Tone(MoodWish w)
    {
        var (light, tense) = (w[MoodSlider.Light] * 0.5f + 0.5f, w[MoodSlider.Tense] * 0.5f + 0.5f);
        var one = Vector3.Lerp(Vector3.Lerp(Rgb(0x1E3A8A), Rgb(0x9A1030), tense), Vector3.Lerp(Rgb(0x2AB8A0), Rgb(0xFF9A2A), tense), light);
        // What makes one think is a little more violet, and fun is warmer.
        one = Vector3.Lerp(one, w[MoodSlider.Think] > 0 ? Rgb(0x5A3AE0) : Rgb(0xFF6A8A), Math.Abs(w[MoodSlider.Think]) * 0.35f);
        return new(Vector3.Lerp(Rgb(0x05060E), Rgb(0x1E1A30), light), one, Vector3.Lerp(Rgb(0x5A2A9A), Rgb(0xFFC860), light * 0.8f));
    }

    // ---- Where everything is ----

    private const int Across = 11;
    private const float AskX = (Across - 1) / 2f * StepX, Low = -2.12f;
    private const float FanX = 2.35f, FanY = 0.98f;
    protected override float Away => 7.7f;
    protected override Vector3 Middle => new((Columns - 1) / 2f * StepX + Start, Low, 0);
    /// <summary>A short wall stands in the middle, except beside the sliders.</summary>
    private float Start => _sliders ? 0 : Math.Max(0, (Across - Columns) / 2f * StepX);
    protected override Vector3 Place(int i) => new(Start + i / Rows * StepX, Low + (1 - i % Rows) * StepY, 0);
    private const float Floor = Low - 1.5f * StepY - 0.02f;

    protected override Sight Sight(bool inside)
    {
        if (!inside) return new(new(AskX, Low - 0.78f, 9.6f), new(AskX, Low - 0.92f, 0), 0.012f, Floor, 40);
        // The focus stays where it is until the wall has to move for it.
        var first = Math.Min(AskX, Middle.X);
        var last = Math.Max(first, Place(Math.Max(0, Titles.Count - 1)).X - AskX + StepX * 0.6f);
        if (Titles.Count > 0) { var x = Place(Index).X; _x = Math.Clamp(Math.Clamp(_x, x - 2.4f, x + 2.4f), first, last); }
        return _spot == Spot.Wall || !_asking && _spot == Spot.Buttons ? new(new(_x, Low - 0.29f, Away), new(_x, Low - 0.355f, 0), 0.012f, Floor, 40)
            : _sliders ? new(new(1.49f, Low - 0.15f, 7.2f), new(1.49f, Low - 0.22f, 0), 0.012f, Floor, 40)
            : new(new(AskX, 0.05f, 8.2f), new(AskX, 0, 0), 0.004f, Clear: 40);
    }
    private float _x = AskX;
    /// <summary>The questions or sliders are in the picture, and not only the wall.</summary>
    private bool _asking = true;

    // ---- What was found ----

    /// <summary>The question that is asked now, or null when there is none left.</summary>
    private MoodStep? Step { get; set; }
    /// <summary>Of what was watched there may be so little that a question has only one answer. Then it is left out.</summary>
    private bool Asks(MoodStep s) => s.Fits(_wish, Page.Taste) && (_wish.Seen is SeenWhen.Any or SeenWhen.New || new[] { s.Left, s.Right }.All(a => _moods.Find(a.Then(_wish), 1).Count > 0));

    /// <summary>What the wish would be with the answer in focus.</summary>
    private MoodWish Considered => _spot == Spot.Ask && !_sliders && Step is { } s && _side != 0 ? (_side < 0 ? s.Left : s.Right).Then(_wish) : _wish;

    private void Find(float lasts = 0.8f)
    {
        var wish = Considered;
        var fans = _asking && !_sliders && Step is not null;
        var next = _moods.Find(wish, _count, _shuffle, fans ? _left.Concat(_right).ToHashSet() : null);
        // What still fits stays where it is.
        Titles = Moods.Settle(Titles, next);
        Index = Math.Clamp(Index, 0, Math.Max(0, Titles.Count - 1));
        Fly(lasts);
        Page.Do(s => s.Tint(Tone(wish)));
    }

    private void Fly(float lasts)
    {
        var to = new Dictionary<int, Pose>();
        for (var i = 0; i < Titles.Count; i++) to[Titles[i]] = new(Place(i));
        var asked = _asking && !_sliders && Step is not null;
        if (asked) foreach (var side in new[] { -1, 1 }) Fan(side, to);
        Page.Do(s =>
        {
            s.Arrange(to, lasts, glide: true);
            s.Darken(i => asked && _spot == Spot.Ask && _side != 0 && (_side < 0 ? _right : _left).Contains(i) ? 0.6f : 0);
            s.Light(i => Page.Taste.Knows(i) ? 0.28f : 0);
        });
    }

    /// <summary>Three posters like a hand of cards stand for an answer. The one in focus opens and comes nearer.</summary>
    private void Fan(int side, Dictionary<int, Pose> to)
    {
        var titles = side < 0 ? _left : _right;
        var on = _spot == Spot.Ask && _side == side;
        for (var k = 0; k < titles.Count; k++)
        {
            var at = k == 0 ? 0 : k == 1 ? -1 : 1;
            var spread = on ? 0.78f : 0.58f;
            to[titles[k]] = new(new(AskX + side * FanX + at * spread, FanY - Math.Abs(at) * 0.07f + (on ? 0.03f : 0), (on ? 0.55f : 0) - Math.Abs(at) * 0.22f), k == 0 ? 1.62f : 1.42f, side * -0.12f, 0, at * (on ? -0.13f : -0.09f));
        }
    }

    /// <summary>The next question, with well known titles that show what its answers mean.</summary>
    private void Ask()
    {
        (_left, _right) = ([], []);
        Step = MoodStep.All.FirstOrDefault(s => _answered.All(a => a.Step != s) && Asks(s));
        if (Step is { } s)
        {
            // What fits an answer best, among what fits everything before. Three of different kinds say more than three alike.
            List<int> For(MoodAnswer a, List<int> without)
            {
                var best = _moods.Find(a.Then(_wish), 45, _shuffle + 1 + _answered.Count, without.ToHashSet());
                return [.. best.DistinctBy(i => Atlas.Titles[i].Main).Concat(best).Distinct().Take(3)];
            }
            _left = For(s.Left, []);
            _right = For(s.Right, _left);
        }
        _side = 0;
    }

    // ---- Steps ----

    private void Side(int side)
    {
        if (_side == side && _spot == Spot.Ask) return;
        (_side, _spot) = (side, Spot.Ask);
        Find(0.65f);
        Say();
    }

    private void Answer()
    {
        if (Step is not { } s) return;
        var was = _wish;
        _wish = Considered;
        _answered.Add((s, was));
        // Nothing is left to ask, or so little is left that asking makes no sense.
        Ask();
        if (Step is null || _moods.Find(_wish, 7).Count < 7) { Step = null; To(Spot.Wall); return; }
        Find();
        Say();
    }

    /// <summary>One question back, with what its answer changed. What was set by hand stays.</summary>
    private bool Undo()
    {
        if (_answered.Count == 0) return false;
        var (step, before) = _answered[^1];
        _answered.RemoveAt(_answered.Count - 1);
        _wish = step.Undo(_wish, before);
        Ask();
        Find();
        Say();
        return true;
    }

    private void To(Spot spot)
    {
        var asking = spot == Spot.Ask || spot == Spot.Buttons && _asking;
        if (spot == Spot.Ask && !_sliders && Step is null) { _asking = true; _spot = spot; if (!Undo()) Ask(); }
        var turns = asking != _asking;
        (_spot, _asking) = (spot, asking);
        if (turns || !_sliders && asking) Find();
        // From the questions one comes to the first posters, and back to where one was.
        View(0.4f);
        Say();
    }

    private void View(float pace)
    {
        var title = _spot == Spot.Wall && Titles.Count > 0 ? Titles[Index] : -1;
        Page.Do(s => { s.Select(title); s.Look(Sight(true), pace); });
        Page.Tell(title, _spot == Spot.Wall && title < 0 ? "Nothing fits. Change something, or start over." : null);
    }

    // ---- The buttons ----

    private void Randomize()
    {
        _shuffle++;
        (_count, Index, _x) = (Some, First, AskX);
        // Every poster is another one, also those that would fit again.
        if (_asking && !_sliders && Step is not null) { var side = _side; Ask(); _side = side; }
        Titles = [];
        Find(0.9f);
        View(0.45f);
        Say();
    }

    private void More()
    {
        if (_spot != Spot.Wall && _asking) { To(Spot.Wall); return; }
        var had = Titles.Count;
        Grow();
        _spot = Spot.Wall;
        // To the first of the new ones.
        Focus(Titles.Count > had ? had : Titles.Count - 1, 0.5f);
        Say();
    }

    private bool Grow()
    {
        if (Titles.Count < _count || _count >= Most) return false;
        _count += Some;
        Find(0.7f);
        return true;
    }

    private void Turn()
    {
        _sliders = !_sliders;
        (_side, _dial) = (0, 0);
        if (!_sliders) Ask();
        _asking = true;
        To(Spot.Ask);
        Find();
    }

    private void Restart()
    {
        (_wish, _shuffle, _count, Index, _x) = (new(), 0, Some, First, AskX);
        _answered.Clear();
        Ask();
        _asking = true;
        To(Spot.Ask);
        Find();
    }

    // ---- Sliders ----

    private void Set(Dial d, float to)
    {
        to = Math.Clamp(MathF.Round(to / d.Step) * d.Step, -1, 1);
        if (to != d.Of(_wish)) { _wish = d.Set(_wish, to); Changed(); }
        Say();
    }

    private void See(int by, bool round = false)
    {
        var at = Array.FindIndex(Seens, s => s.Seen == _wish.Seen) + by;
        at = round ? (at + Seens.Length) % Seens.Length : Math.Clamp(at, 0, Seens.Length - 1);
        if (Seens[at].Seen != _wish.Seen) { _wish = _wish.With(Seens[at].Seen); Changed(); }
        Say();
    }

    private void Changed() { (_count, Index, _x) = (Some, First, AskX); Find(0.65f); }

    // ---- What is said ----

    /// <summary>What the answers and sliders say so far, in a few words.</summary>
    private string Said()
    {
        var parts = _dials.Where(d => d.Of(_wish) != 0).Select(d => d.Of(_wish) < 0 ? d.From.Text : d.To.Text).ToList();
        if (_wish.Seen != SeenWhen.Any) parts.Add(Seens.First(s => s.Seen == _wish.Seen).Name);
        return string.Join("   ·   ", parts);
    }

    private void Say()
    {
        var step = Step;
        var asks = _asking && !_sliders && step is not null;
        if (asks) _asks.Text = step!.Asks;
        Shows(_step, asks && Inside);
        Shows(_panel, _asking && _sliders);
        _said.Text = Said();
        Shows(_said, !(_asking && _sliders));
        _mode.Label = _sliders ? "Step by step" : "Sliders";
        _either.Active = asks && _spot == Spot.Ask && _side == 0;
        _buttons.Active = _spot == Spot.Buttons;
        foreach (var d in _dials)
        {
            var value = d.Of(_wish);
            var x = (value + 1) / 2 * (Track - 26);
            d.Knob.Margin = new(x, 0, 0, 0);
            const double middle = Track / 2;
            (d.Fill.Width, d.Fill.Margin) = (Math.Abs(x + 13 - middle), new(Math.Min(x + 13, middle), 0, 0, 0));
            d.From.Opacity = value > 0 ? 0.4 : value < 0 ? 1 : 0.75;
            d.To.Opacity = value < 0 ? 0.4 : value > 0 ? 1 : 0.75;
            Lit(d.Box, d == _dials.ElementAtOrDefault(_dial));
        }
        _seen.Text = Seens.First(s => s.Seen == _wish.Seen).Name;
        _seenBox.Visibility = Page.Taste.Any ? Visibility.Visible : Visibility.Collapsed;
        Lit(_seenBox, _dial == _dials.Length);
        var asked = !asks ? 0 : _answered.Count + MoodStep.All.Count(s => _answered.All(a => a.Step != s) && Asks(s));
        if (Inside) Page.Progress(asks ? _answered.Count : 0, asks ? asked : 0);
        Page.Hint();
    }

    private void Lit(Border box, bool on)
    {
        on &= _spot == Spot.Ask && Inside;
        box.Background = new SolidColorBrush(Color.FromArgb((byte)(on ? 46 : 0), 255, 255, 255));
        box.BorderBrush = on ? Ui.Accent : Brushes.Transparent;
    }

    private static void Shows(UIElement e, bool on)
    {
        if (e.IsHitTestVisible == on && e.Opacity == (on ? 1 : 0)) return;
        e.IsHitTestVisible = on;
        Ui.Animate(e, UIElement.OpacityProperty, on ? 1 : 0, on ? 300 : 160);
    }

    public override IEnumerable<SpaceWord> Words
    {
        get
        {
            if (!Inside || !_asking || _sliders || Step is not { } s) yield break;
            foreach (var (side, name) in new[] { (-1, s.Left.Name), (1, s.Right.Name) })
            {
                var on = _spot == Spot.Ask && _side == side;
                yield return new(name, new(AskX + side * FanX, -0.1f, 0.3f), on ? 38 : 30, on ? 1 : _side == 0 ? 0.9 : 0.5);
            }
        }
    }

    // ---- Coming, going and keys ----

    public override void Show()
    {
        base.Leave();
        var was = _asking;
        _asking = false; // Only the wall stands behind the question of the page.
        Find(1);
        _asking = was;
        Page.Do(s => { s.Select(-1); s.Look(Sight(false), 0.9f); });
    }

    public override void Enter()
    {
        base.Enter();
        if (_asking && !_sliders && Step is null) Ask();
        Find(0.9f);
        View(0.6f);
        Say();
    }
    public override void Leave() { base.Leave(); Page.Progress(0, 0); }

    protected override void Focus(int index, float pace = 0.3f)
    {
        if (_spot != Spot.Wall) { View(pace); return; }
        base.Focus(index, pace);
    }

    protected override bool Edge(Nav key)
    {
        if (key == Nav.Up) To(Spot.Buttons);
        else if (key == Nav.Left && _sliders) To(Spot.Ask);
        else if (key == Nav.Right && Index / Rows == Columns - 1 && Grow()) Focus(Index + Rows);
        return true;
    }

    public override bool OnNav(Nav key)
    {
        if (key == Nav.PlayPause) { Randomize(); return true; }
        switch (_spot)
        {
            case Spot.Buttons:
                switch (key)
                {
                    case Nav.Left or Nav.Right: _buttons.OnNav(key); return true;
                    case Nav.Select: _buttons.OnNav(key); return true;
                    case Nav.Down or Nav.Back: To(_asking ? Spot.Ask : Spot.Wall); return true;
                    case Nav.Up: return true;
                }
                return false;
            case Spot.Wall:
                if (key == Nav.Back) { To(Spot.Ask); return true; }
                return base.OnNav(key);
        }
        if (_sliders)
            switch (key)
            {
                case Nav.Up when _dial == 0: To(Spot.Buttons); return true;
                case Nav.Up or Nav.Down: _dial = Math.Clamp(_dial + (key == Nav.Up ? -1 : 1), 0, Dials - 1); Say(); return true;
                case Nav.Left or Nav.Right when _dial == _dials.Length: See(key == Nav.Left ? -1 : 1); return true;
                case Nav.Left or Nav.Right: var d = _dials[_dial]; Set(d, d.Of(_wish) + (key == Nav.Left ? -d.Step : d.Step)); return true;
                case Nav.Select: To(Spot.Wall); return true;
            }
        else
            switch (key)
            {
                case Nav.Left or Nav.Right: Side(Math.Clamp(_side + (key == Nav.Left ? -1 : 1), -1, 1)); return true;
                case Nav.Select: Answer(); return true;
                case Nav.Up: _side = 0; To(Spot.Buttons); return true;
                case Nav.Down: _side = 0; To(Spot.Wall); return true;
                case Nav.Back: return Undo();
            }
        return false;
    }

    public override void Click(int title)
    {
        if (_asking && !_sliders && (_left.Contains(title) || _right.Contains(title))) { Side(_left.Contains(title) ? -1 : 1); Answer(); return; }
        if (!Titles.Contains(title)) return;
        if (_spot != Spot.Wall) { _side = 0; To(Spot.Wall); }
        base.Click(title);
    }

    public override bool Zoom(int by) => _spot != Spot.Wall || base.Zoom(by);

    public override IEnumerable<(string, string)> Hints => _spot switch
    {
        Spot.Wall => [("OK", "Details"), ("Play", "Randomize"), ("Back", _sliders ? "Sliders" : "Questions")],
        Spot.Buttons => [("OK", "Select")],
        _ when _sliders => [("←  →", "Change"), ("OK", "Results"), ("Play", "Randomize")],
        _ => [("OK", _side == 0 ? "Skip" : "Choose"), ("↓", "Results"), ("Play", "Randomize")],
    };
}
