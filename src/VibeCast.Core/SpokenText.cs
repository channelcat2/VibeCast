using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>What a box to type in is for. Nothing is ever spoken into a secret one.</summary>
public enum SpokenField { Words, Address, Code, Secret }

/// <summary>Turns what somebody said into what they would have typed.</summary>
public static partial class SpokenText
{
    private static readonly string[] Digits = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine"];

    /// <summary>Empty when nothing was said. Words are never taken as a command here: somebody who types "Pause" means the word.</summary>
    public static string Type(string? heard, SpokenField field)
    {
        var text = Spaces().Replace(SpokenRequest.Noise().Replace(heard ?? "", " "), " ").Trim();
        if (field == SpokenField.Secret || !text.Any(char.IsLetterOrDigit)) return "";
        // Speech recognition ends everything with a full stop, as if it were a sentence.
        text = text.TrimEnd('.', ',', '…', ' ');
        if (field == SpokenField.Words) return text;
        if (field == SpokenField.Code)
        {
            for (var i = 0; i < Digits.Length; i++) text = Regex.Replace(text, $@"\b{Digits[i]}\b", i.ToString(), RegexOptions.IgnoreCase);
            return string.Concat(text.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();
        }
        text = Signs().Replace(text.ToLowerInvariant(), m => m.Groups[1].Value switch { "at" => "@", "dot" or "point" => ".", "underscore" => "_", "colon" => ":", "slash" => "/", _ => "-" });
        return Spaces().Replace(text, "").Replace(",", "");
    }

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"(?<=\s)(at|dot|point|underscore|colon|slash|dash|hyphen|minus)(?=\s)")] private static partial Regex Signs();
}
