namespace VibeCast.Core;

/// <summary>What a box to type in is for, which decides the keys that are there.</summary>
public enum KeyField { Words, Email, Web, Host, Code, Token, Number, Search, Password }

/// <summary>The keys of an on-screen keyboard for one kind of box.</summary>
/// <param name="Quick">Whole pieces of text, each on one key over the others.</param>
/// <param name="Lines">A line of keys each.</param>
/// <param name="Symbols">The lines behind "#+=". Empty when everything that can be typed is there already.</param>
/// <param name="Shift">Whether capital letters make a difference.</param>
/// <param name="Start">The line that has the focus first, counted without the quick keys.</param>
public sealed record KeyLayout(string[] Quick, string[] Lines, string[] Symbols, bool Space, bool Shift, int Start = 1)
{
    private const string Digits = "1234567890", Top = "qwertyuiop";
    private static readonly string[] Signs = [Digits, "!?#$%&*()=", "+-_:;/\\\"'@", "áäçéñöüß€~"], Secret = [Digits, "!#$%^&*()=", "+[]{}<>\\|/", "~`'\":;,?.@"];

    /// <summary>The endings most email addresses have.</summary>
    public static readonly string[] Endings = ["@gmail.com", "@outlook.com", "@icloud.com", "@yahoo.com", "@hotmail.com"];

    public static KeyLayout Of(KeyField field) => field switch
    {
        KeyField.Email => new(Endings, [Digits, Top, "asdfghjkl@", "zxcvbnm._-"], Secret, false, true),
        KeyField.Web => new(["https://", "www.", ".com", ".org", ".net"], [Digits, Top, "asdfghjkl/", "zxcvbnm.-:"], Secret, false, true),
        // At home an address nearly always begins like this, and a name ends like that.
        KeyField.Host => new(["192.168.1.", "192.168.0.", "10.0.0.", ".local"], ["1234567890", Top, "asdfghjkl:", "zxcvbnm.-/"], [], false, false, 0),
        KeyField.Code => new([], [Digits, Top.ToUpperInvariant(), "ASDFGHJKL", "ZXCVBNM-"], [], false, false, 0),
        KeyField.Token => new([], [Digits, Top, "asdfghjkl_", "zxcvbnm-"], [], false, true, 0),
        KeyField.Number => new([], [Digits, "+-.,:/()#*"], [], false, false, 0),
        // Nothing is offered here, and nothing kept.
        KeyField.Password => new([], [Digits, Top, "asdfghjkl-", "zxcvbnm_.@"], Secret, true, true),
        _ => new([], [Digits, Top, "asdfghjkl'", "zxcvbnm,.?"], Signs, true, true),
    };

    /// <summary>What a quick key writes: an ending takes the place of whatever comes after the @ already, so there is never a second one.
    /// The beginning of an address at home is a new beginning.</summary>
    public static string Add(string text, string quick) => char.IsAsciiDigit(quick[0]) ? quick : quick.StartsWith('@') && text.IndexOf('@') is >= 0 and var at ? text[..at] + quick : text + quick;

    /// <summary>What is on a quick key: an ending without its @, once there is one.</summary>
    public static string Label(string text, string quick) => quick.StartsWith('@') && text.Contains('@') ? quick[1..] : quick;

    /// <summary>The titles found that go on with what was typed, those that begin with it first.</summary>
    public static List<string> Suggest(string typed, IEnumerable<string> titles, int most)
    {
        var words = typed.Trim();
        if (words.Length < 2) return [];
        return [.. titles.Where(t => t.Contains(words, StringComparison.CurrentCultureIgnoreCase) && !t.Equals(words, StringComparison.CurrentCultureIgnoreCase))
            .Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(t => t.StartsWith(words, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1).Take(most)];
    }
}
