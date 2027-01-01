using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Asks once whether to turn on the remote helper, when a remote turns out to need it, so that nobody has to find it in the settings. Windows' own question about an administrator
/// only follows a yes. It waits for the home page, and never comes over a film, a game or a party.
/// </summary>
internal sealed class HelperOffer
{
    private const string Where = "Settings > Devices > Remotes > Enable all buttons";
    private const string Permission = "Windows asks for permission next. Use a mouse or keyboard to answer, because the remote may not work there.";

    private readonly MainWindow _window;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private (string Title, string Detail, string[] Lines)? _result; // Until somebody has seen it.

    public HelperOffer(MainWindow window)
    {
        _window = window;
        _timer.Tick += (_, _) => Ask();
        window.Remotes.Signs = new(Settings.RemoteSigns);
        window.Remotes.SignsChanged += () => { Settings.Save(); Look(); };
        window.Remotes.Changed += Look;
        Helper.Changed += Look;
        Look();
    }

    private Settings Settings => _window.Settings;
    private RemoteHelper Helper => _window.Remotes.Helper;
#if DEBUG
    private const bool Never = false; // Checks of this very question have settings of their own. They only pretend to install anything.
#else
    private static bool Never => Names.Apart; // One with settings of its own leaves the helper alone, see HelperService.
#endif
    private HelperQuestion Next => Never || Helper.Busy ? HelperQuestion.None
        : HelperQuestions.Next(Helper.Installed, Helper.Running, RemoteHelper.Newest, Settings.HelperAsked, _window.Remotes.NeedsHelper, Settings.HomeStarts || Settings.RemoteWakes);

    private bool _offers; // The card that is open asks whether to install it.

    private void Look()
    {
        // Whoever has it and turns it off some day, also without VibeCast, is not asked to turn it on again.
        if (Helper.Installed && Settings.HelperAsked == 0) { Settings.HelperAsked = 1; Settings.Save(); }
        // An arrow of the remote arrived by way of Windows after all, maybe on this very card, or the remote was removed.
        if (_offers && !_window.Remotes.NeedsHelper) { _offers = false; _window.Upkeep.Card.Close(); }
        if (_result is not null || Next != HelperQuestion.None) _timer.Start();
    }

    private bool Room => _window.HomeInFront && _window.Upkeep.Room && !_window.Aside && !_window.OverGame.Open && _window.Together is { Party: null, Invited: null }
#if DEBUG
        ;
#else
        && _window.IsActive;
#endif

    private void Ask()
    {
        var next = Next;
        if (_result is null && next == HelperQuestion.None) { _timer.Stop(); return; }
        if (!Room) return;
        _offers = _result is null && next == HelperQuestion.Install;
        _window.Preview.Stop(); // A video window would lie over the card.
        Sounds.Play(Cue.Home);
        var card = _window.Upkeep.Card;
        if (_result is { } r) card.Ask(r.Title, r.Detail, r.Lines, "OK", () => _result = null);
        else if (next == HelperQuestion.Install)
            card.Ask("Some remote buttons don't work", "Windows ignores them. VibeCast can install a small helper that reads them.",
            [
                "While the helper is on, programs running as administrator can read Bluetooth traffic, including what you type on a Bluetooth keyboard.",
                "It keeps running while VibeCast is closed, so that Home can open VibeCast and the remote can wake the PC.",
                Permission,
                $"You can turn it on or off at any time: {Where}.",
            ], "Turn on", () => Change(false), "No thanks", Answered);
        else
            card.Ask("Update the remote helper?", Helper.Running < 3 ? "The installed helper is old, and can miss button presses." : "With the new version, Home opens VibeCast when it's closed, and the remote can wake the PC from sleep.",
            [
                "It keeps running while VibeCast is closed. As before, programs running as administrator can read Bluetooth traffic, including what you type on a Bluetooth keyboard.",
                Permission,
                $"You can also update it later, or turn it off: {Where}.",
            ], "Update", () => Change(true), "No thanks", Answered);
    }

    /// <summary>Whatever the answer is, here or to Windows, it is not asked for again.</summary>
    private void Answered() { _offers = false; Settings.HelperAsked = RemoteHelper.Newest; Settings.Save(); }

    private async void Change(bool update)
    {
        Answered();
        var wrong = await Helper.TurnOn();
        _result = wrong is not null ? (update ? "Couldn't update the helper" : "Couldn't turn on the helper", wrong, [$"You can try again in {Where}."])
            : Helper.NeedsRestart ? ("Restart your PC to finish", "The remote's buttons should work after that.", ["Choose Restart, not Shut down.", "If your Bluetooth adapter is a USB stick, you can unplug it and plug it back in instead."])
            : ("Helper updated", "You don't need to restart anything.", []);
        _timer.Start();
    }

#if DEBUG
    internal string Describe() => $"next={Next} asked={Settings.HelperAsked} helper={Helper.Status} prompts={Helper.Prompts} waiting={_timer.IsEnabled} result={_result?.Title ?? "none"}";
#endif
}
