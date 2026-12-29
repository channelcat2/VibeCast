using VibeCast.Core;

namespace VibeCast;

/// <summary>What phones cast here plays in the YouTube app. The party and a game that runs have a say in it.</summary>
public partial class MainWindow
{
    public string CastingHelp => "Shows VibeCast in the cast list of YouTube and YouTube Music on phones at home. What you cast opens here, and the phone controls it. "
        + (Casting.Trouble ?? "Works on private networks only. Windows may ask you to allow it the first time.");
    public event Action? CastingChanged;
    public async void ToggleCasting()
    {
        await Casting.Toggle();
        CastingChanged?.Invoke();
    }

    private static readonly TimeSpan CastPatience = TimeSpan.FromSeconds(5);
    /// <summary>What was on before the first video, while phones have the screen.</summary>
    private Rescue.Place? _beforeCast;
    private bool _castOn;
    private long _castMissed;
    private CastShown? _castShown;

    private bool YouTubeInFront => _web.App is { Id: "youtube" } && !_atHome && !_playback.Active;

    internal async Task<CastShown?> CastShown(bool more)
    {
        if (!YouTubeInFront) { _castShown = null; return Missed(); }
        if (_web.Asleep) return _castShown is { } then ? then with { Paused = true } : null; // Under the screensaver, where only something paused can be.
        var asks = _web.FilmForCast(more);
        if (await Task.WhenAny(asks, Task.Delay(CastPatience)) != asks) return _castShown; // The page is busy.
        if (await asks is not { Key: { } id } film) { _castShown = null; return Missed(); }
        _castMissed = 0;
        return _castShown = new(id, film.Player.Paused, film.Ended, film.Player.Busy || film.Player.Ad, film.Player.At / 1000.0, film.Length / 1000.0);

        CastShown? Missed()
        {
            if (_castMissed == 0) _castMissed = Environment.TickCount64;
            return null;
        }
    }

    internal async Task<bool> CastPlay(string id, double at)
    {
        if (_closing) return false;
        var note = Together.Note;
        if (_whoPage.IsOpen) { note.Show(null, "Choose a profile first", "Then cast the video again.", VibeCast.Casting.Icon); return false; }
        if (InGame || OverGame.Game is not null || _stack.Any(p => p.Busy)) { note.Show(null, "Can't cast during a game", "Close the game, then cast the video again.", VibeCast.Casting.Icon); return false; }
        var item = new PartyItem("", "youtube", id, "YouTube video", Picture(id), "");
        var together = Together.Party is not null && !Together.Host && Together.With || Together.Held;
        if (together && !Together.MayPut(item))
        {
            note.Show(null, $"Only {Together.Name(Together.Party!.Host)} can choose what plays", "Leave the party to cast something else.", VibeCast.Casting.Icon);
            return false;
        }
        Saver.Resumed(true);
        ComeForward(true);
        if (!_castOn || !YouTubeInFront || _castMissed != 0 && Environment.TickCount64 - _castMissed > 4000) _beforeCast = _backToPage ? null : IsOn();
        (_castOn, _castMissed, _castShown) = (true, 0, null);
        if (Together.With) { Together.PlayThis(item, (long)(at * 1000)); return true; }
        var app = WebApp.All.First(a => a.Id == "youtube");
        if (YouTubeInFront && await GoesOnTo(app, item, $"https://www.youtube.com/watch?v={id}{(at >= 1 ? $"&t={(int)at}s" : "")}")) return true;
        if (_closing) return false;
        OpenFilm(new WebPlace("youtube", id, "", "", Picture(id), at, 0, 0));
        return true;

        static string Picture(string id) => $"https://i.ytimg.com/vi/{id}/hq720.jpg";
    }

    /// <param name="paused">Null when it stays as it is.</param>
    /// <param name="at">In seconds. Null when it stays where it is.</param>
    internal void CastPut(bool? paused, double? at)
    {
        if (Together.Fixed) { Together.Refused(); return; }
        Saver.Resumed(true);
        if (YouTubeInFront) _web.Put(paused ?? _castShown?.Paused == true, at is { } to ? (long)(to * 1000) : null);
    }

    /// <summary>Goes back to what was on before the first video.</summary>
    internal async Task CastStop()
    {
        if (_closing || !_castOn || !YouTubeInFront) { _castOn = false; return; }
        _castOn = false;
        if (Together.With) { if (!Together.Fixed) _web.Put(true, null); return; } // The others may still watch it.
        var before = _beforeCast;
        if (_backToPage) BackToPage();
        else if (before is null) GoHome();
        else if (before is { Web: "youtube", Key: null }) _web.LeaveFilm();
        else if (before is { Web: "youtube", Key: { } key } && WebApp.All.First(a => a.Id == "youtube") is var app
            && await GoesOnTo(app, new("", "youtube", key, before.Title ?? "", $"https://i.ytimg.com/vi/{key}/hq720.jpg", ""), $"https://www.youtube.com/watch?v={key}&t={(int)before.At}s")) { }
        else await OpenAgain(before, () => !_closing && !_castOn);
    }

    internal (int Level, bool Muted) CastVolume
    {
        get => Receivers.TakesVolume ? ((int)Math.Round(Receivers.Share * 100), Receivers.Volume.Muted) : ((int)Math.Round(OwnVolume.Level * 100), OwnVolume.Muted);
        set
        {
            if (Receivers.TakesVolume)
            {
                if (value.Muted != Receivers.Volume.Muted) Receivers.ToggleMute();
                if (!value.Muted) Receivers.SetShare(value.Level / 100.0);
            }
            else if (!value.Muted) OwnVolume.SetLevel(value.Level / 100.0);
            else if (!OwnVolume.Muted) OwnVolume.Press(0);
        }
    }
}
