using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Puts a filter on the films that VLC plays. VLC 3 has no way to add one, so this steps in where VLC hands each finished picture
/// to Windows (IDXGISwapChain.Present), copies it, and lets the filter draw it anew in its place, on the graphics card and without a delay.
/// Until somebody chooses a filter, a film is shown without its black bars or one without HDR is made brighter, nothing of this is in place. Every other picture passes untouched.
/// Other windows, the small previews and copy-protected apps never come through here.
/// </summary>
internal sealed unsafe class FilmFilter
{
    private sealed record Wanted(VideoFilter Filter, IReadOnlyDictionary<string, double> Values);

    private static FilmFilter? s_one;
    private static delegate* unmanaged[Stdcall]<nint, uint, uint, int> s_present;
    private static delegate* unmanaged[Stdcall]<nint, uint, uint, nint, int> s_present1;

    private readonly nint _window;
    private readonly Action<VideoFilter, Exception> _failed;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Lock _lock = new();
    private volatile Wanted? _wanted;
    /// <summary>The film has HDR. On a screen that shows HDR, VLC then draws with the PQ curve.</summary>
    public volatile bool HdrFilm;

    private volatile int _white;
    /// <summary>VLC draws a film without HDR for a screen in HDR, with its white at <see cref="FilmLight.WhiteNits"/>. This is how bright it is to be, in nits. 0 for all other films.</summary>
    public int White
    {
        get => _white;
        set
        {
            _white = value;
            if (value > FilmLight.WhiteNits && s_present is null) Install();
        }
    }
    private bool Lit => _white > 0;
    private bool _dim; // Making this film brighter failed, so it stays as VLC made it.

    private long _ownSize;
    /// <summary>The size of the film's own picture, as far as it is shown. VLC has it enlarged for the screen by the time a filter gets it.</summary>
    public (int Width, int Height) Made { get => ((int)(Interlocked.Read(ref _ownSize) >> 32), (int)Interlocked.Read(ref _ownSize)); set => Interlocked.Exchange(ref _ownSize, (long)value.Width << 32 | (uint)value.Height); }

    /// <param name="window">Only what VLC draws in this window is changed.</param>
    /// <param name="failed">A filter that could not draw. It is off already. Called on VLC's thread.</param>
    public FilmFilter(nint window, Action<VideoFilter, Exception> failed) => (_window, _failed, s_one) = (window, failed, this);

    /// <summary>Pictures that a filter drew, for checks.</summary>
    public long Drawn { get; private set; }

    public string Describe() => $"{(s_present is null ? "nothing in place" : "in place")}, {Drawn} pictures, {_made.Width}x{_made.Height}, format {_made.Format}, {(Lit ? "SDR in PQ" : HdrFilm && _hdrScreen ? "PQ" : "SDR")}, peak {_peak}";

    public void Use(VideoFilter? filter, IReadOnlyDictionary<string, double>? values)
    {
        if (filter is not null && s_present is null) Install();
        _wanted = filter is null || values is null ? null : new(filter, values);
    }

    /// <summary>The film is over. What was made for its device goes.</summary>
    public void Rest()
    {
        lock (_lock) { Drop(); DropRows(); _dim = false; }
    }

    // ---- Watching the edges of a film that is shown without its black bars ----

    private const int EveryMs = 200, Often = 3;
    private volatile Action? _reached;
    private nint _rows;          // The first and the last row of a picture, on their way to the processor.
    private nint _rowsDevice;
    private uint _rowsWidth, _rowsFormat;
    private bool _rowsFull;
    private long _nextRows;
    private int _times;
    private byte[] _light = [];

    /// <summary>
    /// Tells when the film's picture reaches into the bars that were left out. A few of their rows are still on the screen, at its upper and lower edge,
    /// and those are black for as long as the picture ends before them.
    /// </summary>
    /// <param name="reached">Called once, on VLC's thread. Null to stop watching.</param>
    public void Watch(Action? reached)
    {
        if (reached is not null && s_present is null) Install();
        _times = 0;
        _reached = reached;
    }

    private void LookAtEdges(nint chain, SwapChainDesc d)
    {
        var now = _clock.ElapsedMilliseconds;
        if (now < _nextRows || d.Format is not (24 or 28 or 87) || d.Samples > 1 || d.Height < 2) return;
        nint device = 0, context = 0, buffer = 0;
        Guid device1 = Device1, texture2D = Texture2D;
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)(*(nint**)chain)[7])(chain, &device1, &device));
        try
        {
            ((delegate* unmanaged[Stdcall]<nint, nint*, void>)(*(nint**)device)[40])(device, &context);
            if (_rows == 0 || device != _rowsDevice || d.Width != _rowsWidth || d.Format != _rowsFormat)
            {
                DropRows();
                var t = new TextureDesc { Width = d.Width, Height = 2, Mips = 1, Layers = 1, Format = d.Format, Samples = 1, Usage = 3, Cpu = 0x20000 };
                nint rows = 0;
                Check(((delegate* unmanaged[Stdcall]<nint, TextureDesc*, nint, nint*, int>)(*(nint**)device)[5])(device, &t, 0, &rows));
                Marshal.AddRef(device);
                (_rows, _rowsDevice, _rowsWidth, _rowsFormat, _rowsFull) = (rows, device, d.Width, d.Format, false);
            }
            if (_rowsFull)
            {
                Mapped m;
                var got = ((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, Mapped*, int>)(*(nint**)context)[14])(context, _rows, 0, 1, 0x100000, &m); // Never waits for the graphics card.
                if (got < 0) return;
                var reaches = Reaches((uint*)m.Data) || Reaches((uint*)(m.Data + (nint)m.RowPitch));
                ((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)(*(nint**)context)[15])(context, _rows, 0);
#if DEBUG
                if (reaches) Dev.Note($"in the bars: {d.Width}x{d.Height}, light {_light.Min()} to {_light.Max()}, {_light.Average(b => (double)b):0.0}");
#endif
                _rowsFull = false;
                _nextRows = now + EveryMs;
                _times = reaches ? _times + 1 : 0;
                if (_times < Often) return;
                var tell = _reached;
                _reached = null;
                tell?.Invoke();
                return;
            }
            Check(((delegate* unmanaged[Stdcall]<nint, uint, Guid*, nint*, int>)(*(nint**)chain)[9])(chain, 0, &texture2D, &buffer));
            for (uint i = 0; i < 2; i++)
            {
                var y = i * (d.Height - 1);
                var box = new Box { Right = d.Width, Top = y, Bottom = y + 1, Back = 1 };
                ((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, uint, nint, uint, Box*, void>)(*(nint**)context)[46])(context, _rows, 0, 0, i, 0, buffer, 0, &box);
            }
            _rowsFull = true;
        }
        finally
        {
            Release(buffer);
            Release(context);
            Release(device);
        }

        bool Reaches(uint* row)
        {
            var n = (int)d.Width / 4; // Every fourth pixel is plenty.
            if (_light.Length != n) _light = new byte[n];
            for (var x = 0; x < n; x++)
            {
                var p = row[x * 4];
                _light[x] = d.Format == 24 && Math.Max(p & 1023, Math.Max(p >> 10 & 1023, p >> 20 & 1023)) is var most ? Lit ? Plain[most] : (byte)(most >> 2)
                    : (byte)Math.Max(p & 255, Math.Max(p >> 8 & 255, p >> 16 & 255));
            }
            return BlackBars.Reaches(_light);
        }
    }

    private static readonly byte[] Plain = [.. Enumerable.Range(0, 1024).Select(FilmLight.Plain)];

    private void DropRows()
    {
        Release(ref _rows);
        Release(ref _rowsDevice);
    }

    // ---- Stepping in ----

    /// <summary>All swap chains of Windows share one table of functions. A short-lived one shows where it is.</summary>
    private static void Install()
    {
        var window = CreateWindowExW(0, "Static", "", 0, 0, 0, 8, 8, -3 /* only for messages */, 0, 0, 0);
        nint chain = 0, device = 0, context = 0;
        try
        {
            var d = new SwapChainDesc { Width = 8, Height = 8, Format = 28, Samples = 1, Usage = 0x20, Buffers = 2, Window = window, Windowed = 1, Effect = 4 };
            Check(D3D11CreateDeviceAndSwapChain(0, Driver, 0, 0, null, 0, 7, &d, &chain, &device, null, &context));
            var table = *(nint**)chain;
            s_present = (delegate* unmanaged[Stdcall]<nint, uint, uint, int>)table[8];
            s_present1 = (delegate* unmanaged[Stdcall]<nint, uint, uint, nint, int>)table[22];
            Put(table + 22, (nint)(delegate* unmanaged[Stdcall]<nint, uint, uint, nint, int>)&Present1);
            Put(table + 8, (nint)(delegate* unmanaged[Stdcall]<nint, uint, uint, int>)&Present);
        }
        finally
        {
            Release(context);
            Release(chain);
            Release(device);
            DestroyWindow(window);
        }

        static void Put(nint* at, nint function)
        {
            if (!VirtualProtect(at, (nuint)sizeof(nint), 0x40, out var was)) throw new InvalidOperationException("Windows keeps its table of functions closed.");
            Interlocked.Exchange(ref *at, function);
            VirtualProtect(at, (nuint)sizeof(nint), was, out _);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Present(nint chain, uint interval, uint flags)
    {
        if ((flags & 1) == 0) s_one?.Picture(chain);
        return s_present(chain, interval, flags);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Present1(nint chain, uint interval, uint flags, nint parameters)
    {
        if ((flags & 1) == 0) s_one?.Picture(chain);
        return s_present1(chain, interval, flags, parameters);
    }

    // ---- One picture ----

    private nint _device, _context, _state, _copy, _view;
    private SwapChainDesc _made;
    private IFilterPass? _pass;
    private VideoFilter? _passOf;
    private PlainFilm? _plain;
    private float _peak;
    private bool _hdrScreen;

    private void Picture(nint chain)
    {
        var wanted = _wanted;
        var brighter = wanted is null && _white > FilmLight.WhiteNits && !_dim;
#if DEBUG
        if (wanted is null && !brighter && _reached is null && _probe is null) return;
#else
        if (wanted is null && !brighter && _reached is null) return;
#endif
        SwapChainDesc d;
        if (((delegate* unmanaged[Stdcall]<nint, SwapChainDesc*, int>)(*(nint**)chain)[12])(chain, &d) < 0 || !IsChild(_window, d.Window)) return;
        lock (_lock)
        {
            if (_reached is not null)
            {
                try { LookAtEdges(chain, d); } // Before a filter draws, which may light up the edges.
                catch (Exception e)
                {
                    _reached = null;
                    DropRows();
                    VlcEngine.Log($"the edges of the film can't be watched: {e.Message}");
                }
            }
            if (wanted is not null)
            {
                try { Draw(chain, d, wanted); }
                catch (Exception e)
                {
                    _wanted = null;
                    Drop();
                    _failed(wanted.Filter, e);
                }
            }
            else if (brighter && d.Format == 24)
            {
                try { Draw(chain, d, null); }
                catch (Exception e)
                {
                    _dim = true;
                    Drop();
                    VlcEngine.Log($"the film can't be made brighter: {e.Message}");
                }
            }
#if DEBUG
            if (_probe is { } probe) { _probe = null; probe.TrySetResult(Probed(chain, d)); }
#endif
        }
    }

#if DEBUG
    private volatile TaskCompletionSource<string>? _probe;

    /// <summary>What goes to the screen, for checks: 16 points along the middle of the next picture, in the numbers of the picture itself.</summary>
    public Task<string> Probe()
    {
        if (s_present is null) Install();
        var probe = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _probe = probe;
        return probe.Task;
    }

    private static string Probed(nint chain, SwapChainDesc d)
    {
        Marshal.AddRef(chain);
        using var c = new Vortice.DXGI.IDXGISwapChain(chain);
        using var buffer = c.GetBuffer<Vortice.Direct3D11.ID3D11Texture2D>(0);
        using var device = buffer.Device;
        using var context = device.ImmediateContext;
        using var row = device.CreateTexture2D(new Vortice.Direct3D11.Texture2DDescription(buffer.Description.Format, d.Width, 1, 1, 1, Vortice.Direct3D11.BindFlags.None, Vortice.Direct3D11.ResourceUsage.Staging, Vortice.Direct3D11.CpuAccessFlags.Read));
        var y = (int)d.Height / 2;
        context.CopySubresourceRegion(row, 0, 0, 0, 0, buffer, 0, new Vortice.Mathematics.Box(0, y, 0, (int)d.Width, y + 1, 1));
        var map = context.Map(row, 0, Vortice.Direct3D11.MapMode.Read);
        try
        {
            return $"format {d.Format}, {d.Width}x{d.Height}: " + string.Join(' ', Enumerable.Range(0, 16).Select(i =>
            {
                var p = ((uint*)map.DataPointer)[(int)((i + 0.5) * d.Width / 16)];
                return d.Format == 24 ? $"{p & 1023},{p >> 10 & 1023},{p >> 20 & 1023}" : $"{p & 255},{p >> 8 & 255},{p >> 16 & 255}";
            }));
        }
        finally { context.Unmap(row, 0); }
    }
#endif

    /// <param name="wanted">Null only makes a film without HDR brighter.</param>
    private void Draw(nint chain, SwapChainDesc d, Wanted? wanted)
    {
        nint device = 0, buffer = 0, target = 0, before = 0;
        Guid device1 = Device1, texture2D = Texture2D;
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)(*(nint**)chain)[7])(chain, &device1, &device));
        try
        {
            if (device != _device) { Drop(); Prepare(device, chain); }
            Check(((delegate* unmanaged[Stdcall]<nint, uint, Guid*, nint*, int>)(*(nint**)chain)[9])(chain, 0, &texture2D, &buffer));
            if (_copy == 0 || _made.Width != d.Width || _made.Height != d.Height || _made.Format != d.Format) Copy(d);
            if (wanted is not null && _passOf != wanted.Filter)
            {
                _pass?.Dispose();
                (_pass, _passOf) = (null, null);
                _pass = wanted.Filter.Create(_device);
                _passOf = wanted.Filter;
            }
            Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>)(*(nint**)_device)[9])(_device, buffer, 0, &target));
            // VLC finds everything it had set on the context as it left it.
            ((delegate* unmanaged[Stdcall]<nint, nint, nint*, void>)(*(nint**)_context)[131])(_context, _state, &before);
            try
            {
                ((delegate* unmanaged[Stdcall]<nint, nint, nint, void>)(*(nint**)_context)[47])(_context, _copy, buffer);
                if (wanted is null)
                {
                    (_plain ??= new(_device)).Brighten(_context, _view, target, (int)d.Width, (int)d.Height, _white);
                    return;
                }
                var (lit, hdr) = (Lit && d.Format == 24, HdrFilm && _hdrScreen && d.Format == 24); // R10G10B10A2, which VLC takes for PQ.
                // Filters treat a film with HDR in another way. So one without gets its own colours back first, and goes to the screen as HDR afterwards.
                var plain = lit ? (_plain ??= new(_device)).Make(_context, _view, (int)d.Width, (int)d.Height) : _view;
                var frame = new FilterFrame
                {
                    // VLC's own window is as large as the picture, without the black bars beside it.
                    Context = _context, Source = plain, SourceWidth = (int)d.Width, SourceHeight = (int)d.Height, SourceW = d.Width, SourceH = d.Height,
                    Target = target, TargetWidth = (int)d.Width, TargetHeight = (int)d.Height, W = d.Width, H = d.Height,
                    From = hdr ? FrameColour.Pq : FrameColour.Sdr, To = hdr || lit ? FrameColour.Pq : FrameColour.Sdr, WhiteNits = lit ? _white : 203, PeakNits = _peak, Time = _clock.Elapsed.TotalSeconds, Number = Drawn,
                    MadeWidth = Made.Width, MadeHeight = Made.Height,
                };
                _pass!.Draw(frame, wanted.Values);
                Drawn++;
            }
            finally
            {
                ((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)(*(nint**)_context)[33])(_context, 0, null, 0); // Nothing may hold on to the buffer, or VLC could not resize it.
                nint own = 0;
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, void>)(*(nint**)_context)[131])(_context, before, &own);
                Release(own);
            }
        }
        finally
        {
            Release(before);
            Release(target);
            Release(buffer);
            Release(device);
        }
    }

    private void Prepare(nint device, nint chain)
    {
        Marshal.AddRef(device);
        _device = device;
        nint context = 0, state = 0;
        var deviceId = DeviceId;
        ((delegate* unmanaged[Stdcall]<nint, nint*, void>)(*(nint**)device)[43])(device, &context);
        _context = context;
        var level = ((delegate* unmanaged[Stdcall]<nint, uint>)(*(nint**)device)[37])(device);
        if (level < 0xb000) throw new NotSupportedException("The graphics card is too old for filters.");
        // A device made for one thread needs a state for one thread.
        var single = ((delegate* unmanaged[Stdcall]<nint, uint>)(*(nint**)device)[38])(device) & 1;
        Check(((delegate* unmanaged[Stdcall]<nint, uint, uint*, uint, uint, Guid*, uint*, nint*, int>)(*(nint**)device)[47])(device, single, &level, 1, 7, &deviceId, null, &state));
        _state = state;
        (_peak, _hdrScreen) = Screen(chain);
    }

    private void Copy(SwapChainDesc d)
    {
        Release(ref _view);
        Release(ref _copy);
        var t = new TextureDesc { Width = d.Width, Height = d.Height, Mips = 1, Layers = 1, Format = d.Format, Samples = 1, Bind = 8 };
        nint copy = 0, view = 0;
        Check(((delegate* unmanaged[Stdcall]<nint, TextureDesc*, nint, nint*, int>)(*(nint**)_device)[5])(_device, &t, 0, &copy));
        _copy = copy;
        Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>)(*(nint**)_device)[7])(_device, copy, 0, &view));
        (_view, _made) = (view, d);
    }

    /// <summary>The most light the screen says it can give, in nits, and whether it is in HDR now.</summary>
    private static (float Nits, bool Hdr) Screen(nint chain)
    {
        nint output = 0, output6 = 0;
        var six = Output6;
        try
        {
            if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)(*(nint**)chain)[15])(chain, &output) < 0) return (600, false);
            if (((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)(*(nint**)output)[0])(output, &six, &output6) < 0) return (600, false);
            var desc = stackalloc byte[160];
            if (((delegate* unmanaged[Stdcall]<nint, byte*, int>)(*(nint**)output6)[27])(output6, desc) < 0) return (600, false);
            return (*(float*)(desc + 140) is var nits and > 100 and <= 10000 ? nits : 600, *(int*)(desc + 100) == 12); // PQ with the colours of BT.2020.
        }
        finally
        {
            Release(output6);
            Release(output);
        }
    }

    private void Drop()
    {
        try { _pass?.Dispose(); }
        catch (Exception e) { PluginManager.Log(_passOf?.Id ?? "filter", $"did not end well: {e.Message}"); }
        (_pass, _passOf) = (null, null);
        _plain?.Dispose();
        _plain = null;
        Release(ref _view);
        Release(ref _copy);
        Release(ref _state);
        Release(ref _context);
        Release(ref _device);
    }

    // ---- Direct3D, as far as it is needed here ----

    // A function of a COM object is called by its place in the object's table, such as (*(nint**)chain)[8] for Present.

    private static void Check(int result) { if (result < 0) Marshal.ThrowExceptionForHR(result); }
    private static void Release(nint o) { if (o != 0) Marshal.Release(o); }
    private static void Release(ref nint o) { Release(o); o = 0; }

    private static readonly Guid Device1 = new("a04bfb29-08ef-43d6-a49c-a9bdbdcbe686"), DeviceId = new("db6f6ddb-ac77-4e88-8253-819df9bbf140"),
        Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c"), Output6 = new("068346e8-aaec-4b84-add7-137f513f77a1");

    [StructLayout(LayoutKind.Sequential)]
    private struct SwapChainDesc
    {
        public uint Width, Height, RefreshA, RefreshB, Format, Order, Scaling, Samples, Quality, Usage, Buffers;
        public nint Window;
        public int Windowed;
        public uint Effect, Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TextureDesc { public uint Width, Height, Mips, Layers, Format, Samples, Quality, Usage, Bind, Cpu, Misc; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Mapped { public nint Data; public uint RowPitch, DepthPitch; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Box { public uint Left, Top, Front, Right, Bottom, Back; }

#if DEBUG
    private static readonly int Driver = Environment.GetEnvironmentVariable("VIBECAST_SOFTWARE") == "1" ? 5 : 1; // For a test that has to leave the graphics card alone.
#else
    private const int Driver = 1;
#endif
    [DllImport("d3d11")] private static extern int D3D11CreateDeviceAndSwapChain(nint adapter, int driver, nint software, uint flags, uint* levels, uint count, uint sdk, SwapChainDesc* desc, nint* chain, nint* device, uint* level, nint* context);
    [DllImport("kernel32", SetLastError = true)] private static extern bool VirtualProtect(void* at, nuint size, uint protect, out uint was);
    [DllImport("user32")] private static extern bool IsChild(nint parent, nint child);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32")] private static extern bool DestroyWindow(nint hwnd);
}
