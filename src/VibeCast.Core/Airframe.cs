namespace VibeCast.Core;

/// <summary>How the front of an aircraft is shaped, and with it where its pilots look out.</summary>
public enum NoseShape { Boeing, Airbus, Smooth, Wide, Droop, Jumbo, Double, Slim, Blunt, Turbo, Heavy, Douglas, Cub, Low, King, Bubble, Sail, Fighter }
/// <summary>How a wing ends.</summary>
public enum WingEnd { Plain, Blended, Sharklet, Canted, Raked, Fence, Split, Sickle }
public enum Power { Fans, TailFans, Props, Nose, Rotor, Jet, None }
/// <summary>What it is like to sit in front.</summary>
public enum Deck { Boeing, Airbus, Modern, Classic, Business, Light, Helicopter, Glider }

/// <summary>
/// The measures of a type of aircraft, in metres. What nobody publishes is measured from drawings and photos, so these are close but not exact.
/// Distances "from the nose" go backwards along the hull.
/// </summary>
public sealed record Airframe
{
    /// <summary>The first of the short names that have this shape.</summary>
    public required string Id { get; init; }
    /// <summary>Its place in <see cref="Every"/>, by which the graphics card knows it.</summary>
    public int Number { get; init; }
    public required PlaneForm Form { get; init; }
    public NoseShape Nose { get; init; }
    public Deck Deck { get; init; }

    public double Length { get; init; }
    /// <summary>From the nose to whatever reaches furthest back, which is what is published. Length is that of the hull alone once a type is made.</summary>
    public double Overall { get; private init; }
    public double Wide { get; init; }
    public double High { get; init; }
    /// <summary>How long the parts are in which the hull becomes thinner.</summary>
    public double NoseLong { get; init; }
    public double TailLong { get; init; }
    /// <summary>How high the end of the hull lies, where 1 is as high as its back.</summary>
    public double TailTip { get; init; } = 0.42;
    /// <summary>A second row of windows: up to where it goes, from the nose. 0 has none.</summary>
    public double Upper { get; init; }

    /// <summary>Its own lines, for types that were measured. The others take those of their <see cref="Nose"/>.</summary>
    public HullLines? Lines { get; init; }

    public double Span { get; init; }
    public double WingAt { get; init; }
    /// <summary>How deep the wing is at the hull, at its bend and at its end.</summary>
    public double Root { get; init; }
    public double Mid { get; init; }
    public double Tip { get; init; }
    /// <summary>Where that bend is, as a share of the way out.</summary>
    public double Bend { get; init; } = 0.35;
    /// <summary>In degrees, at the front edge.</summary>
    public double Sweep { get; init; }
    /// <summary>How much further ahead the front edge is at the hull than it would be if it went on straight. It bends at <see cref="Bend"/>. Below 0 it is not measured.</summary>
    public double Glove { get; init; } = -1;
    public double Rise { get; init; } = 5.5;
    /// <summary>How high it sits: -1 is the belly and 1 the back.</summary>
    public double WingY { get; init; } = -0.62;
    public WingEnd End { get; init; }
    public double EndHigh { get; init; } = 2.4;
    public bool Strut { get; init; }

    public double FinHigh { get; init; }
    public double FinRoot { get; init; }
    public double FinTip { get; init; }
    public double FinSweep { get; init; } = 40;
    /// <summary>How far before the end of the hull its back edge stands.</summary>
    public double FinBack { get; init; }
    /// <summary>The ridge that runs along the back to the fin: how far before it, and how high it is where they meet. 0 is not measured.</summary>
    public double Ridge { get; init; }
    public double RidgeHigh { get; init; }
    /// <summary>How hollow its line is. 1 is straight.</summary>
    public double RidgeBow { get; init; } = 1;
    public double StabSpan { get; init; }
    public double StabRoot { get; init; }
    public double StabTip { get; init; }
    public double StabSweep { get; init; } = 34;
    /// <summary>0 at the hull, and 1 at the top of the fin.</summary>
    public double StabUp { get; init; }
    /// <summary>Where its front edge would meet the middle, before the end of the hull, how high that is, and how it rises in degrees. 0 is not measured.</summary>
    public double StabAt { get; init; }
    public double StabY { get; init; }
    public double StabRise { get; init; }

    public Power Power { get; init; }
    public int Engines { get; init; } = 2;
    /// <summary>How far out they are, those further out, how thick and how long.</summary>
    public double EngineAt { get; init; }
    public double EngineAt2 { get; init; }
    public double EngineWide { get; init; }
    public double EngineLong { get; init; }
    /// <summary>How much of it is before the wing. For those at the tail: how far from the nose they begin.</summary>
    public double EngineAhead { get; init; } = 0.72;
    /// <summary>All of its air leaves through one end, and no inner part looks out.</summary>
    public bool Mixed { get; init; }
    /// <summary>The end of it is cut in waves, to be quieter.</summary>
    public bool Waves { get; init; }
    /// <summary>Flat below, as it hangs low over the ground.</summary>
    public bool Flat { get; init; }
    public int Blades { get; init; }
    public double PropWide { get; init; }
    /// <summary>How high the engines at the tail are. 0 is not measured.</summary>
    public double EngineY { get; init; }
    /// <summary>The body around an engine with a propeller, as rows of how far behind the front edge of the wing, how high, how low and half how wide. Then how high its propeller turns.</summary>
    public string Nacelle { get; init; } = "";
    public double Hub { get; init; }
    /// <summary>A body below the hull that has the wheels in it, given like <see cref="Nacelle"/>.</summary>
    public string Belly { get; init; } = "";

    /// <summary>From one window to the next, how large they are, and how high they lie over the middle.</summary>
    public double Pitch { get; init; } = 0.53;
    public double PaneWide { get; init; } = 0.25;
    public double PaneHigh { get; init; } = 0.36;
    public double PaneY { get; init; } = 0.42;
    /// <summary>The first and the last window, from the nose.</summary>
    public double PaneFrom { get; init; }
    public double PaneTo { get; init; }
    /// <summary>From the nose to the middle of each door, with those over the wings as negative numbers, for they are smaller.</summary>
    public double[] Doors { get; init; } = [];
    /// <summary>The measures of a helicopter, which has its own.</summary>
    public Copter? Own { get; init; }
    /// <summary>Wheels that hang out for good.</summary>
    public bool Wheels { get; init; }

    // ---- Which type has which ----

    private static readonly List<Airframe> Made = [];
    private static readonly Dictionary<string, Airframe> Types = All();
    /// <summary>All there are, each once.</summary>
    public static IReadOnlyList<Airframe> Every => Made;
    private static readonly Dictionary<PlaneForm, string> Usual = new()
    {
        [PlaneForm.Narrow] = "A320", [PlaneForm.Wide] = "B772", [PlaneForm.Jumbo] = "B744", [PlaneForm.A380] = "A388", [PlaneForm.FourEngines] = "A343", [PlaneForm.Regional] = "CRJ9", [PlaneForm.Turboprop] = "AT76",
        [PlaneForm.Business] = "C56X", [PlaneForm.Airlifter] = "C17", [PlaneForm.Hercules] = "C130", [PlaneForm.Small] = "C172", [PlaneForm.LowWing] = "P28A", [PlaneForm.Helicopter] = "EC35", [PlaneForm.Glider] = "GLID",
    };

    public static IEnumerable<string> Codes => Types.Keys;

    public static Airframe? Known(string? type) => type is null ? null : Types.GetValueOrDefault(type);

    /// <summary>The one of this type, or the usual one of its form when nobody has measured it. Then Known is false.</summary>
    /// <param name="airline">Three letters. Some have other ends on the wings of the same type.</param>
    public static (Airframe Frame, bool Known) Of(string? type, PlaneForm form, string? airline = null)
    {
        if (type is null || !Types.TryGetValue(type, out var a) || a.Form != form) return (Types[Usual[form]], false);
        // The winglets with a second one that points down, which these have on most of theirs.
        if (type is "B738" or "B739" && airline is "UAL" or "ASA" or "GLO" or "AMX" && a.End == WingEnd.Blended) a = Types[type + "+"];
        if (type is "A320" or "A321" && airline is "JBU" or "EZY" or "EJU" or "AXM" or "WZZ" or "AAL" or "FFT" or "NKS" or "VOI" or "VLG" or "IBS" or "FIN" or "THY") a = Types[type + "+"];
        return (a, true);
    }

    /// <summary>Its tailplane is on the fin, and was measured.</summary>
    private bool Raised => StabUp > 0.05 && StabAt > 0;
    /// <summary>A long round body stands where the tailplane and the fin meet.</summary>
    public bool Bullet => Raised && StabUp > 0.9 && Power == Power.Props;

    /// <summary>How far the tail reaches beyond the hull, as <see cref="PlaneMesh"/> builds it.</summary>
    private double Beyond
    {
        get
        {
            if (FinHigh <= 0 || Nose == NoseShape.Bubble) return 0;
            double Tan(double degrees) => Math.Tan(degrees * Math.PI / 180);
            var fin = -FinBack - FinRoot + Tan(FinSweep) * FinHigh;
            if (Raised) return Math.Max(0, Math.Max(fin + FinTip * 0.99, Math.Max(-StabAt + Tan(StabSweep) * StabSpan / 2 + StabTip * 0.92, Bullet ? -StabAt + StabRoot * 1.47 : 0)));
            var stab = StabUp > 0.05 ? -FinBack - FinRoot + Tan(FinSweep) * FinHigh * StabUp + (FinRoot + (FinTip - FinRoot) * StabUp) * (StabUp > 0.8 ? 0.12 : 0.30) : Upper > 0 && StabAt > 0 ? -StabAt : -FinBack - StabRoot * 0.86;
            var spinner = Engines == 1 && Nose == NoseShape.King ? 0.37 : 0; // It is before the hull.
            return spinner + Math.Max(0, Math.Max(fin + FinTip * 0.99, Math.Max(stab + Tan(StabSweep) * StabSpan / 2 + StabTip * 0.92, StabUp > 0.8 ? stab + StabRoot * 1.2 : 0)));
        }
    }

    private static Dictionary<string, Airframe> All()
    {
        var all = new Dictionary<string, Airframe>();
        void Add(string codes, Airframe a)
        {
            var names = codes.Split(',');
            Made.Add(a = a with { Id = names[0], Number = Made.Count });
            foreach (var c in names) all.Add(c, a);
        }

        // ---- Boeing ----
        var b737 = new Airframe
        {
            Id = "", Form = PlaneForm.Narrow, Nose = NoseShape.Boeing, Deck = Deck.Boeing, Length = 39.5, Wide = 3.76, High = 4.01, NoseLong = 9, TailLong = 12, TailTip = 0.55,
            Lines = new("0 -.40,.05 -.29,.12 -.23,.25 -.14,.5 .03,1 .29,1.4 .45,1.52 .51,2.0 1.0,2.5 1.28,3 1.48,4 1.70,5 1.83,6 1.91,7.5 1.98,9 2.0", "0 -.40,.05 -.55,.12 -.66,.3 -.81,.5 -.93,1 -1.2,1.5 -1.43,2 -1.6,2.5 -1.73,3 -1.82,4 -1.94,5.5 -2.0,9 -2.0",
                "0 0,.05 .17,.3 .42,.5 .55,1 .77,1.5 .93,2 1.08,3 1.32,4 1.52,5 1.67,6 1.78,7 1.85,9 1.88", "0 1.33,.4 1.58,1 1.76,2 1.88,3.5 1.96,6 2.0,12 2.0", "0 .78,.45 .54,1.45 .24,2.4 -.05,3.4 -.4,4.4 -.67,5.4 -.9,6.4 -1.09,7.4 -1.31,8.35 -1.50,9.35 -1.69,10.3 -1.86,12 -2.0", "0 .15,2 .55,3.9 .98,5 1.23,7 1.66,9 1.87,10 1.88",
                2.5, "2 .46 48 .43 60 .79 2 .80,51 .41 76 .28 86 .77 63 .77,81 .31 107 .48 114 .79 90 .77"),
            Span = 35.8, WingAt = 15.5, Root = 7.0, Mid = 4.45, Tip = 1.5, Bend = 0.274, Sweep = 25.4, Glove = 1.1, Rise = 5, WingY = -0.46, End = WingEnd.Blended, EndHigh = 2.3,
            FinHigh = 7.2, FinRoot = 5.7, FinTip = 1.5, FinSweep = 39.6, FinBack = 0.55, Ridge = 2.8, RidgeHigh = 1.5, StabSpan = 14.35, StabRoot = 3.75, StabTip = 1.2, StabSweep = 28, StabAt = 3.7, StabY = 1.15, StabRise = 8,
            EngineAt = 4.83, EngineWide = 2.1, EngineLong = 4.4, EngineAhead = 0.80, Flat = true, PaneFrom = 6.15, PaneTo = 30.8, Doors = [4.72, -17.2, -17.95, 32.3], PaneY = 0.55, PaneHigh = 0.38,
        };
        Add("B738", b737);
        Add("B738+", b737 with { End = WingEnd.Split });
        Add("B737", b737 with { Length = 33.6, WingAt = 12.52, PaneTo = 24.9, Doors = [4.72, -14.0, 26.4] });
        Add("B736", b737 with { Length = 31.2, WingAt = 11.3, PaneTo = 22.5, End = WingEnd.Plain, Span = 34.3, Doors = [4.72, -12.9, 24.0] });
        Add("B739", b737 with { Length = 42.1, WingAt = 17.0, PaneTo = 33.4, Doors = [4.72, -18.6, -19.4, 28.9, 34.9] });
        Add("B739+", b737 with { Length = 42.1, WingAt = 17.0, PaneTo = 33.4, Doors = [4.72, -18.6, -19.4, 28.9, 34.9], End = WingEnd.Split });
        var max = b737 with { End = WingEnd.Split, EngineWide = 2.42, EngineLong = 5.3, EngineAhead = 0.70, Waves = true, Flat = false, TailTip = 0.5 };
        Add("B38M,P8", max);
        Add("B37M", max with { Length = 35.6, WingAt = 13.9, PaneTo = 26.9, Doors = [4.72, -15.4, 28.4] });
        Add("B39M", max with { Length = 42.2, WingAt = 17.0, PaneTo = 33.4, Doors = [4.72, -18.6, -19.4, 28.9, 34.9] });
        Add("B3XM", max with { Length = 43.8, WingAt = 17.8, PaneTo = 35.1, Doors = [4.72, -19.5, -20.3, 30.2, 36.6] });
        var classic = b737 with { Length = 33.4, Span = 28.9, WingAt = 12.7, Root = 6.9, Mid = 4.1, Tip = 1.5, Bend = 0.31, End = WingEnd.Plain, FinHigh = 5.9, FinRoot = 5.3, FinSweep = 40.4, FinBack = 0.35, StabSpan = 12.7, EngineWide = 2.0, EngineAhead = 0.84, PaneTo = 25.0, Doors = [4.72, -14.9, 26.7], Deck = Deck.Classic };
        Add("B733,E737", classic); Add("B734", classic with { Length = 36.4, WingAt = 14.3, PaneTo = 28.3, Doors = [4.72, -15.4, -16.3, 29.9] }); Add("B735", classic with { Length = 31.0, WingAt = 11.6, PaneTo = 22.8, Doors = [4.72, -12.8, 24.4] });
        Add("B732", classic with { Length = 30.5, Span = 28.4, WingAt = 11.3, PaneTo = 22.3, Doors = [4.72, -12.8, 23.8], EngineWide = 1.25, EngineLong = 6.6, EngineAhead = 0.42, Mixed = true, Flat = false });
        var b757 = new Airframe
        {
            Id = "", Form = PlaneForm.Narrow, Nose = NoseShape.Droop, Deck = Deck.Classic, Length = 47.2, Wide = 3.76, High = 4.0, NoseLong = 9, TailLong = 15.5, TailTip = 0.35, Span = 41.1, WingAt = 18.5, Root = 8.35, Mid = 5.3, Tip = 1.75, Bend = 0.375, Sweep = 27.3, Rise = 5,
            Lines = new("0 -.8,.06 -.62,.15 -.48,.3 -.34,.6 -.12,1.03 .2,1.47 .67,1.84 .96,2.35 1.3,3.1 1.58,4.1 1.8,5.15 1.93,6.5 2.0", "0 -.8,.06 -1.0,.15 -1.12,.3 -1.24,.6 -1.38,1 -1.48,1.5 -1.56,2.5 -1.68,4 -1.8,6 -1.92,9 -2.0",
                "0 0,.05 .2,.12 .33,.3 .5,.6 .7,1 .9,1.5 1.1,2 1.25,3 1.52,4 1.71,5 1.82,6 1.87,7 1.88", "0 .55,1 .75,2.6 1.18,6 1.6,8.9 1.82,10.8 1.95,14 2.0", "0 -.08,.7 -.26,2.6 -.68,4.8 -1.05,6.8 -1.4,8.9 -1.75,12.4 -1.96,15.5 -2.0", "0 .12,2.6 .5,5 .9,7.5 1.3,10 1.62,12.5 1.82,15.5 1.88",
                2.6, "2 0.27 38 0.2 23 0.82 2 0.7,40 0.2 54 0.15 54 0.82 27 0.82,56 0.15 79 0.25 76 0.82 57 0.84"),
            End = WingEnd.Blended, EndHigh = 2.5, FinHigh = 8.0, FinRoot = 6.95, FinTip = 2.3, FinSweep = 45, FinBack = 2.6, StabSpan = 15.2, StabRoot = 5.0, StabTip = 1.65, StabSweep = 33.5, EngineAt = 6.45, EngineWide = 2.5, EngineLong = 5.8, EngineAhead = 0.72,
            PaneFrom = 4.8, PaneTo = 36.0, Doors = [3.75, 12.2, 28.4, 37.5], PaneY = 0.6, Mixed = true, Glove = 0.6, Ridge = 1.2, RidgeHigh = 0.9, StabAt = 7.1, StabY = 0.6, StabRise = 7,
        };
        Add("B752", b757); Add("B753", b757 with { Length = 54.4, WingAt = 22.6, PaneTo = 43.1, Doors = [3.75, 12.2, -24.6, -25.6, 44.6] });
        var b767 = new Airframe
        {
            Id = "", Form = PlaneForm.Wide, Nose = NoseShape.Wide, Deck = Deck.Classic, Length = 54.9, Wide = 5.03, High = 5.41, NoseLong = 13, TailLong = 19.5, TailTip = 0.45, Span = 50.9, WingAt = 19.5, Root = 10.0, Mid = 6.9, Tip = 2.4, Bend = 0.315, Sweep = 33.4, Rise = 6,
            Lines = new("0 -.2,.05 .0,.12 .14,.3 .37,.63 .66,1.07 .88,1.37 1.07,1.8 1.44,2.25 1.76,2.84 2.06,3.4 2.28,4 2.45,5 2.6,6 2.67,8 2.705", "0 -.2,.05 -.36,.12 -.45,.3 -.6,.63 -.84,1.2 -1.18,1.96 -1.5,2.7 -1.75,3.4 -1.96,4.9 -2.2,7 -2.42,10 -2.6,13 -2.705",
                "0 0,.05 .25,.12 .4,.3 .65,.63 .95,1.1 1.25,1.8 1.6,2.7 1.92,4 2.2,5.5 2.4,7 2.49,8.2 2.515", "0 .75,.4 1.05,1 1.26,4.6 1.9,6.9 2.3,8.8 2.55,10.7 2.65,14 2.705", "0 .15,.5 -.05,1.5 -.37,3.5 -.95,5.7 -1.44,8.2 -1.93,11.5 -2.4,14.4 -2.66,17 -2.705", "0 .2,1.5 .55,4 1.0,7 1.5,10 1.95,13 2.3,16 2.48,19 2.515",
                2.9, "2 1.05 38 1.04 18 1.52 2 1.44,41 1.04 60 1.02 56 1.58 24 1.53,63 1 79 1.1 77 1.58 60 1.59"),
            End = WingEnd.Blended, EndHigh = 3.4, FinHigh = 8.9, FinRoot = 7.3, FinTip = 2.25, FinSweep = 45.5, FinBack = 2.9, StabSpan = 18.6, StabRoot = 5.95, StabTip = 1.75, StabSweep = 38, EngineAt = 7.9, EngineWide = 2.75, EngineLong = 6.8, EngineAhead = 0.7,
            PaneFrom = 8.3, PaneTo = 39.7, Doors = [5.05, -19.6, 41.6], PaneY = 0.9, Glove = 0.4, Ridge = 1.0, RidgeHigh = 0.8, StabAt = 8.4, StabY = 0.4, StabRise = 7,
        };
        Add("B763", b767); Add("B762", b767 with { Length = 48.5, Span = 47.6, WingAt = 16.4, PaneTo = 33.3, Doors = [5.05, -17.2, 35.2], End = WingEnd.Plain });
        Add("B764", b767 with { Length = 61.4, Span = 51.9, WingAt = 22.9, PaneTo = 46.1, Doors = [5.05, 18.6, 48.0], End = WingEnd.Raked });
        var b777 = new Airframe
        {
            Id = "", Form = PlaneForm.Wide, Nose = NoseShape.Wide, Deck = Deck.Boeing, Length = 63.7, Wide = 6.2, High = 6.2, NoseLong = 11.5, TailLong = 21, TailTip = 0.42, Span = 60.9, WingAt = 22.3, Root = 13.1, Mid = 8.1, Tip = 2.2, Bend = 0.351, Sweep = 33.2, Rise = 6.5,
            Lines = new("0 -.60,.1 -.27,.3 -.02,.5 .14,.8 .34,1.2 .62,1.6 .98,2 1.27,2.6 1.6,3 1.8,4 2.14,5 2.43,6 2.65,7 2.82,8 2.95,9 3.05,10 3.1", "0 -.60,.1 -.93,.3 -1.1,.8 -1.4,1.5 -1.74,2 -1.96,3 -2.32,4 -2.59,5 -2.77,6 -2.9,8 -3.05,10 -3.1",
                "0 0,.1 .4,.3 .7,.5 .88,.9 1.12,1.5 1.38,2.65 1.78,4.2 2.24,6.2 2.67,8.9 2.96,11.5 3.1", "0 1.7,.7 1.85,2.7 2.15,4.7 2.36,6.7 2.56,8.7 2.8,10.7 3.0,12.7 3.08,18 3.1", "0 .75,2.7 .12,4.7 -.38,6.7 -.84,8.7 -1.3,10.7 -1.78,12.7 -2.24,14.7 -2.68,16.2 -2.95,18.7 -3.1,21 -3.1", "0 .13,4.9 1.08,8.5 2.0,11.5 2.65,13.8 3.0,16 3.09,18 3.1",
                3.0, "2 0.54 47 0.5 43 1.08 2 1.05,52 0.48 70 0.42 71 1.1 47 1.08,73 0.42 90 0.48 91 1.06 76 1.1"),
            End = WingEnd.Plain, FinHigh = 10.1, FinRoot = 8.65, FinTip = 2.45, FinSweep = 45, FinBack = 3.9, StabSpan = 21.5, StabRoot = 7.0, StabTip = 2.4, StabSweep = 38.9, EngineAt = 9.61, EngineWide = 3.8, EngineLong = 8.0, EngineAhead = 0.81,
            PaneFrom = 7.7, PaneTo = 47.2, Doors = [6.45, 16.8, 36.2, 49.4], PaneY = 0.65, PaneWide = 0.27, PaneHigh = 0.40, Glove = 0.6, Ridge = 0.9, RidgeHigh = 1.1, StabAt = 10.1, StabY = 0.95, StabRise = 5.5,
        };
        Add("B772", b777); Add("B77L", b777 with { Span = 64.8, End = WingEnd.Raked, EngineWide = 4.0, EngineLong = 8.5 });
        Add("B773", b777 with { Length = 73.9, WingAt = 27.63, PaneTo = 57.3, Doors = [6.45, 16.8, 32.2, 46.3, 59.5] });
        Add("B77W", b777 with { Length = 73.9, Span = 64.8, WingAt = 27.63, PaneTo = 57.3, Doors = [6.45, 16.8, 32.2, 46.3, 59.5], End = WingEnd.Raked, EngineWide = 4.0, EngineLong = 8.5 });
        Add("B779", b777 with { Length = 76.7, Span = 71.8, WingAt = 29.0, PaneTo = 60.0, Doors = [6.45, 18.5, 48.4, 62.3], End = WingEnd.Raked, EngineWide = 4.3, EngineLong = 8.8, Waves = true, Deck = Deck.Modern });
        Add("B778", b777 with { Length = 70.9, Span = 71.8, WingAt = 26.0, PaneTo = 54.3, Doors = [6.45, 17.6, 42.8, 56.5], End = WingEnd.Raked, EngineWide = 4.3, EngineLong = 8.8, Waves = true, Deck = Deck.Modern });
        var b787 = new Airframe
        {
            Id = "", Form = PlaneForm.Wide, Nose = NoseShape.Smooth, Deck = Deck.Modern, Length = 62.8, Wide = 5.77, High = 5.97, NoseLong = 9.5, TailLong = 20, TailTip = 0.40, Span = 60.1, WingAt = 21.95, Root = 12.5, Mid = 6.67, Tip = 2.1, Bend = 0.37, Sweep = 35.2, Rise = 7.5,
            Lines = new("0 -1.16,.06 -.85,.18 -.6,.45 -.28,.9 .1,1.5 .56,2 .97,2.45 1.32,3 1.68,3.4 1.9,4 2.18,4.6 2.43,5.3 2.65,6.1 2.82,7.6 2.95,9.5 2.98", "0 -1.16,.06 -1.42,.18 -1.6,.45 -1.85,.9 -2.05,1.5 -2.24,2.2 -2.38,4 -2.67,6.4 -2.87,9.4 -2.98",
                "0 0,.06 .3,.18 .52,.4 .72,.72 .92,1.6 1.41,3.1 2.0,4 2.28,5.2 2.55,7 2.78,8.8 2.88", "0 1.05,1.3 1.35,2.75 1.62,4.6 1.93,6.6 2.22,8.4 2.47,10.2 2.69,12 2.85,13.8 2.94,17 2.98", "0 .63,1.85 .1,4.2 -.53,6.6 -1.15,9 -1.72,11.4 -2.22,13.8 -2.61,16.8 -2.9,20 -2.98", "0 .24,2.75 .93,5.2 1.5,7.8 2.08,10.2 2.5,12 2.74,13.8 2.86,16 2.885",
                3.2, "2 0.58 53 0.65 49 1.27 2 0.95,58 0.6 93 0.55 98 1.2 63 1.24"),
            End = WingEnd.Raked, FinHigh = 9.5, FinRoot = 7.9, FinTip = 2.25, FinSweep = 44, FinBack = 3.3, StabSpan = 19.8, StabRoot = 6.4, StabTip = 1.4, StabSweep = 41, EngineAt = 9.9, EngineWide = 3.75, EngineLong = 8.2, EngineAhead = 0.85, Waves = true,
            Pitch = 0.61, PaneWide = 0.28, PaneHigh = 0.47, PaneY = 0.82, PaneFrom = 7.8, PaneTo = 48.3, Doors = [5.9, 18.05, 38.0, 50.1], Glove = 0, Ridge = 1.0, RidgeHigh = 1.85, StabAt = 9.0, StabY = 0.5, StabRise = 8.7,
        };
        Add("B789", b787); Add("B788", b787 with { Length = 56.7, WingAt = 18.9, PaneTo = 42.2, Doors = [5.9, 15.0, 32.4, 44.0] }); Add("B78X", b787 with { Length = 68.3, WingAt = 25.0, PaneTo = 53.8, Doors = [5.9, 18.05, 42.0, 55.6] });
        // The back of the upper deck is the only line in which they differ.
        static HullLines Humped(string back) => new("0 .2,.1 .5,.3 .75,.6 1.0,1 1.25,2 1.75,3 2.25,4 2.78,4.5 3.02,5 3.32,5.5 3.65,6 3.95,6.5 4.15,7 4.28,8 4.4,9.5 4.46,12 4.5," + back,
            "0 .2,.1 -.15,.3 -.4,1 -.9,2 -1.45,3 -1.87,4 -2.2,5 -2.45,6 -2.65,7 -2.8,8 -2.93,10 -3.12,12 -3.25,15 -3.36,18 -3.4", "0 0,.05 .3,.3 .75,1 1.3,2 1.85,3.5 2.35,5 2.7,7 3.0,9 3.17,12 3.25",
            "0 2.3,.25 2.65,1 2.9,3 3.08,6 3.2,10 3.3,14 3.37,18 3.4,19 6", "0 1.7,.2 1.4,.7 1.05,2 .75,4 .3,6 -.2,8.6 -.75,11.6 -1.48,14.6 -2.15,17.6 -2.75,20.6 -3.18,24 -3.4", "0 .3,1 .6,3 .95,6 1.5,10 2.15,14 2.65,18 3.0,22 3.2,25 3.25",
            6.4, "1.5 3.2 39 3.2 38 3.72 1.5 3.78,43 3.2 72 3.2 71 3.68 42 3.71,77 3.21 98 3.26 96 3.64 76 3.67");
        var jumbo = new Airframe
        {
            Id = "", Form = PlaneForm.Jumbo, Nose = NoseShape.Jumbo, Deck = Deck.Classic, Length = 70.7, Wide = 6.5, High = 6.8, NoseLong = 12, TailLong = 24, TailTip = 0.45, Upper = 24.5, Lines = Humped("22 4.5,24 4.4,26 4.2,28 3.9,30 3.6,32 3.44,34 3.4"),
            Span = 64.4, WingAt = 19.8, Root = 16.6, Mid = 9.8, Tip = 4.0, Bend = 0.40, Sweep = 41, Rise = 7,
            End = WingEnd.Canted, EndHigh = 1.9, FinHigh = 9.8, FinRoot = 11.8, FinTip = 3.9, FinSweep = 49, FinBack = 1.3, Ridge = 2.2, RidgeHigh = 1.2, StabSpan = 22.2, StabRoot = 9.0, StabTip = 2.5, StabSweep = 42, StabAt = 10.1, StabY = 1.65, StabRise = 7, Engines = 4, EngineAt = 11.7, EngineAt2 = 20.8, EngineWide = 2.75, EngineLong = 5.6, EngineAhead = 0.95,
            PaneFrom = 1.2, PaneTo = 53.7, Doors = [9.1, 18.2, 29.6, 40.6, 54.9], PaneY = 0.95,
        };
        Add("B744,B743,BLCF", jumbo with { });
        var early = jumbo with { Upper = 15.5, Lines = Humped("13 4.48,15 4.3,17 3.95,19 3.62,21 3.44,23 3.4"), End = WingEnd.Plain, Span = 59.6 };
        Add("B742,B741", early); Add("B74S", early with { Length = 56.3, WingAt = 14, TailLong = 21, PaneTo = 39.5, Doors = [9.1, 16.5, 28.4, 40.6], FinHigh = 11.0 });
        Add("B748", jumbo with { Length = 76.3, Upper = 29.5, Lines = Humped("26 4.5,28 4.4,30 4.2,32 3.9,34 3.6,36 3.44,38 3.4"), Span = 68.4, WingAt = 23.9, End = WingEnd.Raked, EngineWide = 3.2, EngineLong = 5.9, Waves = true, PaneTo = 59.3, Doors = [9.1, 22.3, 33.7, 44.7, 60.5] });
        Add("B712", new()
        {
            Id = "", Form = PlaneForm.Regional, Nose = NoseShape.Douglas, Deck = Deck.Classic, Length = 37.8, Wide = 3.34, High = 3.6, NoseLong = 5.4, TailLong = 10.5, TailTip = 0.35, Span = 28.4, WingAt = 14.2, Root = 6.0, Mid = 4.0, Tip = 1.2, Bend = 0.36, Sweep = 27, Rise = 3, End = WingEnd.Plain,
            FinHigh = 5.1, FinRoot = 5.6, FinTip = 4.2, FinSweep = 45, FinBack = 0.6, StabSpan = 11.2, StabRoot = 3.6, StabTip = 1.3, StabSweep = 32, StabUp = 1, Power = Power.TailFans, EngineWide = 1.95, EngineLong = 6.0, EngineAhead = 25.4,
            PaneFrom = 6.2, PaneTo = 28, Doors = [4.6, -17.5, -18.6], PaneY = 0.42, Mixed = true,
        });
        var md80 = all["B712"] with { Form = PlaneForm.Regional, Length = 45.1, Span = 32.9, WingAt = 19.2, Root = 7.2, Mid = 4.4, Tip = 1.4, StabSpan = 12.2, EngineWide = 1.6, EngineLong = 6.3, EngineAhead = 32.3, PaneTo = 34.6, Doors = [4.6, -23.2, -24.3, 32.4] };
        Add("MD82,MD81,MD83,MD88", md80); Add("MD90", md80 with { Length = 46.5, EngineWide = 1.95, EngineAhead = 33.4, WingAt = 20.4, PaneTo = 36 }); Add("MD87", md80 with { Length = 39.8, WingAt = 16.4, EngineAhead = 27, PaneTo = 29.4, Doors = [4.6, -20.4, 27.4] });
        var dc9 = all["B712"] with { EngineWide = 1.25, EngineLong = 5.6, EngineAhead = 24.6 };
        Add("DC93", dc9 with { Length = 36.4 }); Add("DC91,DC92", dc9 with { Length = 31.8, WingAt = 12, EngineAhead = 20.6, PaneTo = 23.6 }); Add("DC95", dc9 with { Length = 40.7, WingAt = 16.2, EngineAhead = 28.8, PaneTo = 31.6 });
        var trijet = new Airframe
        {
            Id = "", Form = PlaneForm.Wide, Nose = NoseShape.Wide, Deck = Deck.Classic, Length = 58.6, Wide = 6.02, High = 6.02, NoseLong = 9, TailLong = 18, TailTip = 0.40, Span = 51.7, WingAt = 21.4, Root = 11.6, Mid = 7.2, Tip = 2.7, Bend = 0.34, Sweep = 38, Rise = 6.5,
            End = WingEnd.Canted, EndHigh = 2.1, FinHigh = 9.2, FinRoot = 7.4, FinTip = 3.4, FinSweep = 41, FinBack = 2.6, StabSpan = 18.0, StabRoot = 6.4, StabTip = 2.2, StabSweep = 38, Engines = 3, EngineAt = 8.6, EngineWide = 2.75, EngineLong = 5.9, EngineAhead = 0.92,
            PaneFrom = 8.4, PaneTo = 45, Doors = [6.6, 15.6, 32.6, 46.6], PaneY = 0.7,
        };
        Add("MD11", trijet); Add("DC10", trijet with { Length = 52, Span = 50.4, WingAt = 18.6, End = WingEnd.Plain, PaneTo = 39, Doors = [6.6, 14.6, 28.6, 41], StabSpan = 21.7 });
        var quad = new Airframe
        {
            Id = "", Form = PlaneForm.FourEngines, Nose = NoseShape.Boeing, Deck = Deck.Classic, Length = 41.5, Wide = 3.66, High = 4.2, NoseLong = 6, TailLong = 13.5, TailTip = 0.3, Span = 39.9, WingAt = 12.4, Root = 9.4, Mid = 6.1, Tip = 2.7, Bend = 0.35, Sweep = 38, Rise = 7, End = WingEnd.Plain,
            FinHigh = 7.6, FinRoot = 6.5, FinTip = 2.6, FinSweep = 36, FinBack = 0.8, StabSpan = 12.3, StabRoot = 4.1, StabTip = 1.6, StabSweep = 38, Engines = 4, EngineAt = 8.3, EngineAt2 = 14.1, EngineWide = 2.05, EngineLong = 4.2, EngineAhead = 0.98,
        };
        Add("K35R,K35E,R135,K35A", quad); Add("B703,E3TF,E3CF,C135,E6", quad with { Length = 46.6, Span = 44.4, WingAt = 14.8, EngineAt = 9.0, EngineAt2 = 14.9, PaneFrom = 6.6, PaneTo = 36, Doors = [4.8, 37.4], EngineWide = 1.55 }); Add("DC8,DC86,DC87", quad with { Nose = NoseShape.Douglas, Length = 57.1, Span = 45.2, WingAt = 20.4, EngineAt = 8.6, EngineAt2 = 14.4, EngineWide = 2.1 });

        // ---- Airbus ----
        var a320 = new Airframe
        {
            Id = "", Form = PlaneForm.Narrow, Nose = NoseShape.Airbus, Deck = Deck.Airbus, Length = 37.57, Wide = 3.95, High = 4.14, NoseLong = 7.5, TailLong = 14.5, TailTip = 0.48, Span = 34.1, WingAt = 12.7, Root = 6.5, Mid = 3.8, Tip = 1.5, Bend = 0.387, Sweep = 27.6, Glove = 0.3, Rise = 5.2, WingY = -0.55,
            Lines = new("0 -.72,.05 -.5,.12 -.35,.3 -.12,.5 .06,1 .28,1.4 .42,1.52 .52,2 .95,2.5 1.31,3 1.57,3.5 1.74,4 1.86,5 1.98,6 2.03,7.5 2.07", "0 -.72,.05 -.95,.12 -1.08,.3 -1.28,.5 -1.42,1 -1.6,1.5 -1.73,2 -1.83,3 -1.97,4 -2.04,5.5 -2.07",
                "0 0,.05 .2,.12 .31,.3 .47,.5 .6,1 .84,1.5 1.07,2 1.29,3 1.65,4 1.87,5 1.96,6 1.975", "0 1.37,.5 1.45,1 1.53,2 1.69,3 1.80,4.5 1.92,6.5 2.02,9.5 2.07", "0 .72,.5 .59,1.5 .31,2.5 .02,3.5 -.25,4.5 -.51,5.5 -.76,6.5 -.99,7.5 -1.21,8.5 -1.42,9.5 -1.61,10.5 -1.79,11.5 -1.94,13 -2.04,14.5 -2.07", "0 .24,.7 .46,1.6 .72,2.5 .9,4 1.05,5 1.2,6 1.44,8 1.80,10.2 1.96,11 1.975",
                2.5, "2 .46 48 .46 61 .90 2 .92,53 .45 86 .38 86 .90 67 .90,92 .39 108 .41 110 .84 95 .89"),
            End = WingEnd.Fence, EndHigh = 0.85, FinHigh = 6.15, FinRoot = 5.4, FinTip = 1.9, FinSweep = 38, FinBack = 2.0, Ridge = 1.2, RidgeHigh = 1.1, StabSpan = 12.45, StabRoot = 3.65, StabTip = 1.3, StabSweep = 30.5, StabAt = 5.84, StabY = 0.65, StabRise = 6, EngineAt = 5.75, EngineWide = 2.2, EngineLong = 4.85, EngineAhead = 0.69,
            PaneFrom = 6.15, PaneTo = 27.4, Doors = [5.05, -14.25, -15.1, 29.6], PaneY = 0.50, PaneHigh = 0.34,
        };
        Add("A320", a320); Add("A320+", a320 with { End = WingEnd.Sharklet, EndHigh = 2.4, Span = 35.8 });
        Add("A319", a320 with { Length = 33.84, WingAt = 11.5, PaneTo = 23.6, Doors = [5.05, -13.5, 25.8] }); Add("A318", a320 with { Length = 31.44, WingAt = 11.0, PaneTo = 21.4, Doors = [5.05, -12.7, 23.4], FinHigh = 6.8 });
        Add("A321", a320 with { Length = 44.51, WingAt = 16.95, PaneTo = 34.4, Doors = [5.05, 13.7, 24.7, 36.6], EngineWide = 2.3 });
        Add("A321+", a320 with { Length = 44.51, WingAt = 16.95, PaneTo = 34.4, Doors = [5.05, 13.7, 24.7, 36.6], End = WingEnd.Sharklet, EndHigh = 2.4, Span = 35.8 });
        var neo = a320 with { End = WingEnd.Sharklet, EndHigh = 2.4, Span = 35.8, EngineWide = 2.55, EngineLong = 5.1, EngineAhead = 0.73 };
        Add("A20N", neo); Add("A19N", neo with { Length = 33.84, WingAt = 11.5, PaneTo = 23.6, Doors = [5.05, -13.5, 25.8] }); Add("A21N", neo with { Length = 44.51, WingAt = 16.95, PaneTo = 34.4, Doors = [5.05, -18.6, -19.5, 26.6, 36.6] });
        Add("C919", neo with { Lines = null, Length = 38.9, Nose = NoseShape.Smooth, NoseLong = 6.0, TailLong = 13.6, WingAt = 13.4, Span = 35.8, End = WingEnd.Raked, PaneTo = 31, Doors = [5.0, -16.6, 32.6], Waves = true });
        var a220 = new Airframe
        {
            Id = "", Form = PlaneForm.Narrow, Nose = NoseShape.Smooth, Deck = Deck.Modern, Length = 38.7, Wide = 3.5, High = 3.7, NoseLong = 6.0, TailLong = 12.8, TailTip = 0.45, Span = 35.1, WingAt = 13.9, Root = 6.5, Mid = 3.9, Tip = 1.3, Bend = 0.33, Sweep = 27, Rise = 6, End = WingEnd.Sickle, EndHigh = 1.5,
            Lines = new("0 -.72,.049 -.6,.147 -.48,.49 -.12,.98 .17,1.323 .3,1.96 .75,2.646 1.1,3.332 1.4,4.116 1.65,4.998 1.8,6.174 1.85", "0 -.72,.049 -.85,.147 -1,.49 -1.23,.98 -1.42,1.666 -1.58,2.646 -1.73,4.116 -1.82,5.88 -1.85",
                "0 0,.05 .18,.15 .32,.5 .62,1 .9,1.7 1.16,2.7 1.42,4.2 1.65,6 1.75", "0 1.0,.05 1.2,.3 1.33,2.7 1.54,5.5 1.68,8.2 1.79,11 1.85", "0 1.0,.1 .82,1.3 .36,2.7 -.17,5.5 -.85,8.2 -1.4,10.3 -1.76,13 -1.85", "0 .05,.1 .2,1.3 .42,2.7 .72,5.5 1.2,8.2 1.55,11 1.72,13 1.75",
                2.75, "2 .3 45 .33 54 .77 2 .8,50 .29 92 .1 97 .74 62 .77"),
            FinHigh = 5.9, FinRoot = 5.1, FinTip = 1.86, FinSweep = 42.2, FinBack = 2.3, Ridge = 1.1, RidgeHigh = 1.1, StabSpan = 12.2, StabRoot = 3.7, StabTip = 1.3, StabSweep = 32, StabAt = 4.4, StabY = 0.7, StabRise = 6, EngineAt = 5.6, EngineWide = 2.4, EngineLong = 4.2, EngineAhead = 0.86,
            Pitch = 0.54, PaneFrom = 6.45, PaneTo = 28.8, Doors = [5.1, -15.5, 29.5], PaneY = 0.42, PaneWide = 0.28, PaneHigh = 0.42,
        };
        Add("BCS3", a220); Add("BCS1", a220 with { Length = 35, WingAt = 12, PaneTo = 25.1, Doors = [5.1, -13.6, 25.8] });
        var a330 = new Airframe
        {
            Id = "", Form = PlaneForm.Wide, Nose = NoseShape.Airbus, Deck = Deck.Airbus, Length = 63.7, Wide = 5.64, High = 5.64, NoseLong = 8.4, TailLong = 23.8, TailTip = 0.45, Span = 60.3, WingAt = 23.75, Root = 10.6, Mid = 7.0, Tip = 2.6, Bend = 0.29, Sweep = 31.6, Rise = 5.8, End = WingEnd.Canted, EndHigh = 1.6,
            Lines = new("0 -.4,.05 -.2,.12 -.05,.27 .2,.5 .4,.75 .57,1.3 .82,1.6 1.02,1.95 1.33,2.4 1.62,2.8 1.8,3.5 2.07,4.2 2.3,5.9 2.65,8 2.82", "0 -.4,.05 -.6,.12 -.72,.27 -.88,.5 -1.13,.9 -1.42,1.4 -1.7,2 -1.95,3.5 -2.4,5.2 -2.69,7.3 -2.81,8.4 -2.82",
                "0 0,.05 .22,.12 .36,.3 .58,.75 .93,1.4 1.32,2 1.55,2.8 1.82,4.8 2.35,6.9 2.7,8.4 2.82", "0 2.2,.6 2.35,1.8 2.5,3.9 2.66,7.3 2.79,12 2.82,21 2.82", "0 2.0,.5 1.88,1.8 1.62,3.9 1.22,7.3 .14,9 -.45,10.8 -.99,12.5 -1.47,14.2 -1.87,17.6 -2.43,20.4 -2.7,23.8 -2.82", "0 .22,2.5 .56,4.9 .92,7.3 1.28,10.8 1.88,14.2 2.38,17.6 2.7,21 2.82",
                3.2, "2 0.74 52 0.78 57 1.25 2 1.25,60 0.78 87 0.7 87 1.3 71 1.3,90 0.71 110 0.71 109 1.3 90 1.32"),
            FinHigh = 8.65, FinRoot = 7.95, FinTip = 2.74, FinSweep = 43.6, FinBack = 3.4, StabSpan = 19.5, StabRoot = 5.3, StabTip = 2.0, StabSweep = 31.7, EngineAt = 9.2, EngineWide = 3.1, EngineLong = 7.2, EngineAhead = 1.0, Mixed = true,
            PaneFrom = 7.0, PaneTo = 49.8, Doors = [5.76, 17.9, 36.3, 51.0], PaneY = 0.85, Glove = 0, Ridge = 2.3, RidgeHigh = 1.4, StabAt = 7.8, StabY = 1.5, StabRise = 5.5,
        };
        Add("A333", a330); Add("A332,A337,A3ST", a330 with { Length = 58.8, WingAt = 21.1, FinHigh = 9.2, PaneTo = 44.9, Doors = [5.76, 15.2, 31.6, 46.1] });
        var new330 = a330 with { Span = 64, End = WingEnd.Sickle, EndHigh = 1.8, EngineWide = 3.5, EngineLong = 5.9, Mixed = false };
        Add("A339", new330); Add("A338", new330 with { Length = 58.8, WingAt = 21.1, FinHigh = 9.2, PaneTo = 44.9, Doors = [5.76, 15.2, 31.6, 46.1] });
        var a340 = a330 with { Form = PlaneForm.FourEngines, Engines = 4, EngineAt = 9.4, EngineAt2 = 19.3, EngineWide = 2.35, EngineLong = 5.0, EngineAhead = 0.9 };
        Add("A343", a340); Add("A342", a340 with { Length = 59.4, WingAt = 21.6, PaneTo = 45.5, Doors = [5.76, 15.7, 32.2, 46.7] });
        var big340 = a340 with { Length = 75.4, Span = 63.4, WingAt = 28.9, Root = 13.4, Mid = 8, EngineWide = 3.0, EngineLong = 6.1, PaneTo = 61.3, Doors = [5.76, 18.4, -32.6, 46.6, 62.7], Mixed = false };
        Add("A346", big340); Add("A345", big340 with { Length = 67.9, WingAt = 25.0, PaneTo = 53.9, Doors = [5.76, 17, 40.6, 55.2] });
        var a300 = a330 with { Length = 54.1, Span = 44.8, WingAt = 18.9, StabAt = 7.2, EngineAhead = 0.9, Root = 10.4, Mid = 6.4, Tip = 2.6, Sweep = 31, End = WingEnd.Fence, EndHigh = 1.1, FinHigh = 8.6, StabSpan = 16.3, EngineAt = 7.9, EngineWide = 2.75, EngineLong = 6, PaneTo = 41, Doors = [5.76, 14.6, -26, 42.4], Mixed = false, Deck = Deck.Classic };
        Add("A306,A30B", a300); Add("A310", a300 with { Length = 46.7, Span = 43.9, WingAt = 15.3, PaneTo = 33.6, Doors = [5.76, -19.8, 35.0] });
        var a350 = new Airframe
        {
            Id = "", Form = PlaneForm.Wide, Nose = NoseShape.Smooth, Deck = Deck.Modern, Length = 66.8, Wide = 5.96, High = 6.09, NoseLong = 14, TailLong = 21.5, TailTip = 0.42, Span = 64.75, WingAt = 22.6, Root = 13.2, Mid = 7.8, Tip = 2.5, Bend = 0.33, Sweep = 34, Rise = 6, End = WingEnd.Sickle, EndHigh = 2.5,
            Lines = new("0 -.85,.05 -.67,.12 -.52,.3 -.3,.7 .03,1.15 .4,1.77 .97,2.5 1.62,3.2 2.08,4.1 2.42,5.5 2.76,7 2.95,9 3.04", "0 -.85,.05 -1.05,.12 -1.18,.3 -1.38,.7 -1.62,1.15 -1.8,2 -2.05,3.4 -2.35,5 -2.57,7 -2.75,9 -2.88,12 -3.0,14 -3.04",
                "0 0,.05 .24,.12 .4,.3 .64,.72 .98,1.6 1.5,3.1 2.15,4 2.42,5.2 2.66,7 2.87,8.8 2.98", "0 1.5,1.3 1.68,2.75 1.88,4.6 2.12,6.6 2.38,8.4 2.6,10.2 2.79,12 2.93,13.8 3.01,17 3.045", "0 1.0,1.85 .55,4.2 -.1,6.6 -.75,9 -1.38,11.4 -1.95,13.8 -2.42,16.8 -2.82,20 -3.02,21.5 -3.045", "0 .24,2.75 .93,5.2 1.5,7.8 2.12,10.2 2.56,12 2.82,13.8 2.95,16 2.98",
                3.7, "2 0.98 56 0.98 52 1.73 2 1.55,59 0.98 83 0.9 75 1.75 58 1.73,86 0.9 100 0.97 100 1.62 82 1.74"),
            FinHigh = 9.2, FinRoot = 8.4, FinTip = 3.1, FinSweep = 43, FinBack = 2.8, StabSpan = 18.8, StabRoot = 6.4, StabTip = 2.2, StabSweep = 37, EngineAt = 10.5, EngineWide = 3.65, EngineLong = 6.3, EngineAhead = 0.82,
            Pitch = 0.635, PaneWide = 0.27, PaneHigh = 0.41, PaneY = 0.72, PaneFrom = 9, PaneTo = 52, Doors = [7.0, 19.0, 38.6, 53.2], Glove = 0, StabY = 0.9, StabRise = 6, StabAt = 9.2, Ridge = 1.5, RidgeHigh = 1.4,
        };
        Add("A359", a350); Add("A35K", a350 with { Length = 73.8, WingAt = 26.6, PaneTo = 59, Root = 13.8, Doors = [7.0, 21.0, 44.2, 60.2], EngineWide = 3.75 });
        Add("A388", new()
        {
            Id = "", Form = PlaneForm.A380, Nose = NoseShape.Double, Deck = Deck.Airbus, Length = 72.7, Wide = 7.14, High = 8.41, NoseLong = 12.4, TailLong = 26, TailTip = 0.34, Upper = 51.5,
            Lines = new("0 -1.7,.05 -1.35,.2 -1.0,.5 -.6,1 -.15,1.5 .2,2 .43,2.3 .65,2.8 1.15,3.5 1.7,4 2.05,5 2.6,6 3.0,7 3.33,8 3.57,10 3.87,12 4.05,15 4.17,18 4.2", "0 -1.7,.05 -2.0,.2 -2.3,.5 -2.6,1 -2.95,2 -3.4,3 -3.68,4 -3.86,5 -3.98,7 -4.09,10 -4.15,14 -4.2",
                "0 0,.05 .35,.2 .75,.6 1.25,1.3 1.75,2.5 2.35,4 2.85,6 3.2,8.5 3.45,12 3.57", "0 1.95,.2 2.25,1.3 2.32,4.3 2.7,7.3 3.02,10.3 3.36,13.3 3.7,16 3.98,20 4.2", "0 1.1,.3 .75,2.3 .05,5.3 -.8,8.3 -1.5,11.3 -2.1,14.3 -2.7,17.3 -3.3,20.3 -3.83,23 -4.1,26 -4.2", "0 .35,1 .6,4 1.15,8 1.9,12 2.5,16 2.95,20 3.3,24 3.5,27 3.57",
                3.9, "1.5 .42 38 .42 36 1.0 1.5 1.15,42 .42 66 .42 64 .97 40 1.0,69 .44 88 .5 87 .92 67 .96"),
             Span = 79.8, WingAt = 21.8, Root = 19.6, Mid = 11.6, Tip = 3.9, Bend = 0.38, Sweep = 36.5, Rise = 6.5, WingY = -0.70, End = WingEnd.Fence, EndHigh = 1.4,
            FinHigh = 13.8, FinRoot = 12.6, FinTip = 4.6, FinSweep = 43.5, FinBack = 2.4, Ridge = 1.4, RidgeHigh = 1.4, StabSpan = 30.4, StabRoot = 10.4, StabTip = 3.9, StabSweep = 38, StabAt = 12.8, StabY = 0.95, StabRise = 7, Engines = 4, EngineAt = 14.6, EngineAt2 = 25.7, EngineWide = 3.45, EngineLong = 6.3, EngineAhead = 0.90,
            PaneFrom = 7.7, PaneTo = 52.2, Doors = [6.15, 15.5, 30, 44.7, 53.6], PaneY = 0, PaneHigh = 0.36,
        });

        // ---- Regional jets ----
        var ejet = new Airframe
        {
            Id = "", Form = PlaneForm.Regional, Nose = NoseShape.Blunt, Deck = Deck.Business, Length = 31.68, Wide = 3.01, High = 3.35, NoseLong = 6.5, TailLong = 14, TailTip = 0.45, Span = 28.65, WingAt = 11.2, Root = 5.6, Mid = 3.4, Tip = 1.2, Bend = 0.34, Sweep = 26, Glove = 0.4, Rise = 5, End = WingEnd.Blended, EndHigh = 1.7,
            Lines = new("0 -.80,.05 -.62,.12 -.52,.3 -.34,.5 -.2,1 .05,1.5 .35,1.62 .44,2 .74,2.4 1.0,3 1.31,3.5 1.5,4 1.59,5 1.66,6.5 1.675", "0 -.80,.05 -.95,.12 -1.02,.3 -1.1,.5 -1.17,1 -1.32,1.5 -1.42,2 -1.5,3 -1.59,4 -1.645,6 -1.675",
                "0 0,.05 .2,.12 .29,.3 .43,.5 .55,1 .79,1.5 .99,2 1.15,3 1.39,4 1.49,5 1.505", "0 1.05,.6 1.11,1.6 1.19,3 1.34,5 1.46,7 1.55,9 1.62,12 1.67,14 1.675", "0 .62,.6 .43,1.6 .17,2.6 -.1,3.6 -.33,4.6 -.55,5.6 -.75,6.6 -.95,7.6 -1.13,8.6 -1.3,9.6 -1.43,12 -1.63,14 -1.675", "0 .28,.5 .37,1.5 .5,3 .68,5 .96,7 1.22,9 1.40,12 1.5,14 1.505",
                2.6, "2 .47 70 .45 86 .97 2 .97,76 .43 109 .42 112 .92 92 .96"),
            FinHigh = 5.35, FinRoot = 4.7, FinTip = 1.7, FinSweep = 40.4, FinBack = 1.95, Ridge = 1.35, RidgeHigh = 1.2, StabSpan = 10.0, StabRoot = 3.4, StabTip = 1.2, StabSweep = 34, StabAt = 5.5, StabY = 0.5, StabRise = 6, EngineAt = 4.05, EngineWide = 1.55, EngineLong = 3.2, EngineAhead = 0.68,
            Pitch = 0.78, PaneWide = 0.28, PaneHigh = 0.39, PaneFrom = 6.2, PaneTo = 22.3, Doors = [5.0, 23.4], PaneY = 0.52,
        };
        Add("E75L", ejet); Add("E75S", ejet with { Span = 26, EndHigh = 1.3 }); Add("E170", ejet with { Length = 29.9, Span = 26, WingAt = 10.3, PaneTo = 20.6, Doors = [5.0, 21.6], EndHigh = 1.3 });
        var e190 = ejet with { Form = PlaneForm.Narrow, Length = 36.24, Span = 28.72, WingAt = 13.3, Root = 6.2, PaneTo = 26.9, Doors = [5.0, -16.6, 28.0], EngineWide = 1.85, EngineLong = 4, EngineAt = 4.3, EndHigh = 1.5 };
        Add("E190", e190); Add("E195", e190 with { Length = 38.65, WingAt = 14.5, PaneTo = 29.2, Doors = [5.0, -17.6, 30.4] });
        Add("E290", e190 with { Span = 33.7, End = WingEnd.Raked, EngineWide = 2.3, EngineLong = 4.2, EngineAhead = 0.88 }); Add("E295", e190 with { Length = 41.5, WingAt = 15.8, Span = 35.1, End = WingEnd.Raked, EngineWide = 2.3, EngineLong = 4.2, EngineAhead = 0.88, PaneTo = 32.0, Doors = [5.0, -19.0, 33.2] });
        var crj = new Airframe
        {
            Id = "", Form = PlaneForm.Regional, Nose = NoseShape.Slim, Deck = Deck.Business, Length = 36.24, Wide = 2.69, High = 2.69, NoseLong = 4.4, TailLong = 8.6, TailTip = 0.5, Span = 24.9, WingAt = 16.1, Root = 5.2, Mid = 3.2, Tip = 1.15, Bend = 0.34, Sweep = 29, Rise = 2.4, End = WingEnd.Canted, EndHigh = 1.05,
            Lines = new("0 -.7,.049 -.62,.196 -.52,.617 -.2,1.029 .11,1.627 .37,2.45 .79,2.842 1.07,3.352 1.26,3.851 1.33,4.508 1.345", "0 -.7,.049 -.77,.196 -.84,.617 -.99,1.362 -1.16,2.195 -1.28,3.038 -1.33,4.41 -1.345",
                "0 0,.05 .12,.2 .27,.63 .55,1.05 .76,1.66 .98,2.5 1.2,3.4 1.315,4.5 1.345", "0 .40,.1 .58,.45 .70,.8 .77,3.87 1.18,6 1.32,8 1.345", "0 .40,.06 .25,.9 -.18,2.6 -.64,4.7 -1.06,7 -1.29,8.5 -1.345", "0 .05,.1 .17,.5 .3,.9 .38,2.6 .66,4.7 1.0,7.3 1.28,9 1.345",
                3.1, "2 .36 44 .37 36 .77 2 .78,48 .37 101 .37 105 .79 62 .79"),
            FinHigh = 3.35, FinRoot = 3.37, FinTip = 2.45, FinSweep = 42, FinBack = 0.56, Ridge = 0.9, RidgeHigh = 0.7, StabSpan = 8.5, StabRoot = 2.4, StabTip = 1.2, StabSweep = 32, StabUp = 0.86, StabAt = 1.2, StabY = 3.85, Power = Power.TailFans, EngineWide = 1.42, EngineLong = 3.7, EngineAhead = 25.5, EngineY = 0.68,
            Pitch = 0.77, PaneWide = 0.25, PaneHigh = 0.35, PaneFrom = 5.72, PaneTo = 24.4, Doors = [4.68, -18.1], PaneY = 0.42,
        };
        Add("CRJ9", crj); Add("CRJX", crj with { Length = 39.1, Span = 26.2, WingAt = 17.5, EngineAhead = 28.4, PaneTo = 27.3 }); Add("CRJ7", crj with { Length = 32.51, Span = 23.2, WingAt = 13.9, EngineAhead = 21.8, PaneTo = 20.6, Doors = [4.68, -15.9] });
        var crj2 = crj with { Length = 26.8, Span = 21.2, WingAt = 10.8, Root = 4.8, EngineWide = 1.3, EngineLong = 3.3, EngineAhead = 16.6, PaneTo = 15.7, Doors = [4.68, -11.9] };
        Add("CRJ2,CRJ1", crj2); Add("CL60,CL65", crj2 with { Form = PlaneForm.Business, Length = 20.9, Span = 19.6, WingAt = 8.0, EngineAhead = 11.0, PaneFrom = 6.2, PaneTo = 12, Pitch = 1.0, PaneWide = 0.36, PaneHigh = 0.40, Doors = [4.7] });
        var erj = new Airframe
        {
            Id = "", Form = PlaneForm.Regional, Nose = NoseShape.Slim, Deck = Deck.Business, Length = 29.87, Wide = 2.28, High = 2.28, NoseLong = 4.6, TailLong = 7.2, TailTip = 0.45, Span = 20, WingAt = 12.0, Root = 4.3, Mid = 2.8, Tip = 1.1, Bend = 0.35, Sweep = 25, Rise = 5, End = WingEnd.Plain,
            Lines = new("0 -.678,.049 -.573,.197 -.458,.621 -.239,1.123 .01,1.704 .21,2.118 .353,2.581 .611,3.122 .859,3.447 1.022,3.871 1.117,4.433 1.141", "0 -.678,.049 -.764,.197 -.84,.532 -.888,1.369 -.936,2.206 -1.041,3.201 -1.127,4.433 -1.141",
                "0 0,.05 .1,.2 .21,.63 .42,1.14 .6,1.7 .76,2.6 .98,3.5 1.1,4.5 1.14", "0 .191,.1 .286,.6 .372,1.25 .602,2.6 .707,5 .955,7.5 1.141", "0 .191,.05 .096,.6 0,1.7 -.382,2.8 -.764,3.85 -1.022,5.5 -1.141", "0 .03,.1 .14,.6 .25,1.7 .48,2.8 .7,4.5 .95,6.5 1.14",
                3.6, "2 .35 56 .38 71 .84 2 .84,62 .38 108 .31 115 .77 81 .83"),
            FinHigh = 2.87, FinRoot = 3.05, FinTip = 2.17, FinSweep = 35.3, FinBack = 0.08, Ridge = 1.5, RidgeHigh = 0.95, StabSpan = 7.55, StabRoot = 2.0, StabTip = 1.15, StabSweep = 24, StabUp = 0.96, StabAt = 0.75, StabY = 3.42, Power = Power.TailFans, EngineWide = 1.42, EngineLong = 4.2, EngineAhead = 20.5, EngineY = 0.42,
            Pitch = 0.79, PaneWide = 0.28, PaneHigh = 0.33, PaneFrom = 6.15, PaneTo = 19.4, Doors = [5.05, -14.6], PaneY = 0.37, Mixed = true,
        };
        Add("E145", erj); Add("E45X", erj with { Span = 21, End = WingEnd.Canted, EndHigh = 1.0 }); Add("E140", erj with { Length = 28.45, WingAt = 11.3, EngineAhead = 19.1, PaneTo = 18.0, Doors = [5.05, -13.9] }); Add("E135", erj with { Length = 26.33, WingAt = 10.2, EngineAhead = 17.0, PaneTo = 15.8, Doors = [5.05, -12.7] });
        Add("E35L", erj with { Form = PlaneForm.Business, Length = 26.3, Span = 21.2, End = WingEnd.Canted, EndHigh = 1.0, WingAt = 10.2, EngineAhead = 17.0, PaneTo = 14.8, Doors = [5.05] });
        var fokker = all["B712"] with { Nose = NoseShape.Blunt, Length = 35.5, Wide = 3.3, High = 3.3, Span = 28.1, WingAt = 13.8, Sweep = 20, Root = 5.8, EngineWide = 1.75, EngineLong = 5, EngineAhead = 24.2, PaneTo = 26, FinHigh = 4.8 };
        Add("F100", fokker); Add("F70", fokker with { Length = 30.9, WingAt = 11.4, EngineAhead = 19.8, PaneTo = 21.6 });
        Add("SU95", ejet with { Lines = null, Form = PlaneForm.Narrow, NoseLong = 4.8, TailLong = 9.8, Length = 29.9, Wide = 3.46, High = 3.6, Span = 27.8, WingAt = 10.4, End = WingEnd.Plain, EngineWide = 1.9, PaneTo = 22.8, Doors = [4.5, 24.2] });
        var bae = new Airframe
        {
            Id = "", Form = PlaneForm.FourEngines, Nose = NoseShape.Blunt, Deck = Deck.Classic, Length = 28.6, Wide = 3.56, High = 3.56, NoseLong = 4.6, TailLong = 10, TailTip = 0.40, Span = 26.3, WingAt = 10.4, Root = 4.6, Mid = 3.7, Tip = 1.6, Bend = 0.36, Sweep = 17, Rise = -3, WingY = 0.86, End = WingEnd.Plain,
            FinHigh = 4.8, FinRoot = 5.4, FinTip = 4.2, FinSweep = 36, FinBack = 0.6, StabSpan = 11.1, StabRoot = 3.0, StabTip = 1.5, StabSweep = 23, StabUp = 1, Engines = 4, EngineAt = 4.1, EngineAt2 = 7.4, EngineWide = 1.4, EngineLong = 2.7, EngineAhead = 0.72,
            PaneFrom = 5.4, PaneTo = 22.6, Doors = [4.2, 23.8], PaneY = 0.4,
        };
        Add("B462,RJ85", bae); Add("B463,RJ1H", bae with { Length = 31, WingAt = 11.6, PaneTo = 25, Doors = [4.2, 26.2] }); Add("B461,RJ70", bae with { Length = 26.2, WingAt = 9.3, PaneTo = 20.2, Doors = [4.2, 21.4] });

        // ---- Turboprops ----
        var prop = new Airframe
        {
            Id = "", Form = PlaneForm.Turboprop, Nose = NoseShape.Turbo, Deck = Deck.Business, Length = 27.17, Wide = 2.87, High = 2.87, NoseLong = 4.0, TailLong = 8.6, TailTip = 0.62, Span = 27.05, WingAt = 11.6, Root = 2.6, Mid = 2.6, Tip = 1.55, Bend = 0.36, Sweep = 2.5, Rise = 1, WingY = 1.06, End = WingEnd.Plain,
            FinHigh = 4.5, FinRoot = 4.2, FinTip = 2.4, FinSweep = 32, FinBack = 0.4, StabSpan = 7.3, StabRoot = 1.9, StabTip = 1.3, StabSweep = 8, StabUp = 0.98, Power = Power.Props, EngineAt = 4.05, EngineWide = 1.0, EngineLong = 4.6, EngineAhead = 0.52, Blades = 6, PropWide = 3.93,
            Pitch = 0.77, PaneWide = 0.27, PaneHigh = 0.37, PaneFrom = 5.6, PaneTo = 20, Doors = [4.4, 21.6], PaneY = 0.36,
        };
        var atr = new Airframe
        {
            Id = "", Form = PlaneForm.Turboprop, Nose = NoseShape.Turbo, Deck = Deck.Business, Length = 27.17, Wide = 2.865, High = 2.63, NoseLong = 4.0, TailLong = 8.6, TailTip = 0.62, Span = 27.05, WingAt = 11.15, Root = 2.6, Mid = 2.6, Tip = 1.55, Bend = 0.36, Sweep = 2.5, Rise = 1, WingY = 1.12, End = WingEnd.Plain,
            Lines = new("0 -.43,.05 -.32,.2 -.2,.54 .03,.97 .29,1.2 .44,1.88 .88,2.24 1.135,2.66 1.27,3.25 1.315", "0 -.43,.05 -.58,.2 -.73,.58 -.97,1.64 -1.19,2.4 -1.295,3.2 -1.315",
                "0 0,.05 .22,.2 .42,.58 .75,1.2 1.05,1.9 1.27,2.7 1.39,3.5 1.432", "0 .57,.04 .72,.14 .81,1.3 .90,2.74 1.01,4.17 1.13,5.8 1.265,7.4 1.315", "0 .57,.04 .40,.14 .34,1.3 .05,2.84 -.30,5.09 -.81,6.31 -1.08,7.4 -1.235,8.4 -1.28,10 -1.315", "0 .03,.04 .15,.14 .22,1.3 .38,2.8 .62,5 .98,7 1.25,9 1.40,11 1.432",
                2.5, "2 .44 40 .42 28 .86 2 .86,44 .44 76 .39 70 .86 48 .86,80 .39 99 .46 92 .85 76 .86"),
            FinHigh = 4.35, FinRoot = 3.53, FinTip = 2.0, FinSweep = 33, FinBack = 1.36, Ridge = 3.7, RidgeHigh = 2.5, RidgeBow = 2, StabSpan = 7.31, StabRoot = 1.9, StabTip = 1.2, StabSweep = 6, StabUp = 0.79, StabAt = 2.35, StabY = 4.65, Power = Power.Props, EngineAt = 4.05, EngineWide = 1.0, EngineLong = 4.6, EngineAhead = 0.52, Blades = 6, PropWide = 3.93,
            Nacelle = "-1.87 1.42 .4 .45,-1.47 1.55 .36 .52,-.5 1.67 .42 .56,.55 1.7 .48 .56,1.85 1.6 .51 .54,2.85 1.28 .51 .46,3.65 .98 .55 .28,4.12 .74 .7 .03", Hub = 1.06,
            Belly = "-2.23 -.9 -1 .9,-1.31 -.62 -1.38 1.55,-.19 -.42 -1.62 1.93,.75 -.36 -1.67 2,2.35 -.41 -1.52 1.86,4.2 -.7 -1.28 1.2",
            Pitch = 0.54, PaneWide = 0.28, PaneHigh = 0.36, PaneFrom = 5.8, PaneTo = 18.9, Doors = [4.25, 19.95], PaneY = 0.25,
        };
        Add("AT76,AT75,AT72", atr); Add("AT46,AT45,AT43,AT44", atr with { Length = 22.67, Span = 24.57, WingAt = 9.0, PaneTo = 14.4, Doors = [4.25, 15.45] });
        var dash = prop with
        {
            Length = 32.83, Wide = 2.69, High = 2.69, TailLong = 9, TailTip = 0.55, Span = 28.4, WingAt = 13.3, Root = 3.2, Mid = 2.95, Tip = 1.5, NoseLong = 4.4,
            Lines = new("0 -.9,.049 -.72,.214 -.53,.546 -.23,.956 .04,1.414 .32,2.116 .64,2.945 1.02,3.354 1.17,3.997 1.3,4.68 1.345", "0 -.9,.049 -.96,.214 -1.01,.624 -1.1,1.696 -1.23,3.022 -1.31,4.875 -1.345",
                "0 0,.05 .14,.2 .3,.6 .58,1.2 .86,2 1.1,3 1.28,4 1.335,5 1.345", "0 .75,.078 .92,.536 .96,2.242 1.14,3.997 1.27,6.825 1.345", "0 .75,.049 .56,1.024 .3,3.022 -.18,4.826 -.64,6.581 -1,8.336 -1.3,9.75 -1.345", "0 .04,.078 .2,.975 .33,2.925 .62,4.875 .95,6.825 1.22,8.775 1.345",
                3.3, "2 .68 42 .7 12 1.02 2 1,51 .71 88 .76 88 1.05 32 1.05"),
            FinHigh = 4.35, FinRoot = 4.06, FinTip = 2.8, FinSweep = 34.8, FinBack = 0.52, Ridge = 4.3, RidgeHigh = 1.15, StabSpan = 9.27, StabRoot = 2.05, StabTip = 1.4, StabSweep = 8, StabUp = 0.98, StabAt = 1.4, StabY = 5.3, EngineAt = 4.4, EngineWide = 1.15, EngineLong = 6.4, EngineAhead = 0.46, PropWide = 4.11,
            Nacelle = "-2.526 1.36 .02 .5,-1.405 1.55 -.1 .58,-.04 1.66 -.1 .62,1.812 1.68 -.08 .62,3.372 1.6 -.05 .6,4.25 1.38 0 .52,4.64 .95 .1 .42,5.196 .64 .34 .12", Hub = 0.90,
            Pitch = 0.56, PaneWide = 0.27, PaneHigh = 0.34, PaneFrom = 5.78, PaneTo = 20.85, Doors = [4.7, 21.6], PaneY = 0.60,
        };
        Add("DH8D", dash); Add("DH8C", dash with { Length = 25.7, Span = 27.4, WingAt = 10.6, EngineAt = 3.94, Nacelle = "-1.9 1.32 .05 .46,-1 1.5 -.05 .54,.1 1.6 -.05 .57,1.6 1.6 -.02 .57,2.8 1.45 .05 .52,3.6 1.05 .2 .38,4.1 .72 .42 .1", Blades = 4, PropWide = 3.96, PaneTo = 13.7, Doors = [4.7, 14.5] }); Add("DH8A,DH8B", dash with { Length = 22.25, Span = 25.9, WingAt = 8.7, EngineAt = 3.94, Nacelle = "-1.9 1.32 .05 .46,-1 1.5 -.05 .54,.1 1.6 -.05 .57,1.6 1.6 -.02 .57,2.8 1.45 .05 .52,3.6 1.05 .2 .38,4.1 .72 .42 .1", Blades = 4, PropWide = 3.96, PaneTo = 10.4, Doors = [4.7, 11.2] });
        var saab = prop with { Length = 19.7, Wide = 2.31, High = 2.31, NoseLong = 3.8, TailLong = 6.4, TailTip = 0.5, Span = 21.4, WingAt = 7.6, Root = 2.9, Mid = 2.3, Tip = 1.1, Sweep = 5, Rise = 7, WingY = -0.72, FinHigh = 4.4, FinRoot = 3.4, FinTip = 1.5, StabSpan = 9.3, StabUp = 0, EngineAt = 3.36, EngineWide = 0.95, EngineLong = 4.0, EngineAhead = 0.60, Blades = 4, PropWide = 3.35, PaneFrom = 4.8, PaneTo = 13.6, Doors = [3.8], PaneY = 0.3 };
        Add("SF34,SB20", saab); Add("E120", saab with { Length = 20, Span = 19.8, FinHigh = 3.8, StabUp = 1, StabSpan = 6.9, PropWide = 3.2, PaneTo = 13.4 }); Add("B190", saab with { Length = 17.6, Wide = 1.6, High = 1.7, Span = 17.7, WingAt = 6.6, StabUp = 1, StabSpan = 5.6, FinHigh = 2.9, EngineAt = 2.6, EngineWide = 0.75, EngineLong = 3.4, PropWide = 2.78, PaneTo = 11.8, NoseLong = 3.4, TailLong = 5.6 });
        Add("SW4", saab with { Length = 18.1, Wide = 1.68, High = 1.68, Span = 17.4, WingAt = 7.8, StabUp = 0.3, FinHigh = 3.1, EngineAt = 2.3, EngineWide = 0.7, PropWide = 2.7, PaneTo = 13 }); Add("JS41", saab with { Length = 19.25, Wide = 1.98, High = 1.98, Span = 18.4, StabUp = 0.35, PropWide = 2.9, Blades = 5 });
        Add("F50,F27", prop with { Length = 25.25, Wide = 2.7, High = 2.7, NoseLong = 4.6, Span = 29, WingAt = 9.8, Root = 3.4, Mid = 3.1, Tip = 1.4, Rise = 2.5, FinHigh = 5.2, FinRoot = 4.6, StabSpan = 9.75, StabUp = 0, EngineAt = 3.5, EngineLong = 5.2, PropWide = 3.66, PaneTo = 18.4, Doors = [4.6, 19.6] });
        Add("D328", atr with { Length = 21.2, Wide = 2.18, High = 2.18, Span = 21, WingAt = 8.4, Root = 2.4, Mid = 2.1, Tip = 1.1, FinHigh = 4, EngineAt = 3.3, EngineLong = 3.8, PropWide = 3.6, PaneTo = 14.6, Doors = [4] }); Add("J328", all["D328"] with { Form = PlaneForm.Regional, Power = Power.Fans, EngineAhead = 0.8, EngineWide = 1.1, EngineLong = 2.6 });

        // ---- Business jets ----
        var citation = new Airframe
        {
            Id = "", Form = PlaneForm.Business, Nose = NoseShape.Slim, Deck = Deck.Business, Length = 15.8, Wide = 1.76, High = 1.82, NoseLong = 4.0, TailLong = 5.2, TailTip = 0.35, Span = 17.2, WingAt = 7.0, Root = 3.0, Mid = 2.1, Tip = 0.9, Bend = 0.30, Sweep = 3, Rise = 4, End = WingEnd.Plain,
            FinHigh = 2.9, FinRoot = 3.4, FinTip = 1.5, FinSweep = 42, FinBack = 0.5, StabSpan = 6.5, StabRoot = 1.5, StabTip = 0.8, StabSweep = 14, StabUp = 0.30, Power = Power.TailFans, EngineWide = 0.98, EngineLong = 2.7, EngineAhead = 9.6,
            Pitch = 0.86, PaneWide = 0.34, PaneHigh = 0.38, PaneFrom = 5.4, PaneTo = 9.4, Doors = [4.4], PaneY = 0.26, Mixed = true,
        };
        Add("C56X,C560,C550,C55B", citation);
        Add("C25B,C25A,C25C,C25M,C525,C500,C501,C510,HDJT", citation with { Length = 15.0, Wide = 1.6, High = 1.62, Span = 16.0, WingAt = 6.4, Sweep = 4, StabUp = 1, FinTip = 1.7, StabSpan = 5.9, EngineWide = 0.86, EngineLong = 2.4, EngineAhead = 8.7, PaneFrom = 4.9, PaneTo = 8.4 });
        Add("C68A,C680,C700", citation with { Length = 19.0, Wide = 2.1, High = 2.1, Span = 22, WingAt = 8.0, Root = 3.8, Mid = 2.7, Tip = 1.0, Sweep = 17, End = WingEnd.Sharklet, EndHigh = 0.8, StabUp = 0.95, FinHigh = 3.6, FinRoot = 3.8, FinTip = 2.1, StabSpan = 7.4, StabRoot = 2, EngineWide = 1.15, EngineLong = 3.1, EngineAhead = 11.8, PaneFrom = 5.8, PaneTo = 11.4, NoseLong = 4.2 });
        Add("C750,C650", citation with { Length = 22, Wide = 1.98, High = 1.98, Span = 20.9, WingAt = 9.6, Root = 5.0, Mid = 2.9, Tip = 0.9, Sweep = 39, End = WingEnd.Sharklet, EndHigh = 0.9, StabUp = 1, FinHigh = 3.4, FinRoot = 4.2, FinTip = 2.6, StabSpan = 7.9, StabSweep = 40, StabRoot = 2.4, EngineWide = 1.4, EngineLong = 3.8, EngineAhead = 13.6, PaneFrom = 6.4, PaneTo = 13 });
        var lear = citation with { Length = 17.7, Wide = 1.75, High = 1.75, NoseLong = 4.4, Span = 14.6, WingAt = 8.2, Root = 3.1, Mid = 2.2, Tip = 0.9, Sweep = 17, Rise = 3, End = WingEnd.Canted, EndHigh = 0.9, StabUp = 1, FinHigh = 2.9, FinTip = 2.0, StabSpan = 5.2, StabSweep = 28, EngineWide = 1.0, EngineLong = 2.7, EngineAhead = 11.0, PaneFrom = 5.4, PaneTo = 10.4 };
        Add("LJ45,LJ40,LJ70,LJ75", lear); Add("LJ35,LJ31,LJ55,LJ60", lear with { Length = 15.6, Wide = 1.6, High = 1.6, WingAt = 7.2, EngineAhead = 9.6, PaneTo = 8.6, Span = 13.4 });
        Add("E55P,E50P", lear with { Length = 15.6, Wide = 1.74, High = 1.74, NoseLong = 3.6, Span = 15.9, WingAt = 6.8, Sweep = 24, EngineWide = 0.95, EngineAhead = 9.4, PaneFrom = 4.7, PaneTo = 9, StabSpan = 6.1, Nose = NoseShape.Blunt });
        var large = new Airframe
        {
            Id = "", Form = PlaneForm.Business, Nose = NoseShape.Slim, Deck = Deck.Business, Length = 30.4, Wide = 2.6, High = 2.6, NoseLong = 5.2, TailLong = 9.4, TailTip = 0.4, Span = 30.4, WingAt = 12.4, Root = 7.4, Mid = 4.6, Tip = 1.5, Bend = 0.34, Sweep = 36, Rise = 3.5, End = WingEnd.Sharklet, EndHigh = 1.5,
            FinHigh = 4.6, FinRoot = 5.4, FinTip = 3.6, FinSweep = 40, FinBack = 0.7, StabSpan = 10.6, StabRoot = 3.2, StabTip = 1.5, StabSweep = 36, StabUp = 1, Power = Power.TailFans, EngineWide = 1.7, EngineLong = 5.2, EngineAhead = 19.6,
            Pitch = 1.32, PaneWide = 0.71, PaneHigh = 0.52, PaneFrom = 7.6, PaneTo = 18.2, Doors = [5.6], PaneY = 0.32, Mixed = true,
        };
        Add("GLF6,GA6C,GA5C,GA7C,GA8C", large); Add("GLF5,GLF4,GLF3,GLF2", large with { Length = 28.6, Wide = 2.39, High = 2.39, Span = 27.4, WingAt = 11.4, Sweep = 31, EngineWide = 1.55, EngineAhead = 18.2, PaneTo = 16.8, End = WingEnd.Canted });
        Add("GLEX,GL5T,GL6T", large with { Nose = NoseShape.Blunt, Length = 30.3, Wide = 2.69, High = 2.69, Span = 28.7, EngineWide = 1.55, EngineLong = 4.6, Pitch = 0.92, PaneWide = 0.4, PaneHigh = 0.46, End = WingEnd.Canted }); Add("GL7T,GL8T", large with { Nose = NoseShape.Blunt, Length = 33.8, Wide = 2.69, High = 2.69, Span = 31.7, WingAt = 14, EngineWide = 1.75, EngineAhead = 22.4, PaneTo = 21, Pitch = 1.0, PaneWide = 0.45 });
        var chal = large with { Nose = NoseShape.Blunt, Length = 20.9, Wide = 2.34, High = 2.34, NoseLong = 3.9, TailLong = 6.8, Span = 21, WingAt = 8.2, Root = 5.0, Mid = 3.2, Tip = 1.1, Sweep = 30, End = WingEnd.Canted, EndHigh = 1.0, FinHigh = 3.6, FinRoot = 4.2, FinTip = 2.8, StabSpan = 7.8, StabRoot = 2.4, StabTip = 1.1, EngineWide = 1.25, EngineLong = 3.4, EngineAhead = 12.6, PaneFrom = 5.8, PaneTo = 12, Pitch = 0.94, PaneWide = 0.4, PaneHigh = 0.44, Doors = [4.6] };
        Add("CL35,CL30,GALX,G280,E545,E550,ASTR,G150", chal); Add("H25B,H25C,BE40,PRM1,WW24", chal with { Length = 15.6, Wide = 1.93, High = 1.93, Span = 15.7, WingAt = 6.2, Root = 3.8, Mid = 2.6, Sweep = 22, End = WingEnd.Plain, StabUp = 0.5, FinHigh = 3.0, EngineWide = 1.0, EngineLong = 2.7, EngineAhead = 9.4, PaneFrom = 4.9, PaneTo = 9, NoseLong = 3.7, TailLong = 5.2 });
        Add("PC24", citation with { Length = 16.85, Wide = 1.78, High = 1.82, Span = 17, StabUp = 1, FinHigh = 3.0, FinTip = 1.9, WingAt = 6.9, Sweep = 10, End = WingEnd.Sharklet, EndHigh = 0.7, EngineAhead = 10.4 }); Add("EA50", citation with { Length = 10.2, Wide = 1.5, High = 1.55, NoseLong = 2.8, TailLong = 3.4, Span = 11.5, WingAt = 4.2, Root = 2, Mid = 1.5, Tip = 0.7, StabUp = 1, FinHigh = 1.9, FinRoot = 2, FinTip = 1.1, StabSpan = 4, StabRoot = 1, StabTip = 0.6, EngineWide = 0.62, EngineLong = 1.5, EngineAhead = 6, PaneFrom = 3.6, PaneTo = 5.4, Doors = [3.1] });
        var falcon = large with { Nose = NoseShape.Slim, Length = 23.4, Wide = 2.46, High = 2.46, NoseLong = 4.6, TailLong = 8.4, TailTip = 0.35, Span = 26.2, WingAt = 9.2, Root = 5.6, Mid = 3.6, Tip = 1.2, Sweep = 34, Engines = 3, FinHigh = 3.9, FinRoot = 4.6, FinTip = 1.7, FinSweep = 45, StabUp = 0.42, StabSpan = 7.7, StabRoot = 2.4, StabTip = 1.0, EngineWide = 1.2, EngineLong = 3.2, EngineAhead = 14.4, PaneFrom = 6.2, PaneTo = 13.8, Pitch = 0.72, PaneWide = 0.32, PaneHigh = 0.42, Doors = [4.8] };
        Add("FA7X,FA8X", falcon); Add("F900,FA50", falcon with { Length = 20.2, Span = 21.5, WingAt = 7.8, EngineAhead = 12.2, PaneTo = 11.8 }); Add("F2TH,FA6X,FA10,FA20", falcon with { Length = 20.2, Span = 21.4, WingAt = 7.8, EngineAhead = 12.0, PaneTo = 11.8, Engines = 2, EngineWide = 1.35 });

        // ---- Freighters with their wings on top ----
        Add("C17", new()
        {
            Id = "", Form = PlaneForm.Airlifter, Nose = NoseShape.Heavy, Deck = Deck.Classic, Length = 53, Wide = 6.86, High = 6.86, NoseLong = 8.6, TailLong = 21, TailTip = 0.72, Span = 51.7, WingAt = 16.4, Root = 11.6, Mid = 7.6, Tip = 2.7, Bend = 0.30, Sweep = 27, Rise = -3, WingY = 0.97, End = WingEnd.Canted, EndHigh = 2.7,
            FinHigh = 8.2, FinRoot = 8.6, FinTip = 6.4, FinSweep = 42, FinBack = 1.4, StabSpan = 19.8, StabRoot = 6.3, StabTip = 2.6, StabSweep = 30, StabUp = 1, Engines = 4, EngineAt = 7.6, EngineAt2 = 14.0, EngineWide = 2.6, EngineLong = 5.4, EngineAhead = 1.0, Doors = [8.2], 
        });
        var c5 = all["C17"] with { Length = 75.3, Wide = 7.1, High = 8.6, NoseLong = 12, TailLong = 27, TailTip = 0.7, Span = 67.9, WingAt = 23.4, Root = 14.4, Mid = 9.4, Tip = 4.4, Sweep = 28, Rise = -5, End = WingEnd.Plain, FinHigh = 10.4, FinRoot = 9.4, FinTip = 7.4, StabSpan = 20.9, EngineAt = 12.2, EngineAt2 = 18.8, EngineWide = 2.9, EngineLong = 6.6, Doors = [9.4, 62] };
        Add("C5M,C5", c5); Add("A124,A225", c5 with { Length = 69.1, Span = 73.3, Nose = NoseShape.Heavy, StabUp = 0, StabSpan = 23, FinHigh = 11.4, FinRoot = 10.6, FinTip = 4.6, WingAt = 21.4, Sweep = 34, EngineAt = 11.9, EngineAt2 = 21.4 });
        Add("IL76,C141", all["C17"] with { Length = 46.6, Wide = 4.8, High = 4.8, NoseLong = 7.6, TailLong = 16.4, Span = 50.5, WingAt = 14.6, Root = 9.6, Mid = 6.6, Tip = 2.6, End = WingEnd.Plain, EngineAt = 6.9, EngineAt2 = 11.4, EngineWide = 1.9, EngineLong = 4.8, FinHigh = 6.8, FinRoot = 7.4, FinTip = 5, StabSpan = 17.4 });
        Add("KC39", all["C17"] with { Length = 35.2, Wide = 4.2, High = 4.2, NoseLong = 6, TailLong = 13.4, Span = 35, WingAt = 11.8, Root = 6.4, Mid = 4.4, Tip = 1.7, Sweep = 25, End = WingEnd.Plain, Engines = 2, EngineAt = 6.2, EngineWide = 2.2, EngineLong = 4.6, FinHigh = 5.4, FinRoot = 6, FinTip = 4.4, StabSpan = 12.6, StabRoot = 4, StabTip = 1.8 });
        var herc = new Airframe
        {
            Id = "", Form = PlaneForm.Hercules, Nose = NoseShape.Heavy, Deck = Deck.Classic, Length = 29.8, Wide = 4.3, High = 4.3, NoseLong = 4.4, TailLong = 12.8, TailTip = 0.80, Span = 40.4, WingAt = 10.2, Root = 4.9, Mid = 4.9, Tip = 2.45, Bend = 0.36, Sweep = 2, Rise = 2.4, WingY = 0.95, End = WingEnd.Plain,
            FinHigh = 6.6, FinRoot = 5.8, FinTip = 1.9, FinSweep = 24, FinBack = 0.6, StabSpan = 16, StabRoot = 4.0, StabTip = 1.8, StabSweep = 9, Power = Power.Props, Engines = 4, EngineAt = 4.95, EngineAt2 = 10.2, EngineWide = 1.05, EngineLong = 4.3, EngineAhead = 0.60, Blades = 6, PropWide = 4.11, Doors = [5.4],
        };
        Add("C30J,C130", herc); Add("L100", herc with { Length = 34.4, WingAt = 12.6 }); Add("A400", herc with { Length = 45.1, Wide = 5.6, High = 5.6, NoseLong = 7, TailLong = 16.6, Span = 42.4, WingAt = 15.4, Root = 7.4, Mid = 5.8, Tip = 2.6, Sweep = 18, Rise = -3, FinHigh = 7.6, FinRoot = 7.4, FinTip = 5.4, FinSweep = 36, StabUp = 1, StabSpan = 17, StabSweep = 24, StabTip = 2, EngineAt = 7.0, EngineAt2 = 13.4, EngineWide = 1.3, EngineLong = 5.4, Blades = 8, PropWide = 5.33 });
        Add("P3,L188", herc with { Nose = NoseShape.Boeing, Length = 35.6, Wide = 3.45, High = 3.45, NoseLong = 5, TailLong = 12, TailTip = 0.1, Span = 30.4, WingAt = 9.6, Root = 5.8, Mid = 4.6, Tip = 2.3, WingY = -0.7, Rise = 6, EngineAt = 3.8, EngineAt2 = 8.6, Blades = 4, FinHigh = 6.4, StabSpan = 13 });
        Add("C27J,CN35,C295", herc with { Form = PlaneForm.Turboprop, Length = 22.7, Wide = 3.0, High = 3.0, NoseLong = 3.8, TailLong = 9, Span = 28.7, WingAt = 7.6, Root = 3.4, Mid = 3.4, Tip = 1.8, Engines = 2, EngineAt = 4, FinHigh = 5.6, FinRoot = 4.4, StabSpan = 12, StabRoot = 3, StabTip = 1.5, EngineWide = 0.9, EngineLong = 3.8, PropWide = 4.1 });

        // ---- Small ones ----
        var cessna = new Airframe
        {
            Id = "", Form = PlaneForm.Small, Nose = NoseShape.Cub, Deck = Deck.Light, Length = 8.28, Wide = 1.12, High = 1.34, Span = 11.0, WingAt = 2.05, Root = 1.63, Mid = 1.63, Tip = 1.13, Bend = 0.52, Sweep = 0.5, Rise = 1.7, WingY = 1.0, Strut = true, Wheels = true,
            FinHigh = 1.45, FinRoot = 1.35, FinTip = 0.65, FinSweep = 38, FinBack = 0.10, StabSpan = 3.45, StabRoot = 1.05, StabTip = 0.7, StabSweep = 6, Power = Power.Nose, Engines = 1, Blades = 2, PropWide = 1.93,
        };
        Add("C172,C72R,C170,C177,C150,C152,AA5,BL8,PA18,CH7A,HUSK,C180,C185", cessna); Add("C182,C82R,C206,C207,C210,P06T,KODI,DHC2,C337", cessna with { Length = 8.84, Wide = 1.2, High = 1.42, Blades = 3, PropWide = 2.08 });
        Add("C208,DH3T", cessna with { Length = 12.7, Wide = 1.62, High = 1.75, Span = 15.9, WingAt = 3.6, Root = 1.98, Mid = 1.98, Tip = 1.22, FinHigh = 2.3, FinRoot = 2.0, FinTip = 1.0, StabSpan = 6.25, StabRoot = 1.5, StabTip = 0.9, Blades = 3, PropWide = 2.69, PaneFrom = 4.6, PaneTo = 8.0, Pitch = 0.86, PaneWide = 0.45, PaneHigh = 0.42, PaneY = 0.22 });
        Add("DHC6", saab with { Form = PlaneForm.Small, Length = 15.8, Wide = 1.75, High = 1.8, NoseLong = 3.2, TailLong = 6.4, TailTip = 0.7, Span = 19.8, WingAt = 5.6, Root = 1.98, Mid = 1.98, Tip = 1.98, Sweep = 0, Rise = 2, WingY = 1.05, Strut = true, Wheels = true, EngineAt = 2.8, EngineWide = 0.7, EngineLong = 2.4, EngineAhead = 0.62, Blades = 3, PropWide = 2.59, FinHigh = 3, FinRoot = 2.4, FinTip = 1.4, FinSweep = 20, StabSpan = 6.3, StabRoot = 1.5, StabTip = 1.2, StabSweep = 4, PaneFrom = 3.6, PaneTo = 9, Pitch = 0.8, PaneY = 0.2, Doors = [9.8] });
        var piper = cessna with { Form = PlaneForm.LowWing, Nose = NoseShape.Low, Length = 7.25, Wide = 1.14, High = 1.22, Span = 10.8, WingAt = 2.1, Root = 1.62, Mid = 1.6, Tip = 1.07, Bend = 0.45, Rise = 7, WingY = -0.72, Strut = false, FinHigh = 1.2, FinRoot = 1.15, FinTip = 0.55, StabSpan = 3.9, StabRoot = 0.8, StabTip = 0.8, StabSweep = 0, Blades = 2, PropWide = 1.88 };
        Add("P28A,PA28,P28R,P28B,PA24,PA32,P32R,M20P,TOBA,DR40", piper); Add("SR22,SR20,S22T,DA20,DA40,RV4,RV6,RV7,RV8,RV10,RV14,LEG2,COL4", piper with { Length = 7.92, Span = 11.68, WingAt = 2.45, Root = 1.45, Mid = 1.3, Tip = 0.85, Rise = 4.5, FinHigh = 1.5, FinRoot = 1.3, FinTip = 0.6, StabSpan = 3.95, StabTip = 0.5, Blades = 3, PropWide = 1.98 });
        Add("BE36,BE35,BE33,T6,TEX2", piper with { Length = 8.4, Span = 10.2, Wheels = false, WingAt = 2.4, Root = 2.0, Mid = 1.8, FinHigh = 1.4, Blades = 3 }); Add("PA46,P46T,M600", piper with { Length = 9.0, Span = 13.1, Wheels = false, WingAt = 3.2, Wide = 1.3, High = 1.4, FinHigh = 1.7, FinRoot = 1.5, StabSpan = 4.4, Blades = 4, PropWide = 2.1 });
        var twin = piper with { Length = 9.1, Span = 11.5, Wheels = false, WingAt = 2.9, Root = 2.1, Mid = 1.8, Tip = 0.9, Power = Power.Props, Engines = 2, EngineAt = 1.75, EngineWide = 0.75, EngineLong = 2.2, EngineAhead = 0.55, Blades = 3, PropWide = 1.93, FinHigh = 1.7, FinRoot = 1.6, FinTip = 0.7, StabSpan = 4.8, StabRoot = 1.1, StabTip = 0.6 };
        Add("BE58,BE55,BE76,PA34,PA44,PA31,C310,C340,C414,C421,DA42,DA62,E121,P180", twin);
        var king = saab with { Form = PlaneForm.LowWing, Nose = NoseShape.King, Length = 13.4, Wide = 1.47, High = 1.55, NoseLong = 3.4, TailLong = 5.2, TailTip = 0.35, Span = 16.6, WingAt = 4.6, Root = 2.4, Mid = 2.1, Tip = 0.95, Sweep = 3, Rise = 6, FinHigh = 2.6, FinRoot = 2.6, FinTip = 1.8, FinSweep = 38, StabUp = 1, StabSpan = 5.6, StabRoot = 1.35, StabTip = 0.8, StabSweep = 18, EngineAt = 2.6, EngineWide = 0.72, EngineLong = 3.1, EngineAhead = 0.62, Blades = 4, PropWide = 2.4, PaneFrom = 4.3, PaneTo = 8.2, Pitch = 0.62, PaneWide = 0.36, PaneHigh = 0.36, PaneY = 0.24, Doors = [9.1], Deck = Deck.Business };
        Add("BE20,BE30,C425,C441,E110", king); Add("B350", king with { Length = 14.2, Span = 17.65, WingAt = 5.0, PaneTo = 9.2, Doors = [10.0], End = WingEnd.Sharklet, EndHigh = 0.6 }); Add("BE9L,BE9T,BE10", king with { Length = 10.8, WingAt = 3.7, Span = 15.3, StabUp = 0, FinHigh = 2.2, FinTip = 1, PaneTo = 6.2, Doors = [6.9], TailLong = 4.4 });
        var pilatus = king with { Length = 14.4, Wide = 1.6, High = 1.7, NoseLong = 4.4, Span = 16.28, WingAt = 5.4, Root = 2.0, Mid = 1.85, Tip = 0.95, Power = Power.Nose, Engines = 1, Blades = 5, PropWide = 2.67, PaneFrom = 5.6, PaneTo = 9.2, Doors = [4.8, 10.2], End = WingEnd.Sharklet, EndHigh = 0.6 };
        Add("PC12", pilatus); Add("TBM9,TBM8,TBM7", pilatus with { Length = 10.7, Wide = 1.3, High = 1.4, NoseLong = 3.6, TailLong = 4, Span = 12.8, WingAt = 3.7, Root = 1.8, Mid = 1.6, Tip = 0.85, StabUp = 0, FinHigh = 1.9, FinRoot = 1.9, FinTip = 0.8, StabSpan = 5, StabRoot = 1.2, StabTip = 0.6, StabSweep = 8, PropWide = 2.31, PaneFrom = 4.6, PaneTo = 6.6, Doors = [7.2] });
        Add("SF50", all["EA50"] with { Length = 9.4 });

        // ---- Without wings that stand still, and without engines ----
        foreach (var (codes, copter, engines) in Copter.All()) Add(codes, copter.Frame(engines));
        Add("GLID", new() { Id = "", Form = PlaneForm.Glider, Nose = NoseShape.Sail, Deck = Deck.Glider, Length = 6.8, Wide = 0.66, High = 0.86, Span = 18, WingAt = 2.05, Root = 0.9, Mid = 0.8, Tip = 0.32, Bend = 0.55, Sweep = 1, Rise = 3, WingY = 0.75, End = WingEnd.Sharklet, EndHigh = 0.45, FinHigh = 1.3, FinRoot = 1.0, FinTip = 0.65, FinSweep = 16, FinBack = 0.02, StabSpan = 2.5, StabRoot = 0.48, StabTip = 0.3, StabSweep = 6, StabUp = 1, Power = Power.None, Engines = 0 });
        var fighter = new Airframe { Id = "", Form = PlaneForm.Business, Nose = NoseShape.Fighter, Deck = Deck.Light, Length = 15.0, Wide = 1.7, High = 1.7, NoseLong = 4.6, TailLong = 3.4, TailTip = 0.0, Span = 9.6, WingAt = 6.2, Root = 5.0, Mid = 3.2, Tip = 1.1, Bend = 0.45, Sweep = 40, Rise = 0, WingY = 0.0, End = WingEnd.Plain, FinHigh = 2.8, FinRoot = 3.2, FinTip = 1.3, FinSweep = 47, FinBack = 1.0, StabSpan = 5.6, StabRoot = 2.2, StabTip = 0.8, StabSweep = 40, Power = Power.Jet, Engines = 1 };
        Add("F16,F15,F18,F18S,F35,F22,T38,HAWK,TYPH,EUFI,L39,F5,A10,GR9", fighter);
        // Fins and the wings at the tail reach beyond the hull, so that ends before them.
        for (var i = 0; i < Made.Count; i++) Made[i] = Made[i] with { Overall = Made[i].Length, Length = Made[i].Length - Made[i].Beyond, EngineAhead = Made[i].EngineAhead - (Made[i].Power == Power.TailFans && !Made[i].Raised ? Made[i].Beyond * 0.6 : 0) };
        return all.ToDictionary(t => t.Key, t => Made[t.Value.Number]);
    }
}
