using System.Net.Http;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Where the themes that show what is outside look: found automatically, in a city that somebody types, or nowhere.</summary>
internal sealed class PlaceScreen : StepsScreen
{
    internal const string Icon = "M12 21.5C12 21.5 5 15.2 5 10A7 7 0 0 1 19 10C19 15.2 12 21.5 12 21.5M12 7.4A2.6 2.6 0 1 0 12 12.6A2.6 2.6 0 1 0 12 7.4";
    private const string Why = "The Mountain lake theme shows the live weather there, and Airplanes the flights too. Only the area, to about 10 km, is sent to Open-Meteo, adsb.lol and the map services.";
    private const string Credits = "Weather data by Open-Meteo.com (CC BY 4.0), places by GeoNames, flight data by adsb.lol (ODbL). Land: EOxCloudless https://cloudless.eox.at by EOX IT Services GmbH (Contains modified Copernicus Sentinel data 2016 & 2017), Terrain Tiles by Mapzen, night lights by NASA GIBS. All sources: channelcat2.github.io/VibeCast";
    private readonly IShell _shell;
    private readonly CancellationTokenSource _stop = new();

    public PlaceScreen(IShell shell)
    {
        _shell = shell;
        Now();
    }

    /// <summary>What the settings call it.</summary>
    internal static string Says(Settings s) => s.PlaceOff ? "Off" : s.Place?.Name.Split(',')[0] ?? "Automatic";

    private void Now()
    {
        var s = _shell.Settings;
        var how = s.PlaceOff ? "Location is off. The themes show made-up weather and flights."
            : s.Place is { } p ? $"Location: {p.Name}."
            : Whereabouts.Place is not { } found ? "Your location is found automatically."
            : Whereabouts.Exact ? "Your location comes from Windows."
            : $"Your location is approximate: {found.Name}, the city of your time zone. For a closer one, choose a city, or turn on location services in Windows under Privacy & security.";
        Show(new ChoicesScreen("Location", how + "\n\n" + Why + "\n\n" + Credits)
            .Add("Automatic", Icon, Find)
            .Add("Choose a city", Launcher.Magnifier, () => Write(Now))
            .Add("Turn off", MenuIcons.Stop, () => Take(null, true)));
    }

    /// <summary>Somebody has asked for it, so Windows may ask back.</summary>
    private void Find()
    {
        Take(null);
        _ = Whereabouts.Look(ask: true);
    }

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

    private void Take(RoughPlace? place, bool off = false)
    {
        (_shell.Settings.Place, _shell.Settings.PlaceOff) = (place, off);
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
