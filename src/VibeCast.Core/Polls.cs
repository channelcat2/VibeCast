namespace VibeCast.Core;

/// <summary>What somebody answered in a poll. Option counts from 0.</summary>
public sealed record PollVote(string Person, int Option);

/// <summary>A question to the party with a few answers, such as who gets voted off. Everybody has one vote, and can change it until the poll ends.</summary>
/// <param name="By">Who asked.</param>
/// <param name="Time">When, by the server's clock.</param>
public sealed record Poll(string Id, string By, string Question, List<string> Options, List<PollVote> Votes, long Time)
{
    /// <summary>Nobody can vote any more.</summary>
    public bool Ended { get; init; }
    /// <summary>The answer that turned out to be right, once somebody knows.</summary>
    public int? Right { get; init; }

    public const int MostQuestion = 120, MostOption = 40, MostOptions = 8;

    public int Count(int option) => Votes.Count(v => v.Option == option);
    public int? VoteOf(string person) => Votes.Find(v => v.Person == person)?.Option;
    /// <summary>Those who knew it, the first to say so first. None while the right answer isn't known.</summary>
    public IEnumerable<string> Called => Right is { } right ? Votes.Where(v => v.Option == right).Select(v => v.Person) : [];
    /// <summary>The answers with the most votes: several when it is a tie, none without a vote.</summary>
    public List<int> Leading()
    {
        var most = Votes.Count == 0 ? 0 : Enumerable.Range(0, Options.Count).Max(Count);
        return most == 0 ? [] : [.. Enumerable.Range(0, Options.Count).Where(i => Count(i) == most)];
    }

    /// <summary>The question and answers as everybody may get them, or null when it is no poll.</summary>
    public static (string Question, List<string> Options)? Clean(string? question, IEnumerable<string?>? options)
    {
        if (ServerText.Clean(question, MostQuestion) is not { } q) return null;
        var all = (options ?? []).Select(o => ServerText.Clean(o, MostOption)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return all.Count is >= 2 and <= MostOptions ? (q, all) : null;
    }

    public static readonly IReadOnlyList<string> YesNo = ["Yes", "No"];

    /// <summary>
    /// A poll in one line, as somebody types or speaks it: "Who gets voted off? Rob, Sandra or Parvati". Without answers they are Yes and No. Null when there
    /// is no question, or only one answer or too many.
    /// </summary>
    public static (string Question, List<string> Options)? Read(string line)
    {
        line = line.Trim();
        // The first sign with something after it, for a spoken question may end with another one.
        var at = line.IndexOf('?');
        if (at < 0) at = line.IndexOf(':');
        var (question, rest) = at > 0 ? (line[..(at + 1)], line[(at + 1)..]) : (line, "");
        question = question.TrimEnd(':', ' ', '.', '?');
        if (question.Length == 0) return null;
        var answers = Answers(rest);
        return Clean(question + "?", answers.Count == 0 ? YesNo : answers);
    }

    /// <summary>A line that asks who or what, but has no answers.</summary>
    public static bool NeedsAnswers(string line)
    {
        line = line.Trim();
        var at = line.IndexOf('?');
        return (at < 0 ? !line.Contains(':') : line[(at + 1)..].Trim().Length == 0) && Asks.Contains(line.Split(' ', '?', '\'')[0], StringComparer.OrdinalIgnoreCase);
    }
    private static readonly string[] Asks = ["who", "whom", "whose", "what", "which", "where", "when", "why", "how"];

    /// <summary>The answers in a line, between commas or "or".</summary>
    public static List<string> Answers(string line)
    {
        var parts = line.Split([',', ';', '/', '|', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).ToList();
        // Between two names alone, "and" may belong to one answer, such as Tom and Jerry. At the end of a longer line it comes before the last one.
        var list = parts.Count > 1;
        var all = new List<string>();
        foreach (var (i, part) in parts.Index())
        {
            var p = part;
            foreach (var word in new[] { "or ", "and " }) if (list && p.StartsWith(word, StringComparison.OrdinalIgnoreCase)) p = p[word.Length..];
            all.AddRange(p.Split(" or ", StringSplitOptions.None).SelectMany(o => list && i == parts.Count - 1 ? o.Split(" and ") : [o]));
        }
        return [.. all.Select(a => a.Trim().TrimEnd('.', '?', '!').Trim()).Where(a => a.Length > 0)];
    }
}

/// <summary>Somebody's thumb up or down for something in the queue.</summary>
/// <param name="Item">The id of what is in the queue.</param>
public sealed record QueueVote(string Item, string Person, bool Up);
