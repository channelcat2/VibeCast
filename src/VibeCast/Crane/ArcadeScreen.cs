using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The arcade behind the button that the theme Arcade puts on the home page: a row of crane machines to play. The toys one wins there are kept, and stand
/// on a shelf.
/// </summary>
internal sealed class ArcadeScreen(MainWindow window) : CranePage(window, [.. CraneLook.All.Select(l => l.Kind)], Prizes, false, 0.35f, First(window), false)
{
    public const string AppId = "arcade", Title = "Arcade";
    /// <summary>A claw that holds a ball, on a 24 by 24 square.</summary>
    public const string Shape = "M11 1.5H13V6.1C14.9 6.4 16.3 7.7 16.6 9.3L20.3 13.4 18.2 19.6 16.3 19 17.9 13.9 15.4 11.1C14.6 12 13.4 12.6 12 12.6S9.4 12 8.6 11.1L6.1 13.9 7.7 19 5.8 19.6 3.7 13.4 7.4 9.3C7.7 7.7 9.1 6.4 11 6.1ZM12 14.6A3.7 3.7 0 1 1 12 22 3.7 3.7 0 1 1 12 14.6Z";
    public static readonly Look Card = new(Title, "Play crane machines", Look.Rgb(0x1B0F3B), Look.Rgb(0xE23A8C), Look.Rgb(0x35C8FF), [(Shape, 1)]);

    private static readonly IReadOnlyList<CranePrize> Prizes = [.. ToyModel.All.Select(t => new CranePrize(t.Id, t.Name) { Rarity = t.Rarity })];
    private static int First(MainWindow w) => Math.Max(0, Array.FindIndex(CraneLook.All, l => l.Kind.ToString() == w.Settings.CraneLast));

    private Dictionary<string, int> Won => Window.Settings.CraneToys;
    protected override string? Standing => $"{ToyModel.All.Count(t => Won.ContainsKey(t.Id))} of {ToyModel.All.Length} toys";
    protected override (string Name, Action Do)? Above => ("Your toys", Shelf);
    private void Shelf() => Window.Open(new CraneShelf(Won));

    protected override void OnShows(CranePrize prize)
    {
        // Kept at once, so that it isn't lost when somebody leaves in this moment.
        Won[prize.Id] = Won.GetValueOrDefault(prize.Id) + 1;
        Window.Settings.CraneLast = Kinds[At].ToString();
        Window.Settings.Save();
        Score();
    }
    protected override void OnBegan()
    {
        if (Window.Settings.CraneLast == Kinds[At].ToString()) return;
        Window.Settings.CraneLast = Kinds[At].ToString();
        Window.Settings.Save();
    }
    protected override bool Leave() { Scene?.Restock(); Play(false); return true; }
    protected override CraneRules Rules => new(Window.Settings.CraneGrip, Window.Settings.CraneOnce, Window.Settings.CraneRefill);

    private static readonly int[] Once = [3, 6, 12, 18];
    private void Set(Action change) { change(); Changed(); }

    public override IEnumerable<MenuItem> Items()
    {
        yield return new("Your toys", Shelf, Then.Leave) { Icon = MenuIcons.Heart, Value = () => Standing!, Help = "Everything you have won here." };
        var s = Window.Settings;
        yield return new("Claw strength", () => Set(() => s.CraneGrip = (CraneGrip)(((int)s.CraneGrip + 1) % 3)), Then.Stay)
        {
            Icon = MenuIcons.Full, Value = () => s.CraneGrip switch { CraneGrip.Real => "Realistic", CraneGrip.Kind => "Easier", _ => "Strong" },
            Help = "Realistic: as in a real arcade, the claw holds on in some tries and lets go in others. Easier: it holds better after each miss. Strong: it always holds on.",
        };
        if (s.CraneGrip == CraneGrip.Real)
            yield return new("Strong grip", () => Set(() => s.CraneOnce = Once[(Array.IndexOf(Once, s.CraneOnce) + 1) % Once.Length]), Then.Stay) { Icon = MenuIcons.Full, Value = () => $"About 1 in {s.CraneOnce} tries", Help = "How often the claw holds on all the way. Owners of real machines set this too." };
        yield return new("Refill while playing", () => Set(() => s.CraneRefill = !s.CraneRefill), Then.Stay) { Icon = MenuIcons.Full, On = () => s.CraneRefill, Help = "Off: a machine is filled up again when you leave it, or when it is empty." };
        foreach (var i in base.Items()) yield return i;
    }
}

/// <summary>All toys there are to win, with those one has in their colours.</summary>
internal sealed class CraneShelf : Screen
{
    private const int Across = 5;

    public CraneShelf(IReadOnlyDictionary<string, int> won)
    {
        Background = new LinearGradientBrush(Color.FromRgb(0x24, 0x12, 0x45), Color.FromRgb(0x0A, 0x07, 0x16), 90);
        var all = ToyModel.All;
        var title = Ui.Label("Your toys", 54, Ui.Text, true);
        var count = Ui.Label($"{all.Count(t => won.ContainsKey(t.Id))} of {all.Length}. Win the others in the arcade.", 24, Ui.Dim);
        var top = new StackPanel { Margin = new Thickness(90, 48, 90, 0), VerticalAlignment = VerticalAlignment.Top };
        top.Children.Add(title);
        top.Children.Add(count);
        Children.Add(top);
        var rows = new StackPanel { Margin = new Thickness(90, 178, 90, 30), VerticalAlignment = VerticalAlignment.Top };
        Children.Add(rows);
        foreach (var line in all.OrderBy(t => t.Rarity).Chunk(Across))
        {
            var row = new System.Windows.Controls.Primitives.UniformGrid { Columns = Across };
            foreach (var t in line) row.Children.Add(Toy(t, won.GetValueOrDefault(t.Id)));
            rows.Children.Add(row);
            // The board they stand on.
            rows.Children.Add(new Border { Height = 10, CornerRadius = new CornerRadius(5), Background = new LinearGradientBrush(Color.FromRgb(0xFF, 0x5C, 0xA8), Color.FromRgb(0x4F, 0xC3, 0xFF), 0), Opacity = 0.75, Margin = new Thickness(0, 0, 0, 12) });
        }
    }

    private static UIElement Toy(ToyModel toy, int many)
    {
        var cell = new Grid { Height = 262 };
        var tone = CraneWords.Rgb(CraneGame.ColourOf(toy.Rarity));
        cell.Children.Add(new Ellipse { Width = 230, Height = 200, VerticalAlignment = VerticalAlignment.Top, Fill = new RadialGradientBrush(Color.FromArgb((byte)(many > 0 ? 0x70 : 0x18), tone.R, tone.G, tone.B), Colors.Transparent) });
        var picture = new Rectangle { Width = 200, Height = 200, VerticalAlignment = VerticalAlignment.Top };
        cell.Children.Add(picture);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6) };
        var name = Ui.Label(many > 0 ? toy.Name + (many > 1 ? $"  × {many}" : "") : "?", 22, many > 0 ? Ui.Text : Ui.Dim, true);
        var rare = Ui.Label(toy.Rarity.ToString(), 17, CraneWords.B(tone));
        name.HorizontalAlignment = rare.HorizontalAlignment = HorizontalAlignment.Center;
        words.Children.Add(name);
        words.Children.Add(rare);
        cell.Children.Add(words);
        _ = Fill();
        return cell;

        async Task Fill()
        {
            var b = (await CraneWords.Portraits)[toy.Id];
            var brush = new ImageBrush(b) { Stretch = Stretch.Uniform };
            // One that is still missing is only a shadow.
            if (many > 0) picture.Fill = brush; else (picture.Fill, picture.OpacityMask) = (new SolidColorBrush(Color.FromArgb(0x90, 0x05, 0x03, 0x0C)), brush);
        }
    }

    public override bool OnNav(Nav key) => key is Nav.Up or Nav.Down or Nav.Left or Nav.Right or Nav.Select;
}
