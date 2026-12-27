using VibeCast.Core;

namespace VibeCast;

// Popups over what the party watches: whoever has them shares each one as it comes.
public sealed partial class Together
{
    internal void ShowsAll(Popup popup)
    {
        if (Party is not { Members.Count: > 1 } || Me is not { } me) return;
        _link.Say(new Live(PartyPopup.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(new PartyPopup(me, popup), ServerClient.Json) });
    }

    private void Pops(Live live)
    {
        if (live.Data is not { } data || PartyPopup.Read(data) is not { } told || told.From == Me || Silenced(told.From) || Party?.Members.Contains(told.From) != true) return;
        _window.Popups.Take(told.Popup, Who(told.From));
    }
}
