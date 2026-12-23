using System.Net.Http;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Asks for a city, for the themes that show what is outside. Nothing is sent before somebody has typed one.</summary>
internal sealed class PlaceScreen : StepsScreen
{
    internal const string Icon = "M12 21.5C12 21.5 5 15.2 5 10A7 7 0 0 1 19 10C19 15.2 12 21.5 12 21.5M12 7.4A2.6 2.6 0 1 0 12 12.6A2.6 2.6 0 1 0 12 7.4";
    private const string Why = "The Weather and Airplanes themes show what is outside there. Only the area, to about 10 km, is sent to Open-Meteo and adsb.lol.";
    private const string Credits = "Weather data by Open-Meteo.com (CC BY 4.0), places by GeoNames, flight data by adsb.lol (ODbL).";
    private readonly IShell _shell;
    private readonly CancellationTokenSource _stop = new();

    public PlaceScreen(IShell shell)
    {
        _shell = shell;
        if (shell.Settings.Place is null) Write(null); else Now();
    }

    private void Now() => Show(new ChoicesScreen(_shell.Settings.Place!.Name, Why + "\n\n" + Credits)
        .Add("Change location", Icon, () => Write(Now))
        .Add("Remove location", MenuIcons.Trash, () => Take(null)));

    private void Write(Action? back)
    {
        var status = Ui.Label("Such as Lisbon, or Portland, Oregon. " + Why + "\n\n" + Credits, 24, Ui.Dim, maxWidth: 1000);
        var busy = false;
        async void Look(string typed)
        {
            if (busy || typed.Trim().Length < 2) return;
            busy = true;
            status.Text = "Searching…";
            List<RoughPlace>? found = null;
            try { found = await OpenMeteo.Find(typed.Trim(), _stop.Token); }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException) { }
            busy = false;
            if (_closed) return;
            if (found is not { Count: > 0 }) { status.Text = found is null ? "Couldn't search for cities. Check your internet connection and try again." : $"No city found for “{typed.Trim()}”. Check the spelling, or try a larger city nearby."; return; }
            var all = new ChoicesScreen("Choose your location", "City search by Open-Meteo, based on GeoNames.");
            foreach (var p in found) all.Add(p.Name, Icon, () => Take(p));
            Show(all, () => Write(back));
        }
        Show(new WriteScreen("Location", status, new WordPad("City", "Search", 60, true, Look)), back);
    }

    private void Take(RoughPlace? place)
    {
        _shell.Settings.Place = place;
        _shell.Settings.Save();
        Sounds.Play(Cue.Select);
        _shell.CloseScreen();
    }

    public override void Close()
    {
        base.Close();
        _stop.Cancel();
    }
}
