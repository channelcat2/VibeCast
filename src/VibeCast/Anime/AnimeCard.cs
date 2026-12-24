using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>An anime in a row: its cover as a slanted panel, with a word on it when there is something to say, such as when its next episode is on.</summary>
internal sealed class AnimeCard : GlideItem
{
    public const double Wide = 218, High = 286;
    private const int Decoded = 460;
    private static readonly Brush Empty = Fill(0xFF1D2029), Shade = Fill(0xD90B0C12), White = Fill(0xFFFFFFFF);
    private readonly ImageBrush _print = new() { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top, Opacity = 0 };
    private readonly Path _rim;
    private bool _asked;

    public AnimeTitle Title { get; }
    /// <summary>It has the focus now.</summary>
    public event Action<AnimeCard>? Chosen;

    public AnimeCard(AnimeTitle title, string? word, bool strong, bool watched, Action<AnimeTitle> open) : base(title.Id.ToString(), () => open(title))
    {
        Title = title;
        (Width, Height) = (Wide, High);
        var shape = Slants.Panel(Wide, High, 12);
        var colour = title.Colour is { } c ? Fill(0xFF000000 | Darker(c)) : Empty;
        Children.Add(new Path { Data = shape, Fill = colour });
        Children.Add(new Path { Data = shape, Fill = _print });
        if (watched) Children.Add(new Path { Data = shape, Fill = Fill(0x8C0B0C12) });
        if (watched) word ??= "Watched";
        if (word is not null)
        {
            var text = Steady(Ui.Label(word, 17, strong ? Fill(0xFF15161C) : White, true));
            (text.TextWrapping, text.Margin) = (TextWrapping.NoWrap, new Thickness(20, 4, 20, 6));
            text.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            Children.Add(new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(3, 0, 0, 22),
                Children = { new Path { Data = Slants.Panel(text.DesiredSize.Width, text.DesiredSize.Height, 5), Fill = strong ? Fill(0xFFFFD23F) : Shade }, text },
            });
        }
        Children.Add(_rim = new Path { Data = shape, Stroke = White, StrokeThickness = 5, StrokeLineJoin = PenLineJoin.Round, Opacity = 0 });
        System.Windows.Automation.AutomationProperties.SetName(this, word is null ? title.Name : $"{title.Name}, {word}");
    }

    private static uint Darker(uint c) => ((c >> 16 & 255) * 45 / 100) << 16 | ((c >> 8 & 255) * 45 / 100) << 8 | (c & 255) * 45 / 100;
    internal static Brush Fill(uint argb)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return b;
    }

    /// <summary>Gets its cover, once it is near the screen.</summary>
    public async void Load(CancellationToken ct)
    {
        if (_asked || Title.Cover is not { } url) return;
        _asked = true;
        var there = ImageLoader.Web.TryGet(url);
        try { _print.ImageSource = there ?? await ImageLoader.Web.LoadAsync(url, Decoded, ct); }
        catch (OperationCanceledException) { return; }
        if (_print.ImageSource is null) { _asked = false; return; }
        if (there is not null) _print.Opacity = 1; else Ui.Animate(_print, Brush.OpacityProperty, 1, 260);
    }

    internal override double Corner => 12;
    protected internal override double Grown => 1.1;

    protected override void Lighted(bool on)
    {
        Panel.SetZIndex(this, on ? 1 : 0);
        Ui.Animate(_rim, OpacityProperty, on ? 1 : 0, on ? 120 : 200);
        if (on) Chosen?.Invoke(this);
    }
}
