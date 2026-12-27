using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using VibeCast.Core;

namespace VibeCast;

/// <summary>How far one is in the season: in words, and as a bar with a piece for each episode.</summary>
public sealed class SeasonStrip : Grid
{
    private readonly TextBlock _head = Ui.Label("", 24, bold: true), _rest = Ui.Label("", 22, Showcase.Soft).Margin(18, 0, 0, 0), _all = Ui.Label("", 20, Ui.Dim);
    private readonly StackPanel _words, _copies = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(26, 0, 0, 0) };
    private readonly Pieces _bar = new();
    private int? _season;

    /// <summary>The piece of this episode was clicked.</summary>
    public event Action<int>? Picked;

    public SeasonStrip()
    {
        (Height, VerticalAlignment, Opacity) = (66, VerticalAlignment.Top, 0);
        _words = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Children = { _head, _rest, _copies } };
        (_rest.VerticalAlignment, _head.VerticalAlignment) = (VerticalAlignment.Bottom, VerticalAlignment.Bottom);
        (_all.HorizontalAlignment, _all.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Top);
        _all.Margin(0, 4, 0, 0);
        _bar.VerticalAlignment = VerticalAlignment.Bottom;
        Children.Add(_words);
        Children.Add(_all);
        Children.Add(_bar);
        _bar.MouseLeftButtonUp += (_, e) => { if (_bar.At(e.GetPosition(_bar).X) is { } i) { e.Handled = true; Picked?.Invoke(i); } };
    }

    /// <param name="season">Another one than before fills from the start. The same one goes on from where it was.</param>
    public void Show(int season, IReadOnlyList<PlexItem> episodes, SeasonProgress p, int watched, int all)
    {
        var (other, first) = (_season != season, _season is null);
        _season = season;
        if (_head.Text != p.Head || _rest.Text != p.Rest)
        {
            (_head.Text, _rest.Text) = (p.Head, p.Rest);
            Ui.Animate(_words, OpacityProperty, 1, 260, 0);
        }
        _all.Text = watched == all ? "Whole series watched" : $"Whole series: {watched} of {all} watched";
        _bar.Show(episodes.Select(e => e.ViewOffset > 0 ? Math.Max(0.08, e.Progress) : e.IsWatched ? 1.0 : 0).ToArray(), p.Current, other, first ? 320 : 0);
    }

    /// <summary>How good the copies of the season are, see <see cref="OwnCopies.OfSeason"/>.</summary>
    public void Quality(IReadOnlyList<string> copies)
    {
        if (_quality.SequenceEqual(copies)) return;
        _quality = copies;
        _copies.Children.Clear();
        foreach (var c in copies) _copies.Children.Add(Ui.Badge(c, 17));
        Ui.Animate(_copies, OpacityProperty, 1, 260, 0);
    }
    private IReadOnlyList<string> _quality = [];

    /// <summary>The episode in focus, or null while something else has it.</summary>
    public void Point(int? at) => _bar.Point(at);

    /// <summary>For checks.</summary>
    internal string Describe() => $"{_head.Text} | {_rest.Text} | {string.Join(", ", _quality)} | {_all.Text}";

    /// <summary>Drawn once. Only a clip and the marker move, so nothing is laid out or drawn again meanwhile.</summary>
    private sealed class Pieces : FrameworkElement
    {
        private const double Thin = 8, Thick = 14, Mark = 4, Tall = 26;
        private static readonly Brush Track = Frozen(0x38FFFFFF), Now = Frozen(0x60FFFFFF);
        private static readonly Pen Edge = new(Ui.Accent, 2);
        private readonly SolidColorBrush _light = new(Colors.White) { Opacity = 0 };
        private readonly DrawingVisual _track = new(), _fill = new(), _mark = new();
        private readonly RectangleGeometry _reveal = new(), _under = new() { RadiusX = 2, RadiusY = 2 };
        private double[] _parts = [];
        private int _current = -1;
        private int? _at;
        private bool _marked;
        private double _drawn, _front;

        public Pieces()
        {
            (Height, Cursor) = (Tall, Cursors.Hand);
            _fill.Clip = _reveal;
            using (var dc = _mark.RenderOpen()) dc.DrawGeometry(_light, null, _under);
            foreach (var v in new[] { _track, _fill, _mark }) AddVisualChild(v);
        }

        private static Brush Frozen(uint argb)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
            b.Freeze();
            return b;
        }

        protected override int VisualChildrenCount => 3;
        protected override Visual GetVisualChild(int i) => i == 0 ? _track : i == 1 ? _fill : _mark;
        protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

        private double Gap => Math.Min(6, ActualWidth / Math.Max(1, _parts.Length) * 0.25); // Very long seasons get narrow pieces, and narrower gaps.
        private double Step => (ActualWidth + Gap) / Math.Max(1, _parts.Length); // The last one ends at the edge.
        private Rect Piece(int i, double height) => new(i * Step, (Thick - height) / 2, Math.Max(1, Step - Gap), height);

        public int? At(double x) => _parts.Length == 0 || ActualWidth <= 0 ? null : Math.Clamp((int)(x / Step), 0, _parts.Length - 1);

        public void Show(double[] parts, int current, bool other, int delay)
        {
            if (!other && current == _current && parts.SequenceEqual(_parts)) return;
            var from = other ? 0 : Math.Min(_front + Step, Front(parts));
            (_parts, _current) = (parts, current);
            Draw();
            _front = Front(parts);
            // The colour runs along what has been watched.
            Reveal(from, _front + Step, delay, other ? 620 : 460);
            if (other)
            {
                BeginAnimation(OpacityProperty, null);
                Ui.Animate(this, OpacityProperty, 1, 240, 0);
                _marked = false; // It appears in its new place.
            }
            Place();
        }

        private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        private void Reveal(double from, double to, int delay, int ms)
        {
            Rect At(double w) => new(0, 0, Math.Max(0, w), Tall);
            _reveal.Rect = At(ActualWidth); // What stays once it has run.
            if (ActualWidth <= 0) return;
            _reveal.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimationUsingKeyFrames
            {
                FillBehavior = FillBehavior.Stop,
                KeyFrames =
                {
                    new DiscreteRectKeyFrame(At(from), KeyTime.FromTimeSpan(TimeSpan.Zero)),
                    new DiscreteRectKeyFrame(At(from), KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))),
                    new EasingRectKeyFrame(At(to), KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + ms)), Ease),
                },
            });
        }

        /// <summary>Where the last colour is.</summary>
        private double Front(double[] parts) => Array.FindLastIndex(parts, p => p > 0) is >= 0 and var i ? i * ActualWidth / parts.Length : 0;

        private void Draw()
        {
            _drawn = ActualWidth;
            using var track = _track.RenderOpen();
            using var fill = _fill.RenderOpen();
            if (ActualWidth <= 0) return;
            for (var i = 0; i < _parts.Length; i++)
            {
                var r = Piece(i, i == _current ? Thick : Thin);
                var round = Math.Min(r.Height / 2, r.Width / 2);
                track.DrawRoundedRectangle(i == _current ? Now : Track, null, r, round, round); // Also under a watched one, until the colour gets there.
                if (i == _current && r.Width > 12) track.DrawRoundedRectangle(null, Edge, Rect.Inflate(r, -1, -1), round - 1, round - 1);
                if (_parts[i] <= 0) continue;
                fill.PushClip(new RectangleGeometry(new Rect(r.X, r.Y, r.Width * Math.Min(1, _parts[i]), r.Height)));
                fill.DrawRoundedRectangle(Ui.Accent, null, r, round, round);
                fill.Pop();
            }
        }

        public void Point(int? at)
        {
            if (_at == at && _marked == at is not null) return;
            _at = at;
            Place();
        }

        private void Place()
        {
            if (_at is not { } at || at >= _parts.Length || ActualWidth <= 0)
            {
                _marked = false;
                Ui.Animate(_light, Brush.OpacityProperty, 0, 160);
                return;
            }
            var piece = Piece(at, Thin);
            var width = Math.Max(10, piece.Width);
            var to = new Rect(piece.X + (piece.Width - width) / 2, Tall - Mark, width, Mark);
            _under.BeginAnimation(RectangleGeometry.RectProperty, _marked ? new RectAnimation(_under.Rect, to, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } } : null);
            _under.Rect = to;
            if (!_marked) Ui.Animate(_light, Brush.OpacityProperty, 1, 200);
            _marked = true;
        }

        protected override Size ArrangeOverride(Size size)
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
            {
                if (ActualWidth == _drawn) return;
                var first = _drawn <= 0;
                Draw();
                _front = Front(_parts);
                if (first) Reveal(0, _front + Step, 320, 620);
                else { _reveal.BeginAnimation(RectangleGeometry.RectProperty, null); _reveal.Rect = new(0, 0, ActualWidth, Tall); }
                _marked = false;
                Place();
            });
            return size;
        }
    }
}
