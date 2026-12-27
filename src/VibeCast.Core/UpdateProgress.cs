using System.Globalization;

namespace VibeCast.Core;

/// <summary>
/// How far an update has come, read from the files it writes. Usually only the changes are downloaded, and the new version is then
/// put together from them and the installed one, which takes a moment, or long when the updater has to pack everything again. The updater says nothing while it does that,
/// but the package it writes grows. If it fails, the whole version is downloaded instead.
/// </summary>
/// <param name="fullSize">The size of the whole new version.</param>
/// <param name="changesSize">The size of all the downloads that hold only changes, or 0 when there are none.</param>
/// <param name="length">The size of a file now, or 0 when it is not there.</param>
public sealed class UpdateProgress(long fullSize, long changesSize, Func<string, long> length)
{
    /// <summary>The part of the bar that fetching the changes gets. Putting the new version together takes about as long.</summary>
    private const double Fetching = 0.5, Checking = 0.97, Most = 0.99;

    private readonly object _lock = new(); // The downloads report from other threads.
    private readonly Dictionary<string, (long Size, bool Done)> _changes = [];
    private string? _whole, _built;
    private bool _wholeDone;

    /// <summary>A download of changes starts.</summary>
    /// <param name="built">Where the new version will be put together.</param>
    public void StartChanges(string file, long size, string built) { lock (_lock) { _changes[file] = (size, false); _built = built; } }

    /// <summary>The download of the whole version starts.</summary>
    public void StartWhole(string file) { lock (_lock) (_whole, _wholeDone) = (file, false); }

    public void Finished(string file)
    {
        lock (_lock)
        {
            if (file == _whole) _wholeDone = true;
            else if (_changes.TryGetValue(file, out var c)) _changes[file] = (c.Size, true);
        }
    }

    /// <summary>What is going on, in a few words, and how much of it all is done, from 0 to 1.</summary>
    public (string Text, double Share) Read()
    {
        lock (_lock)
        {
            if (_whole is not null)
            {
                if (_wholeDone) return ("Checking the download…", Checking);
                var have = Math.Min(length(_whole), fullSize);
                return ($"Downloading {Megabytes(have, fullSize)}", Checking * Part(have, fullSize));
            }
            if (_changes.Count == 0) return ("Starting the download…", 0);
            var fetched = _changes.Sum(c => c.Value.Done ? c.Value.Size : Math.Min(length(c.Key), c.Value.Size));
            if (fetched < changesSize || _changes.Values.Any(c => !c.Done)) return ($"Downloading {Megabytes(fetched, changesSize)}", Fetching * Part(fetched, changesSize));
            var share = Math.Min(Most, Fetching + (1 - Fetching) * Part(length(_built!), fullSize));
            return ($"Preparing, {Math.Floor(share * 100)}%", share);
        }
    }

    private static double Part(long have, long all) => all <= 0 ? 0 : Math.Clamp((double)have / all, 0, 1);

    private static string Megabytes(long have, long all)
    {
        var format = all < 10_000_000 ? "0.0" : "0";
        return $"{(have / 1e6).ToString(format, CultureInfo.InvariantCulture)} of {(all / 1e6).ToString(format, CultureInfo.InvariantCulture)} MB";
    }
}
