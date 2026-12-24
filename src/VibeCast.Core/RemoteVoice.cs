using System.Buffers.Binary;

namespace VibeCast.Core;

/// <summary>Unpacks the remote's sound: four bits for each sample, the upper four of a byte first (IMA ADPCM).</summary>
public sealed class Adpcm
{
    private static readonly int[] Steps =
    [
        7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371,
        408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845,
        8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767,
    ];
    private int _value, _step;

    public void Set(short value, int step) => (_value, _step) = (value, Math.Clamp(step, 0, Steps.Length - 1));

    public short[] Decode(ReadOnlySpan<byte> data)
    {
        var all = new short[data.Length * 2];
        for (var i = 0; i < data.Length; i++) (all[2 * i], all[2 * i + 1]) = (Next(data[i] >> 4), Next(data[i] & 15));
        return all;
    }

    private short Next(int code)
    {
        var step = Steps[_step];
        var change = step >> 3;
        if ((code & 4) != 0) change += step;
        if ((code & 2) != 0) change += step >> 1;
        if ((code & 1) != 0) change += step >> 2;
        _value = Math.Clamp((code & 8) != 0 ? _value - change : _value + change, short.MinValue, short.MaxValue);
        _step = Math.Clamp(_step + ((code & 7) < 4 ? -1 : ((code & 7) - 3) * 2), 0, Steps.Length - 1);
        return (short)_value;
    }
}

public enum VoiceEnd { Finished, Cancelled, Refused }

/// <summary>
/// The conversation with a remote's microphone, after Google's "Voice over BLE" 1.0 and the older 0.4. It knows nothing of Bluetooth:
/// messages go in, and commands and sound come out. All calls must come from one thread.
/// </summary>
public sealed class RemoteVoice(Action<byte[]> send)
{
    /// <summary>All sound comes out at this rate, as speech recognition wants it.</summary>
    public const int Rate = 16000;

    /// <summary>A recording as a WAV file. The microphone of a remote is faint, so the voice is brought up.</summary>
    public static byte[] Wave(IReadOnlyList<short> sound)
    {
        var peak = 1;
        foreach (var s in sound) peak = Math.Max(peak, Math.Abs((int)s));
        var gain = Math.Clamp(24000f / peak, 1, 20);
        var file = new byte[44 + sound.Count * 2];
        void Put(int at, string text) => System.Text.Encoding.ASCII.GetBytes(text, file.AsSpan(at));
        void Number(int at, int n) => System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(at), n);
        Put(0, "RIFF"); Number(4, file.Length - 8); Put(8, "WAVEfmt "); Number(16, 16);
        Number(20, 1 | 1 << 16); // PCM, one channel.
        Number(24, Rate); Number(28, Rate * 2);
        Number(32, 2 | 16 << 16); // Bytes of a sample, and its bits.
        Put(36, "data"); Number(40, sound.Count * 2);
        for (var i = 0; i < sound.Count; i++) System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(44 + i * 2), (short)(sound[i] * gain));
        return file;
    }
    private const long TapMs = 700, QuietMs = 1300, PatienceMs = 6000, LongestMs = 30000, SilentMs = 2500, ExtendMs = 7000;

    /// <summary>The version of the remote that answered, or 0 while it has not.</summary>
    public int Version { get; private set; }
    public bool Active { get; private set; }

    public event Action? Started;
    public event Action<short[]>? Sound;
    public event Action<VoiceEnd>? Ended;

    private readonly Adpcm _adpcm = new();
    private bool _wide, _synced, _headers, _asked, _remoteHolds, _handsFree, _spoke;
    private byte _stream;
    private short _last;
    private long _begun, _heard, _loud, _extended;
    private double _floor;

    /// <summary>Asks what the remote can do. Needed each time it connects, because it forgets.</summary>
    public void Hello() => send([0x0A, 0x01, 0x00, 0x00, 0x03, 0x03]);

    public void OnControl(ReadOnlySpan<byte> m, long now)
    {
        if (m.Length == 0) return;
        switch (m[0])
        {
            case 0x0B when m.Length >= 3: // What it can do.
                Version = BinaryPrimitives.ReadUInt16BigEndian(m[1..]);
                // The old version names the sound formats in two bytes, and puts a header before each piece of sound.
                _headers = Version < 0x0100;
                break;
            case 0x08: // The button was pressed, and the remote waits to be asked for sound. Older ones send this again for the second press.
                if (Active) { Stop(); break; }
                Ask(now);
                break;
            case 0x04: // Sound begins.
                var (reason, codec) = (m.Length > 1 ? m[1] : (byte)0, m.Length > 2 ? m[2] : (byte)1);
                (_wide, _stream, _remoteHolds) = ((codec & 2) != 0, m.Length > 3 ? m[3] : (byte)0, reason == 3);
                if (!_synced) _adpcm.Set(0, 0);
                _synced = _asked = false;
                _last = 0;
                if (Active) { _heard = now; break; } // The same request, going on after a short press.
                Begin(now);
                break;
            case 0x0A when m.Length >= 7: // Where the sound is, after some of it was lost.
                _wide = (m[1] & 2) != 0;
                _adpcm.Set(BinaryPrimitives.ReadInt16BigEndian(m[4..]), m[6]);
                _synced = !Active;
                break;
            case 0x00 when Active: // Sound ends.
                // Let go at once: a press, not a hold. Goes on listening until the person stops talking.
                if (_remoteHolds && !_handsFree && now - _begun < TapMs) { _handsFree = true; Ask(now); break; }
                if (_asked) break; // The end of the piece before the one that was just asked for.
                End(VoiceEnd.Finished);
                break;
            case 0x0C: // It will not.
                _asked = false;
                if (Active || !_remoteHolds) End(VoiceEnd.Refused);
                break;
        }
    }

    private void Ask(long now)
    {
        (_asked, _heard) = (true, now);
        // 1.0 wants the kind of use, live; 0.4 the sound format, 8 kHz.
        send(Version >= 0x0100 ? [0x0C, 0x00] : [0x0C, 0x00, 0x01]);
    }

    private void Begin(long now)
    {
        Active = true;
        (_handsFree, _spoke) = (!_remoteHolds, false);
        (_begun, _heard, _loud, _extended, _floor) = (now, now, now, now, 0);
        Started?.Invoke();
    }

    public void OnSound(ReadOnlySpan<byte> data, long now)
    {
        if (!Active || data.Length == 0) return;
        _heard = now;
        if (_headers)
        {
            if (data.Length <= 6) return;
            _adpcm.Set(BinaryPrimitives.ReadInt16BigEndian(data[3..]), data[5]);
            data = data[6..];
        }
        var sound = _adpcm.Decode(data);
        if (!_wide) sound = Double(sound);
        Listen(sound, now);
        Sound?.Invoke(sound);
    }

    private short[] Double(short[] sound)
    {
        var all = new short[sound.Length * 2];
        for (var i = 0; i < sound.Length; i++)
        {
            (all[2 * i], all[2 * i + 1]) = ((short)((_last + sound[i]) / 2), sound[i]);
            _last = sound[i];
        }
        return all;
    }

    /// <summary>Tells talking from a quiet room, whatever the level of the microphone.</summary>
    private void Listen(short[] sound, long now)
    {
        var level = Level(sound);
        _floor = _floor == 0 ? level : level < _floor ? _floor * 0.7 + level * 0.3 : _floor * 0.995 + level * 0.005;
        if (level < Math.Max(_floor * 2.5, 60)) return;
        (_loud, _spoke) = (now, true);
    }

    public static double Level(ReadOnlySpan<short> sound)
    {
        double sum = 0;
        foreach (var s in sound) sum += (double)s * s;
        return sound.Length == 0 ? 0 : Math.Sqrt(sum / sound.Length);
    }

    /// <summary>Call this a few times a second while <see cref="Waiting"/>.</summary>
    public void Tick(long now)
    {
        if (!Active)
        {
            if (_asked && now - _heard > SilentMs) { _asked = false; End(VoiceEnd.Refused); }
            return;
        }
        if (now - _heard > SilentMs) { Stop(); return; } // Out of reach, or asleep.
        if (now - _begun > LongestMs) { Stop(); return; }
        if (_handsFree && now - _loud > (_spoke ? QuietMs : PatienceMs)) { Stop(); return; }
        if (Version >= 0x0100 && now - _extended > ExtendMs) { _extended = now; send([0x0E, _stream]); }
    }

    public bool Waiting => Active || _asked;

    /// <summary>Closes the microphone and keeps what was said.</summary>
    public void Stop() => Close(VoiceEnd.Finished);
    /// <summary>Closes the microphone and forgets what was said.</summary>
    public void Cancel() => Close(VoiceEnd.Cancelled);

    private void Close(VoiceEnd how)
    {
        if (!Active) return;
        send(Version >= 0x0100 ? [0x0D, _stream] : [0x0D]);
        End(how);
    }

    private void End(VoiceEnd how)
    {
        (Active, _asked, _synced, _remoteHolds) = (false, false, false, false);
        Ended?.Invoke(how);
    }

    /// <summary>The connection is gone.</summary>
    public void Lost()
    {
        Version = 0;
        if (Waiting) End(VoiceEnd.Cancelled);
    }
}
