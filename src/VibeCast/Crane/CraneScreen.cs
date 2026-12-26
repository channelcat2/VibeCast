using System.Windows;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A page with one crane machine, see <see cref="CraneSetup"/>. Until the machines are built, OK wins any of the prizes.</summary>
internal sealed class CraneScreen : Screen
{
    private readonly CraneSetup _setup;
    private int _tries;

    public CraneScreen(MainWindow window, CraneSetup setup)
    {
        _setup = setup;
        Background = Brushes.Black;
        var note = Ui.Label($"{setup.Kind}: press OK to win", 40);
        (note.HorizontalAlignment, note.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(note);
    }

    public override bool OnNav(Nav key)
    {
        if (key != Nav.Select || _setup.Prizes.Count == 0 || _setup.Tries is { } most && _tries >= most) return false;
        _tries++;
        var prize = _setup.Prizes[Random.Shared.Next(_setup.Prizes.Count)];
        _setup.Played?.Invoke([prize]);
        _setup.Won?.Invoke(prize);
        if (_tries == _setup.Tries) _setup.Ended?.Invoke();
        return true;
    }
}
