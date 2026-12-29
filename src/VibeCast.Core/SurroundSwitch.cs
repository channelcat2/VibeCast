using System.Buffers.Binary;

namespace VibeCast.Core;

/// <summary>
/// Has a sound output play surround for as long as something needs that. Windows mixes everything down to what an output is set to, which is stereo on
/// most TVs and receivers, also on those that take 7.1. Several things can need it at once, and it ends with the last of them.
/// </summary>
/// <param name="output">Makes the change, and remembers what has to be put back.</param>
/// <param name="device">The output that is used when none is named. Null without one.</param>
/// <param name="allowed">The person wants this.</param>
public sealed class SurroundSwitch(HdrSwitch output, Func<string?> device, Func<bool> allowed)
{
    /// <summary>How long it stays when nothing needs it any more. The next episode, or the next step through the sound modes, may need it again.</summary>
    public int LingerMs { get; init; } = 1500;
    /// <summary>How long anybody waits for it.</summary>
    public int PatienceMs { get; init; } = 4000;

    /// <summary>What has to be over before the output changes, such as the format for music.</summary>
    public Func<Task>? Before { get; init; }
    /// <summary>Something needs surround now.</summary>
    public bool Needed => _users.Count > 0;

    private readonly HashSet<string> _users = [];
    private int _turn;

    /// <summary>Says whether this one needs surround. Done when its sound can start.</summary>
    public async Task Use(string who, bool on, string? where = null)
    {
        var turn = ++_turn;
        if (on && allowed() && (where is { Length: > 0 } ? where : device()) is { } to)
        {
            _users.Add(who);
            if (Before is { } before)
            {
                await before();
                if (!_users.Contains(who)) return; // It ended meanwhile.
            }
            await Task.WhenAny(output.On(to), Task.Delay(PatienceMs));
            return;
        }
        var had = _users.Remove(who);
        if (_users.Count > 0) return;
        // One that had it may want it again in a moment. One that begins without it must not have the change in the middle of its sound.
        if (had) await Task.Delay(LingerMs);
        if (turn == _turn) await output.Off();
    }

    /// <summary>Puts everything back at once.</summary>
    public Task End()
    {
        _turn++;
        _users.Clear();
        return output.Off();
    }
}

/// <summary>How Windows writes down the format of an output: a WAVEFORMATEX, mostly with the part that names the speakers.</summary>
public static class SoundFormat
{
    private const int Size = 40;
    private static readonly Guid Whole = new("00000001-0000-0010-8000-00aa00389b71"), Float = new("00000003-0000-0010-8000-00aa00389b71");

    /// <summary>7.1, and 5.1 with the rear speakers behind or beside, in the masks of Windows.</summary>
    private static readonly (int Channels, int Speakers)[] Layouts = [(8, 0x63F), (6, 0x3F), (6, 0x60F)];

    public static int Channels(ReadOnlySpan<byte> format) => BinaryPrimitives.ReadInt16LittleEndian(format[2..]);
    public static int Rate(ReadOnlySpan<byte> format) => BinaryPrimitives.ReadInt32LittleEndian(format[4..]);

    /// <summary>For the log.</summary>
    public static string Tell(ReadOnlySpan<byte> format) => $"{Channels(format)} channels, {Rate(format)} Hz, {BinaryPrimitives.ReadInt16LittleEndian(format[14..])} bits"
        + (format.Length >= Size ? $", speakers {BinaryPrimitives.ReadInt32LittleEndian(format[20..]):x}" : "");

    /// <summary>Whether two mean the same, however they are written down.</summary>
    public static bool Same(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) => Channels(a) == Channels(b) && Rate(a) == Rate(b) && a[14] == b[14]
        && (a.Length < Size || b.Length < Size || a[18] == b[18] && a.Slice(20, 4).SequenceEqual(b.Slice(20, 4)));

    /// <summary>Surround formats to try instead of this one, best first. The rate stays, and so does the number of bits where the output allows it.</summary>
    public static IEnumerable<byte[]> Surround(byte[] now)
    {
        var rate = Rate(now);
        var bits = (Of: (int)BinaryPrimitives.ReadInt16LittleEndian(now.AsSpan(14)), Used: 0);
        bits.Used = now.Length >= Size ? BinaryPrimitives.ReadInt16LittleEndian(now.AsSpan(18)) : bits.Of;
        (int Of, int Used)[] depths = [bits, (32, 24), (24, 24), (16, 16)];
        foreach (var (channels, speakers) in Layouts)
            foreach (var hz in new[] { rate, 48000 }.Distinct())
                foreach (var (of, used) in depths.Distinct()) yield return Make(channels, speakers, hz, of, used, false);
    }

    /// <summary>What music is made with: 44.1 kHz and, at its best, 24 bits.</summary>
    public const int MusicRate = 44100;
    /// <summary>Music goes out as it is.</summary>
    public static bool IsMusic(ReadOnlySpan<byte> format) => Rate(format) == MusicRate && BinaryPrimitives.ReadInt16LittleEndian(format[(format.Length >= Size ? 18 : 14)..]) >= 24;
    /// <summary>Formats for music to try instead of this one, best first. The speakers stay.</summary>
    public static IEnumerable<byte[]> Music(byte[] now)
    {
        var speakers = now.Length >= Size ? BinaryPrimitives.ReadInt32LittleEndian(now.AsSpan(20)) : Channels(now) == 1 ? 4 : 3;
        foreach (var (of, used) in new[] { (32, 24), (24, 24) }) yield return Make(Channels(now), speakers, MusicRate, of, used, false);
    }

    /// <summary>What Windows mixes in for an output with this format.</summary>
    public static byte[] Mix(byte[] format) =>
        Make(Channels(format), format.Length >= Size ? BinaryPrimitives.ReadInt32LittleEndian(format.AsSpan(20)) : Channels(format) == 1 ? 4 : 3, Rate(format), 32, 32, true);

    private static byte[] Make(int channels, int speakers, int rate, int bits, int used, bool isFloat)
    {
        var f = new byte[Size];
        void Short(int at, int value) => BinaryPrimitives.WriteInt16LittleEndian(f.AsSpan(at), (short)value);
        void Int(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(f.AsSpan(at), value);
        var frame = channels * bits / 8;
        BinaryPrimitives.WriteUInt16LittleEndian(f, 0xFFFE);
        Short(2, channels); Int(4, rate); Int(8, rate * frame); Short(12, frame); Short(14, bits); Short(16, Size - 18); Short(18, used); Int(20, speakers);
        (isFloat ? Float : Whole).TryWriteBytes(f.AsSpan(24));
        return f;
    }
}

/// <summary>Why a YouTube video plays in stereo, as surround.js tells it.</summary>
public static class SurroundReason
{
    public static string Tell(string why) => why switch
    {
        "none" => "the video has no 5.1",
        "failed" => "5.1 did not play before",
        "decoder" => "this browser decodes no Dolby",
        "format" => "its 5.1 is in no format that this browser decodes",
        "output" => "the sound output or the settings allow only stereo",
        "youtube" => "YouTube's player chose stereo",
        _ => "it is not known",
    };
}
