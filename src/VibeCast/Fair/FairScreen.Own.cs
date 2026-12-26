using System.Windows;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A ticket in somebody's own words, as it is kept.</summary>
/// <param name="Said">Their words. What is in it is looked for again when it is played for.</param>
/// <param name="Name">What it is called, or empty for the words themselves.</param>
/// <param name="From">The sources that it was made for, see <see cref="PrizeSources"/>.</param>
public sealed record FairTicket(string Said, string Name, List<string> From);

/// <summary>The tickets that somebody made: each belongs to the sources it was made for, stays until it is deleted, and can be brought back right after that.</summary>
internal sealed partial class FairScreen
{
    private const int MostOwn = 40;
    private readonly List<PackKind> _own = [];
    private (PackKind Kind, int At, int Shown)? _deleted;

    /// <summary>Those that belong to what is chosen now.</summary>
    private IEnumerable<PackKind> OwnHere => _find is { } find ? _own.Where(find.Shows) : [];

    /// <summary>The words can only be understood once the titles are there.</summary>
    private void ReadOwn()
    {
        if (_find is not { } find) return;
        _own.Clear();
        _own.AddRange(_window.Settings.FairTickets.Where(t => !string.IsNullOrWhiteSpace(t.Said) && t.From is { Count: > 0 }).Select(t => PackKind.Of(find.Read(t.Said), t.Name ?? "", t.From)).DistinctBy(k => k.Id));
    }

    private void KeepOwn()
    {
        if (_own.Count > MostOwn) _own.RemoveRange(MostOwn, _own.Count - MostOwn);
        _window.Settings.FairTickets = [.. _own.Select(k => new FairTicket(SpokenChange.Last(k.Wish.Asked), k.Name, [.. k.From]))];
        _window.Settings.Save();
    }

    /// <summary>A new ticket is ready. An older one of the same words and sources makes room for it.</summary>
    private void AddOwn(PackKind made)
    {
        _deleted = null;
        _own.RemoveAll(o => o.Id == made.Id);
        _own.Insert(0, made);
        KeepOwn();
    }

    private void Delete(PackKind kind)
    {
        if (_at != At.Home || _view.Scene is not TicketScene scene || _own.FindIndex(o => o.Id == kind.Id) is not (>= 0 and var at)) return;
        int shown;
        lock (scene) shown = scene.On.Id == kind.Id ? scene.Remove() : -1;
        if (shown < 0) return; // It is just being taken.
        _own.RemoveAt(at);
        KeepOwn();
        _deleted = (kind, at, shown);
        if (_pack?.Id == kind.Id) _pack = null;
        Head("Ticket deleted", $"“{kind.Name}” is gone. Undo brings it back.");
        TicketChips(null);
        (_downHere, _after.Active) = (true, true);
        Hint();
    }

    private void Undelete()
    {
        if (_at != At.Home || _view.Scene is not TicketScene scene || _deleted is not { } d) return;
        _deleted = null;
        _own.Insert(Math.Min(d.At, _own.Count), d.Kind);
        KeepOwn();
        lock (scene) scene.Return(d.Kind, d.Shown);
        Head(HomeHead(), "");
        (_downHere, _after.Active) = (false, false);
        Hint();
    }

    /// <summary>What can be done with the ticket in front.</summary>
    /// <param name="on">Null while the one in front has just been deleted.</param>
    private void TicketChips(PackKind? on)
    {
        // The light begins anew at the other button, and doesn't keep the width of the one that is gone.
        _after.Active = false;
        _after.Clear();
        if (on is not null && _own.Any(o => o.Id == on.Id)) _after.Add("Delete ticket", () => Delete(on)).Icon(MenuIcons.Trash);
        if (_deleted is not null) _after.Add("Undo", Undelete).Icon(MenuIcons.Restart);
        var any = _after.Children.Count > 0;
        // On Undo, so that a second press by mistake deletes nothing more.
        if (any) _after.Focus(_deleted is null ? 0 : _after.Children.Count - 1);
        else if (_downHere) (_downHere, _after.Active) = (false, false);
        _after.Active = _downHere;
        _after.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        _after.BeginAnimation(OpacityProperty, null);
        _after.Opacity = 1;
        Hint();
    }

    private string FromSay(PackKind k) => k.From.Count == 0 ? k.About : $"{k.About}  ·  Prizes from {PrizeSources.Says(k.From, NameOfApp) switch { "Everything" => "everything", "All video" => "all video", "All games" => "all games", var s => s }}";
}
