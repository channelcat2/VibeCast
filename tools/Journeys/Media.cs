using System.Diagnostics;

/// <summary>The pictures and the film of the stand-in server. Python makes them once, which takes some seconds, and they stay in build.</summary>
internal sealed class Media
{
    private readonly byte[][] _posters, _wides;
    public string Film { get; }
    /// <summary>The same without HDR.</summary>
    public string Sdr { get; }

    public Media(string root)
    {
        var folder = Path.Combine(root, "build", "journeys");
        Film = Path.Combine(folder, "film.mkv");
        Sdr = Path.Combine(folder, "film-sdr.mkv");
        if (!File.Exists(Sdr))
        {
            Console.WriteLine("Making the films of the stand-in server, only this first time.");
            using var made = Process.Start(new ProcessStartInfo("python", ["-I", Path.Combine(root, "tools", "make_demo_media.py"), folder]) { UseShellExecute = false })!;
            made.WaitForExit();
            if (made.ExitCode != 0 || !File.Exists(Sdr)) throw new InvalidOperationException("tools/make_demo_media.py failed. It needs Python with Pillow.");
        }
        byte[][] All(string kind) => [.. Enumerable.Range(0, 12).Select(i => File.ReadAllBytes(Path.Combine(folder, $"{kind}{i}.jpg")))];
        (_posters, _wides) = (All("poster"), All("wide"));
    }

    /// <param name="asked">Such as "/library/metadata/17/thumb/1|420|630".</param>
    public byte[]? Picture(string asked)
    {
        if (asked.Contains("/indexes/") || asked.Contains("/clearLogo/")) return null;
        var p = asked.Split('|');
        return (int.Parse(p[1]) > int.Parse(p[2]) ? _wides : _posters)[int.Parse(p[0].Split('/')[3]) % 12];
    }
}
