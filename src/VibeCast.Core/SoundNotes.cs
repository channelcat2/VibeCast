namespace VibeCast.Core;

/// <summary>
/// Keeps what VLC says about the sound output of a film, out of all that it says, so that a film without sound can be explained afterwards.
/// VLC talks from many threads.
/// </summary>
public sealed class SoundNotes
{
    private const int Most = 12;
    private readonly Lock _lock = new();
    private readonly List<string> _troubles = [];
    private string? _device, _output;

    /// <summary>Another film begins. Which device VLC uses stays known, for it keeps that from film to film.</summary>
    public void Begin()
    {
        lock (_lock) { _troubles.Clear(); _output = null; }
    }

    public void Hear(string? module, bool bad, string? text)
    {
        if (text is null) return;
        var about = module is "mmdevice" or "wasapi" or "directsound" or "spdif";
        lock (_lock)
        {
            if (about && text.StartsWith("using selected device", StringComparison.Ordinal)) _device = "the chosen device";
            else if (about && text == "using default device") _device = "Windows' usual device";
            else if (module == "main" && text.StartsWith("output '", StringComparison.Ordinal)) _output = Output(text);
            else if (bad && (about || module == "main" && text is "module not functional" or "failed to create audio output" or "no suitable audio output module")) Trouble(text);
        }
    }

    private void Trouble(string text)
    {
        if (_troubles.Count < Most && !_troubles.Contains(text)) _troubles.Add(text);
    }

    // "output 'f32l' 48000 Hz 3F2M/LFE frame=1 samples/24 bytes"
    private static string Output(string text)
    {
        var end = text.IndexOf(" frame=", StringComparison.Ordinal);
        var what = text[7..(end > 7 ? end : text.Length)];
        return text.StartsWith("output 'spdi", StringComparison.Ordinal) || text.StartsWith("output 'spdb", StringComparison.Ordinal) ? $"sent undecoded, {what}" : $"decoded, {what}";
    }

    public string Tell()
    {
        lock (_lock)
            return $"{_output ?? "no output was opened"}, on {_device ?? "an unknown device"}{(_troubles.Count > 0 ? $", VLC's complaints: {string.Join("; ", _troubles)}" : "")}";
    }

    /// <summary>Whether sound goes out, from VLC's count of played pieces at two moments while the film ran.</summary>
    public static bool Flows(int before, int after) => after > before;
}
