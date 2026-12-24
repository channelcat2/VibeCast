using System.Runtime.InteropServices;

namespace VibeCast.Mirror;

/// <summary>Windows' own H.264, called directly. Both ways work without a delay of their own: a picture goes in and the same one comes out.</summary>
internal static unsafe class Mf
{
    public const int NeedMore = unchecked((int)0xC00D6D72), Changed = unchecked((int)0xC00D6D61), NotAccepting = unchecked((int)0xC00D36B5);
    public static readonly Guid
        Major = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), Rate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e"),
        Interlace = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"), Size = new("1652c33d-d6b2-4012-b834-72030849a37d"), Fps = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
        Shape = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), Profile = new("ad76a80b-2d5c-4e0b-b375-64e520137036"),
        Video = new("73646976-0000-0010-8000-00aa00389b71"), H264 = new("34363248-0000-0010-8000-00aa00389b71"), Nv12 = new("3231564e-0000-0010-8000-00aa00389b71"),
        Encoder = new("6ca50344-051a-4ded-9779-a43305165e35"), Decoder = new("62ce7e72-4c71-4d20-b15d-452831a87d9d"),
        Transform = new("bf94c121-5b05-4e6f-8000-ba598961414d"), CodecApi = new("901db4c7-31ce-41a2-85dc-8fa0bf41b8da"),
        LowLatency = new("9c27891a-ed7a-40e1-88e8-b22727a024ee"), RateMode = new("1c0608e9-370c-4710-8a58-cb6181c42423"), MeanRate = new("f7222374-2144-4815-b550-a37f8e12ee52"),
        Gop = new("95f31b26-95a4-41aa-9303-246a7fc6eef1"), Force = new("398c1b98-8353-475a-9ef2-8f265d260345"), Speed = new("98332df8-03cd-476b-89fa-3f9e442dec9f");

    private static readonly Lazy<int> Begun = new(() => MFStartup(0x20070, 1)); // For as long as VibeCast runs.

    public static nint Create(Guid what)
    {
        Check(Begun.Value);
        CoInitializeEx(0, 0); // Fine too when the thread has said so before.
        nint made;
        var iid = Transform;
        Check(CoCreateInstance(&what, 0, 1, &iid, &made));
        return made;
    }

    public static void Check(int hr) { if (hr < 0) throw new COMException("Video", hr); }
    public static void Drop(ref nint o) { if (o != 0) Marshal.Release(o); o = 0; }
    private static void** Table(nint o) => *(void***)o;

    // Each call goes by its place in the table of the object: IUnknown has the first three, IMFAttributes the 30 after them.
    public static void Set(nint o, Guid key, uint v) => Check(((delegate* unmanaged<nint, Guid*, uint, int>)Table(o)[21])(o, &key, v));
    public static void Set(nint o, Guid key, uint high, uint low) => Check(((delegate* unmanaged<nint, Guid*, ulong, int>)Table(o)[22])(o, &key, (ulong)high << 32 | low));
    public static void Set(nint o, Guid key, Guid v) => Check(((delegate* unmanaged<nint, Guid*, Guid*, int>)Table(o)[24])(o, &key, &v));
    public static ulong Get(nint o, Guid key) { ulong v; Check(((delegate* unmanaged<nint, Guid*, ulong*, int>)Table(o)[8])(o, &key, &v)); return v; }
    public static Guid GetGuid(nint o, Guid key) { Guid v; Check(((delegate* unmanaged<nint, Guid*, Guid*, int>)Table(o)[10])(o, &key, &v)); return v; }

    public static nint Type(Guid sub, int w, int h, int fps)
    {
        nint t;
        Check(MFCreateMediaType(&t));
        Set(t, Major, Video);
        Set(t, Sub, sub);
        Set(t, Size, (uint)w, (uint)h);
        Set(t, Fps, (uint)fps, 1000);
        Set(t, Shape, 1, 1);
        Set(t, Interlace, 2);
        return t;
    }

    public static nint Attributes(nint mft) { nint a; Check(((delegate* unmanaged<nint, nint*, int>)Table(mft)[8])(mft, &a)); return a; }
    public static int OutputInfo(nint mft) { var i = stackalloc int[3]; Check(((delegate* unmanaged<nint, uint, int*, int>)Table(mft)[7])(mft, 0, i)); return i[1]; }
    public static bool MakesSamples(nint mft) { var i = stackalloc int[3]; Check(((delegate* unmanaged<nint, uint, int*, int>)Table(mft)[7])(mft, 0, i)); return (i[0] & 0x100) != 0; }
    public static nint Available(nint mft, int i) { nint t; return ((delegate* unmanaged<nint, uint, uint, nint*, int>)Table(mft)[14])(mft, 0, (uint)i, &t) < 0 ? 0 : t; }
    public static void Input(nint mft, nint type) => Check(((delegate* unmanaged<nint, uint, nint, uint, int>)Table(mft)[15])(mft, 0, type, 0));
    public static void Output(nint mft, nint type) => Check(((delegate* unmanaged<nint, uint, nint, uint, int>)Table(mft)[16])(mft, 0, type, 0));
    public static void Tell(nint mft, uint message) => Check(((delegate* unmanaged<nint, uint, nuint, int>)Table(mft)[23])(mft, message, 0));
    public static int Put(nint mft, nint sample) => ((delegate* unmanaged<nint, uint, nint, uint, int>)Table(mft)[24])(mft, 0, sample, 0);
    public static int Take(nint mft, nint sample, out nint made)
    {
        var o = new Out { Sample = sample };
        uint status;
        var hr = ((delegate* unmanaged<nint, uint, uint, Out*, uint*, int>)Table(mft)[25])(mft, 0, 1, &o, &status);
        if (o.Events != 0) Marshal.Release(o.Events);
        made = o.Sample;
        return hr;
    }
    private struct Out { public uint Stream; public nint Sample; public uint Status; public nint Events; }

    /// <summary>A setting of the encoder. Those that a version of Windows doesn't know are left out.</summary>
    public static bool Setting(nint mft, Guid key, uint value, bool flag = false)
    {
        nint api;
        var iid = CodecApi;
        if (Marshal.QueryInterface(mft, in iid, out api) < 0) return false;
        var v = stackalloc ulong[3];
        (v[0], v[1], v[2]) = (flag ? 11ul : 19ul, flag ? value != 0 ? 0xFFFFul : 0 : value, 0);
        var hr = ((delegate* unmanaged<nint, Guid*, ulong*, int>)Table(api)[9])(api, &key, v);
        Marshal.Release(api);
        return hr >= 0;
    }

    /// <summary>A sample with a buffer of its own.</summary>
    public static nint Sample(int bytes, out nint buffer)
    {
        nint s, b;
        Check(MFCreateSample(&s));
        Check(MFCreateMemoryBuffer((uint)bytes, &b));
        Check(((delegate* unmanaged<nint, nint, int>)Table(s)[42])(s, b));
        buffer = b;
        return s;
    }
    public static void Time(nint sample, long at, long length)
    {
        Check(((delegate* unmanaged<nint, long, int>)Table(sample)[36])(sample, at));
        Check(((delegate* unmanaged<nint, long, int>)Table(sample)[38])(sample, length));
    }
    public static nint Whole(nint sample) { nint b; Check(((delegate* unmanaged<nint, nint*, int>)Table(sample)[41])(sample, &b)); return b; }
    public static byte* Lock(nint buffer, out int used) { byte* p; uint most, now; Check(((delegate* unmanaged<nint, byte**, uint*, uint*, int>)Table(buffer)[3])(buffer, &p, &most, &now)); used = (int)now; return p; }
    public static void Unlock(nint buffer) => ((delegate* unmanaged<nint, int>)Table(buffer)[4])(buffer);
    public static void Used(nint buffer, int bytes) => Check(((delegate* unmanaged<nint, uint, int>)Table(buffer)[6])(buffer, (uint)bytes));

    [DllImport("mfplat")] private static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat")] private static extern int MFCreateMediaType(nint* type);
    [DllImport("mfplat")] private static extern int MFCreateSample(nint* sample);
    [DllImport("mfplat")] private static extern int MFCreateMemoryBuffer(uint bytes, nint* buffer);
    [DllImport("ole32")] private static extern int CoCreateInstance(Guid* what, nint outer, uint where, Guid* iid, nint* made);
    [DllImport("ole32")] private static extern int CoInitializeEx(nint nothing, uint how);
}

/// <summary>How a picture of a game goes through the video. Small ones go in twice as large, for video keeps colours only at half the size: so not one point of them is blurred.</summary>
internal readonly record struct VideoSize(int W, int H, int Scale)
{
    /// <param name="Scale">2 for twice as large, 1 as it is, -2 for half as large.</param>
    public static VideoSize Of(int w, int h) => new(w, h, w <= 400 && h <= 400 ? 2 : (long)w * h > 1920 * 1088 ? -2 : 1);
    public int VideoW => Round(Scale == 2 ? W * 2 : Scale == -2 ? W / 2 : W);
    public int VideoH => Round(Scale == 2 ? H * 2 : Scale == -2 ? H / 2 : H);
    /// <summary>As it comes out again.</summary>
    public (int W, int H) Shown => Scale == -2 ? (W / 2, H / 2) : (W, H);
    private static int Round(int n) => Math.Max(64, (n + 15) & ~15);

    /// <summary>What fits a good picture, in bits a second.</summary>
    public int Rate => (int)Math.Clamp((long)VideoW * VideoH * 60 / 7, 2_500_000, 14_000_000);
}

/// <summary>Points to video and back, with the colours as they are and no part of their range lost.</summary>
internal static unsafe class Colours
{
    /// <summary>To brightness for each point, and colour for each four. What lies outside of the picture repeats its edge, which costs the least.</summary>
    public static void ToVideo(byte* from, VideoSize fit, byte* to)
    {
        var (w, h) = (fit.VideoW, fit.VideoH);
        var uv = to + w * h;
        var row = fit.W * 4;
        if (fit.Scale == 2)
        {
            for (var y = 0; y < h / 2; y++)
            {
                var s = from + Math.Min(y, fit.H - 1) * row;
                byte* a = to + y * 2 * w, b = a + w, c = uv + y * w;
                for (var x = 0; x < w / 2; x++)
                {
                    var p = s + Math.Min(x, fit.W - 1) * 4;
                    int bl = p[0], g = p[1], r = p[2];
                    a[x * 2] = a[x * 2 + 1] = b[x * 2] = b[x * 2 + 1] = Y(r, g, bl);
                    c[x * 2] = U(r, g, bl);
                    c[x * 2 + 1] = V(r, g, bl);
                }
            }
            return;
        }
        var step = fit.Scale == -2 ? 2 : 1;
        Lines(h / 2, w, line =>
        {
            var y = line * 2;
            for (var x = 0; x < w; x += 2)
            {
                int rs = 0, gs = 0, bs = 0;
                for (var i = 0; i < 4; i++)
                {
                    var (px, py) = (Math.Min((x + (i & 1)) * step, fit.W - step), Math.Min((y + (i >> 1)) * step, fit.H - step));
                    var p = from + py * row + px * 4;
                    int bl = p[0], g = p[1], r = p[2];
                    if (step == 2)
                    {
                        var q = p + row;
                        (bl, g, r) = ((bl + p[4] + q[0] + q[4]) >> 2, (g + p[5] + q[1] + q[5]) >> 2, (r + p[6] + q[2] + q[6]) >> 2);
                    }
                    to[(y + (i >> 1)) * w + x + (i & 1)] = Y(r, g, bl);
                    (rs, gs, bs) = (rs + r, gs + g, bs + bl);
                }
                (rs, gs, bs) = (rs >> 2, gs >> 2, bs >> 2);
                uv[y / 2 * w + x] = U(rs, gs, bs);
                uv[y / 2 * w + x + 1] = V(rs, gs, bs);
            }
        });
    }

    /// <param name="stride">Of the video, which may be wider than it was said to be.</param>
    public static void FromVideo(byte* from, int stride, int rows, VideoSize fit, byte* to)
    {
        var uv = from + stride * rows;
        var (w, h) = fit.Shown;
        Lines(h, w, y =>
        {
            var o = (uint*)(to + y * w * 4);
            if (fit.Scale == 2)
            {
                byte* a = from + y * 2 * stride, b = a + stride, c = uv + y * stride;
                for (var x = 0; x < w; x++) o[x] = Point((a[x * 2] + a[x * 2 + 1] + b[x * 2] + b[x * 2 + 1] + 2) >> 2, c[x * 2], c[x * 2 + 1]);
            }
            else
            {
                byte* a = from + y * stride, c = uv + y / 2 * stride;
                for (var x = 0; x < w; x++) o[x] = Point(a[x], c[x & ~1], c[x | 1]);
            }
        });
    }

    private static readonly ParallelOptions Few = new() { MaxDegreeOfParallelism = 4 };
    /// <summary>Large pictures are shared out, so that they are not late. For small ones that would take longer than it saves.</summary>
    private static void Lines(int count, int wide, Action<int> line)
    {
        if (wide > 800) Parallel.For(0, count, Few, line);
        else for (var y = 0; y < count; y++) line(y);
    }

    private static byte Y(int r, int g, int b) => (byte)((13933 * r + 46871 * g + 4732 * b + 32768) >> 16);
    private static byte U(int r, int g, int b) => (byte)Math.Clamp(((-7509 * r - 25259 * g + 32768 * b + 32768) >> 16) + 128, 0, 255);
    private static byte V(int r, int g, int b) => (byte)Math.Clamp(((32768 * r - 29763 * g - 3005 * b + 32768) >> 16) + 128, 0, 255);
    private static uint Point(int y, int u, int v)
    {
        (u, v) = (u - 128, v - 128);
        var r = y + ((103206 * v + 32768) >> 16);
        var g = y - ((12276 * u + 30679 * v + 32768) >> 16);
        var b = y + ((121609 * u + 32768) >> 16);
        return 0xFF000000 | (uint)Clip(r) << 16 | (uint)Clip(g) << 8 | (uint)Clip(b);
    }
    private static int Clip(int n) => (uint)n <= 255 ? n : n < 0 ? 0 : 255;
}

/// <summary>Makes video of pictures of one size.</summary>
internal sealed unsafe class Encoder : IDisposable
{
    private nint _mft;
    private readonly int _bytes;
    private readonly long _length;
    private long _count;
    public VideoSize Fit { get; }
    public int Rate { get; private set; }

    public Encoder(VideoSize fit, double fps, int rate)
    {
        (Fit, Rate, _length, _bytes) = (fit, rate, (long)(1e7 / fps), fit.VideoW * fit.VideoH * 3 / 2);
        _mft = Mf.Create(Mf.Encoder);
        nint input = 0, output = 0;
        try
        {
            Mf.Setting(_mft, Mf.LowLatency, 1, true);
            Mf.Setting(_mft, Mf.RateMode, 0);
            Mf.Setting(_mft, Mf.MeanRate, (uint)rate);
            Mf.Setting(_mft, Mf.Gop, 60_000); // One that stands on its own is made when it is asked for.
            Mf.Setting(_mft, Mf.Speed, 20);
            output = Mf.Type(Mf.H264, fit.VideoW, fit.VideoH, (int)Math.Round(fps * 1000));
            Mf.Set(output, Mf.Rate, (uint)rate);
            Mf.Set(output, Mf.Profile, 77);
            Mf.Output(_mft, output);
            input = Mf.Type(Mf.Nv12, fit.VideoW, fit.VideoH, (int)Math.Round(fps * 1000));
            Mf.Input(_mft, input);
            Mf.Tell(_mft, 0x10000000); // It begins.
            Mf.Tell(_mft, 0x10000003);
        }
        catch { Dispose(); throw; }
        finally { Mf.Drop(ref input); Mf.Drop(ref output); }
    }

    /// <summary>From now on it may take this much.</summary>
    public void Take(int rate) { if (rate != Rate && Mf.Setting(_mft, Mf.MeanRate, (uint)rate)) Rate = rate; }

    /// <param name="whole">It must stand on its own.</param>
    /// <returns>The video, or null when there is none for this picture.</returns>
    public byte[]? Encode(byte[] picture, bool whole)
    {
        if (picture.Length < Fit.W * Fit.H * 4) throw new ArgumentException("Too small a picture");
        if (whole && _count > 0) Mf.Setting(_mft, Mf.Force, 1);
        var sample = Mf.Sample(_bytes, out var buffer);
        try
        {
            fixed (byte* p = picture) Colours.ToVideo(p, Fit, Mf.Lock(buffer, out _));
            Mf.Unlock(buffer);
            Mf.Used(buffer, _bytes);
            Mf.Time(sample, _count++ * _length, _length);
            Mf.Check(Mf.Put(_mft, sample));
        }
        finally { Mf.Drop(ref buffer); Mf.Drop(ref sample); }
        byte[]? all = null;
        while (true)
        {
            nint mine = 0, room = 0;
            if (!Mf.MakesSamples(_mft)) mine = Mf.Sample(Math.Max(Mf.OutputInfo(_mft), _bytes), out room);
            var hr = Mf.Take(_mft, mine, out var made);
            try
            {
                if (hr == Mf.NeedMore) return all;
                Mf.Check(hr);
                var whole2 = Mf.Whole(made);
                var data = new ReadOnlySpan<byte>(Mf.Lock(whole2, out var used), used);
                all = all is null ? data.ToArray() : [.. all, .. data];
                Mf.Unlock(whole2);
                Mf.Drop(ref whole2);
            }
            finally { if (made != mine) Mf.Drop(ref made); Mf.Drop(ref room); Mf.Drop(ref mine); }
        }
    }

    public void Dispose() => Mf.Drop(ref _mft);
}

/// <summary>Makes pictures of the video again.</summary>
internal sealed unsafe class Decoder : IDisposable
{
    private nint _mft;
    private int _stride, _rows;
    private long _count;
    public VideoSize Fit { get; }

    public Decoder(VideoSize fit)
    {
        Fit = fit;
        _mft = Mf.Create(Mf.Decoder);
        nint input = 0;
        try
        {
            var a = Mf.Attributes(_mft);
            Mf.Set(a, Mf.LowLatency, 1);
            Mf.Drop(ref a);
            input = Mf.Type(Mf.H264, fit.VideoW, fit.VideoH, 60_000);
            Mf.Input(_mft, input);
            Choose();
            Mf.Tell(_mft, 0x10000000);
            Mf.Tell(_mft, 0x10000003);
        }
        catch { Dispose(); throw; }
        finally { Mf.Drop(ref input); }
    }

    private void Choose()
    {
        for (var i = 0; Mf.Available(_mft, i) is var t && t != 0; i++)
        {
            if (Mf.GetGuid(t, Mf.Sub) != Mf.Nv12) { Mf.Drop(ref t); continue; }
            Mf.Output(_mft, t);
            var size = Mf.Get(t, Mf.Size);
            (_stride, _rows) = ((int)(size >> 32), (int)(uint)size);
            Mf.Drop(ref t);
            return;
        }
        throw new COMException("No picture comes out of the video");
    }

    /// <summary>The newest picture that is ready, into a place for it. False when there is none yet.</summary>
    public bool Decode(ReadOnlySpan<byte> video, byte[] picture)
    {
        var (w, h) = Fit.Shown;
        if (picture.Length < w * h * 4) throw new ArgumentException("Too small a place");
        var sample = Mf.Sample(video.Length, out var buffer);
        try
        {
            video.CopyTo(new Span<byte>(Mf.Lock(buffer, out _), video.Length));
            Mf.Unlock(buffer);
            Mf.Used(buffer, video.Length);
            Mf.Time(sample, _count++ * 166_667, 166_667);
            Mf.Check(Mf.Put(_mft, sample));
        }
        finally { Mf.Drop(ref buffer); Mf.Drop(ref sample); }
        var any = false;
        while (true)
        {
            nint mine = 0, room = 0;
            if (!Mf.MakesSamples(_mft)) mine = Mf.Sample(Math.Max(Mf.OutputInfo(_mft), _stride * _rows * 3 / 2), out room);
            var hr = Mf.Take(_mft, mine, out var made);
            try
            {
                if (hr == Mf.NeedMore) return any;
                if (hr == Mf.Changed) { Choose(); continue; }
                Mf.Check(hr);
                var whole = Mf.Whole(made);
                var from = Mf.Lock(whole, out var used);
                if (used >= _stride * _rows * 3 / 2 && _stride >= Fit.VideoW && _rows >= Fit.VideoH) { fixed (byte* to = picture) Colours.FromVideo(from, _stride, _rows, Fit, to); any = true; }
                Mf.Unlock(whole);
                Mf.Drop(ref whole);
            }
            finally { if (made != mine) Mf.Drop(ref made); Mf.Drop(ref room); Mf.Drop(ref mine); }
        }
    }

    public void Dispose() => Mf.Drop(ref _mft);
}

/// <summary>How much the video may take, by how the line of those who look on copes. It gives way fast and comes back slowly.</summary>
internal sealed class Pace(int full)
{
    private readonly int _most = full;
    private readonly Dictionary<byte, int> _best = [];
    private int _worst;
    private long _changed, _bad;
    public int Rate { get; private set; } = full;
    private int Least => Math.Min(_most, 1_000_000);

    /// <summary>Somebody said how late a picture came. What is always there is the way itself; what is added is a line that is too full.</summary>
    public void Late(byte who, int ms)
    {
        if (ms <= 0) return;
        _best[who] = _best.TryGetValue(who, out var best) ? Math.Min(best, ms) : ms;
        _worst = Math.Max(_worst, ms - _best[who]);
    }
    public void Gone(byte who) => _best.Remove(who);
    /// <summary>Pictures had to be left out.</summary>
    public void Lost() => _worst = Math.Max(_worst, 1000);

    /// <summary>Looks again about once a second.</summary>
    public int Next(long now)
    {
        if (now - _changed < 1000) return Rate;
        _changed = now;
        if (_worst > 120) (Rate, _bad) = (Math.Max(Least, Rate * 7 / 10), now);
        else if (now - _bad > 8000 && Rate < _most) Rate = Math.Min(_most, Rate + _most / 20);
        _worst = 0;
        return Rate;
    }
}
