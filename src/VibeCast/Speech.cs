using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Threading;
using VibeCast.Core;
using Whisper.net;

namespace VibeCast;

/// <summary>
/// Turns speech into text on this PC, with OpenAI's Whisper. It sends nothing anywhere.
/// Its model is fetched once, when somebody turns voice search on. All calls come from the thread that made this.
/// </summary>
public sealed class Speech(HttpClient http)
{
    private const string File = "ggml-small.en-q5_1.bin", Hash = "bfdff4894dcb76bbf647d56263ea2a96645423f1669176f4844a1bf8e478ad30";
    private const long Size = 190098681;
    // One exact version, so what is fetched is what was tested.
    private static readonly string Source = "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/" + File;

    private static string Model => Path.Combine(Settings.Folder, "Speech", File);
    private readonly Cores _cores = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WhisperFactory? _factory;
    private DispatcherTimer? _idle;
    private Task? _fetching;
    private string? _problem;
    private int _percent;

    public bool Ready { get; private set; } = System.IO.File.Exists(Model);
    public bool Fetching => _fetching is { IsCompleted: false };
    public string Status => Ready ? "Ready" : Fetching ? $"Downloading {_percent}%" : _problem ?? "Not downloaded";
    public event Action? Changed;

    /// <summary>Fetches the model, unless it is here already or on its way.</summary>
    public void Fetch()
    {
        if (Ready || Fetching) return;
        (_problem, _percent) = (null, 0);
        var progress = new Progress<int>(p => { _percent = p; Changed?.Invoke(); });
        _fetching = Run();
        Changed?.Invoke();
        async Task Run()
        {
            try { await Task.Run(() => Download(progress)); Ready = true; }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException or InvalidDataException)
            {
                Debug.WriteLine(e);
                _problem = "The download failed. VibeCast tries again the next time it starts";
            }
            _fetching = null;
            Changed?.Invoke();
        }
    }

    private async Task Download(IProgress<int> progress)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Model)!);
        var part = Model + ".part";
        using var answer = await http.SendAsync(new HttpRequestMessage(HttpMethod.Get, Source), HttpCompletionOption.ResponseHeadersRead);
        answer.EnsureSuccessStatusCode();
        using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            await using (var from = await answer.Content.ReadAsStreamAsync())
            await using (var to = System.IO.File.Create(part))
            {
                var buffer = new byte[1 << 17];
                long all = 0;
                for (var last = 0; ;)
                {
                    using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    var n = await from.ReadAsync(buffer, patience.Token);
                    if (n == 0) break;
                    if ((all += n) > Size) break;
                    hash.AppendData(buffer, 0, n);
                    await to.WriteAsync(buffer.AsMemory(0, n));
                    if ((int)(all * 100 / Size) is var now && now != last) progress.Report(last = now);
                }
            }
            if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(Hash, StringComparison.OrdinalIgnoreCase))
            {
                System.IO.File.Delete(part);
                throw new InvalidDataException("The speech model download is incomplete.");
            }
        }
        System.IO.File.Move(part, Model, true);
    }

    /// <summary>Loads the model while the person is still talking.</summary>
    public void Warm() { _cores.Look(); if (Ready) _ = Task.Run(async () => { try { await Load(); } catch (Exception e) when (Expected(e)) { Debug.WriteLine(e); } }); }

    private static bool Expected(Exception e) => e is WhisperModelLoadException or WhisperProcessingException or IOException or DllNotFoundException or InvalidOperationException or NotSupportedException;

    private async Task<WhisperFactory> Load()
    {
        await _gate.WaitAsync();
        try { return _factory ??= WhisperFactory.FromPath(Model); }
        finally { _gate.Release(); }
    }

    /// <summary>How many it used last, for the log.</summary>
    public int Threads { get; private set; }

    /// <summary>What was said, or null when it could not be worked out.</summary>
    public async Task<string?> Read(short[] sound)
    {
        _idle?.Stop();
        // Measured while they spoke.
        var threads = _cores.Free(8);
        Threads = threads;
        try { return await Task.Run(() => Understand(sound, threads)); }
        catch (Exception e) when (Expected(e)) { Debug.WriteLine(e); return null; }
        finally
        {
            // The model takes some 250 MB, which a film can use better.
            _idle ??= new DispatcherTimer(TimeSpan.FromMinutes(3), DispatcherPriority.Background, async (_, _) => await Unload(), Dispatcher.CurrentDispatcher);
            _idle.Stop();
            _idle.Start();
        }
    }

    private async Task<string> Understand(short[] sound, int threads)
    {
        var factory = await Load();
        await _gate.WaitAsync();
        try
        {
            await using var reader = factory.CreateBuilder().WithLanguage("en").WithThreads(threads).WithNoContext().WithSingleSegment()
                .WithAudioContextSize(Math.Clamp(sound.Length / 320 + 200, 500, 1500)) // It would listen to 30 seconds otherwise, however short the sound is.
                .WithPrompt("YouTube, Netflix, Crunchyroll, Twitch, Disney+, Hulu, HBO Max, Prime Video, Apple TV, Instagram, Plex.").Build();
            var text = new StringBuilder();
            await foreach (var part in reader.ProcessAsync(Prepare(sound))) text.Append(part.Text);
            return text.ToString();
        }
        finally { _gate.Release(); }
    }

    /// <summary>The microphone of a remote is faint. Brings the voice up, and adds the silence Whisper needs after a short word.</summary>
    internal static float[] Prepare(short[] sound)
    {
        var peak = 1;
        foreach (var s in sound) peak = Math.Max(peak, Math.Abs((int)s));
        var gain = Math.Min(20f, 24000f / peak) / 32768f;
        var all = new float[Math.Max(sound.Length + 8000, 20000)];
        for (var i = 0; i < sound.Length; i++) all[i] = sound[i] * gain;
        return all;
    }

    private async Task Unload()
    {
        _idle?.Stop();
        await _gate.WaitAsync();
        try { _factory?.Dispose(); _factory = null; }
        finally { _gate.Release(); }
    }
}
