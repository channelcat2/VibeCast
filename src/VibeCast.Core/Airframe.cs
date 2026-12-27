namespace VibeCast.Core;

/// <summary>How the front of an aircraft is shaped, and with it where its pilots look out.</summary>
public enum NoseShape { Boeing, Airbus, Smooth, Wide, Droop, Jumbo, Double, Slim, Blunt, Turbo, Heavy, Douglas, Cub, Low, King, Bubble, Sail, Fighter }
/// <summary>How a wing ends.</summary>
public enum WingEnd { Plain, Blended, Sharklet, Canted, Raked, Fence, Split, Sickle, Tank }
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
    /// <summary>The same for small ones, which are one curve from front to back: how far from the nose, where 1 is the length of the hull, then how high, how low and how wide, where 1 is half of what it is at most.</summary>
    public string Body { get; init; } = "";
    /// <summary>Where the eyes of the pilots are in such a one, as a share of the hull.</summary>
    public double Eye { get; init; }
    /// <summary>The windows of such a one, by four corners each from the lower one in front: T in degrees from straight ahead, S as shares of the hull, and O the same for round ones. Two more numbers repeat it: how far apart, and how many.</summary>
    public string Glass { get; init; } = "";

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

    /// <summary>The pair of small wings below the tail, and the one that stands in the middle there: where it begins, how high, how long and how deep it is.</summary>
    public double[] Strakes { get; init; } = [];
    public double[] Keel { get; init; } = [];
    /// <summary>The small wing at the nose: where it begins, how wide it is from end to end, how long, and how high it sits.</summary>
    public double[] Canard { get; init; } = [];
    /// <summary>Its propellers turn behind the wing and push.</summary>
    public bool Push { get; init; }
    /// <summary>It stands on its two main wheels and a small one at the tail.</summary>
    public bool TailWheel { get; init; }
    /// <summary>Its wheels have no covers.</summary>
    public bool Bare { get; init; }
    /// <summary>The way to the third engine, on the back before the fin: where it begins, its top, its lowest point and where it ends.</summary>
    public double[] Duct { get; init; } = [];
    /// <summary>How far a tail of two fins leans out, in degrees. 0 has one that stands.</summary>
    public double Vee { get; init; }

    /// <summary>From one window to the next, how large they are, and how high they lie over the middle.</summary>
    public double Pitch { get; init; } = 0.53;
    public double PaneWide { get; init; } = 0.25;
    public double PaneHigh { get; init; } = 0.36;
    public double PaneY { get; init; } = 0.42;
    /// <summary>The first and the last window, from the nose.</summary>
    public double PaneFrom { get; init; }
    public double PaneTo { get; init; }
    /// <summary>Which places of the row have a window, a 1 for each, on the left side and then on the right. The door of a business jet is only on the left, and its hatch on the right. Empty is all of them, except where a door is.</summary>
    public string Row { get; init; } = "";
    /// <summary>Its windows are round or oval, and not with four sides.</summary>
    public bool Oval { get; init; }
    /// <summary>The windows of one side as bits, the first one lowest.</summary>
    public int Bits(int side) => Row == "" ? 0 : Row.Split(' ')[side].Select((c, i) => c == '1' ? 1 << i : 0).Sum();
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

    /// <summary>Its third engine goes through the fin, and ends behind the hull.</summary>
    public bool FinEngine => Engines == 3 && Form == PlaneForm.Wide && Duct.Length == 0;

    /// <summary>How far the tail reaches beyond the hull, as <see cref="PlaneMesh"/> builds it.</summary>
    private double Beyond
    {
        get
        {
            if (FinHigh <= 0 || Nose == NoseShape.Bubble) return 0;
            double Tan(double degrees) => Math.Tan(degrees * Math.PI / 180);
            var fin = -FinBack - FinRoot + Tan(FinSweep) * FinHigh;
            var spinner = Engines == 1 && Nose == NoseShape.King ? 0.37 : 0; // It is before the hull.
            if (Raised) return spinner + Math.Max(0, Math.Max(fin + FinTip * 0.99, Math.Max(-StabAt + Tan(StabSweep) * StabSpan / 2 + StabTip * 0.92, Bullet ? -StabAt + StabRoot * 1.47 : 0)));
            var stab = StabUp > 0.05 ? -FinBack - FinRoot + Tan(FinSweep) * FinHigh * StabUp + (FinRoot + (FinTip - FinRoot) * StabUp) * (StabUp > 0.8 ? 0.12 : 0.30) : Upper > 0 && StabAt > 0 ? -StabAt : -FinBack - StabRoot * 0.86;
            var tail = FinEngine ? -FinBack - FinRoot - 0.4 + FinRoot * 1.75 + EngineWide * 0.28 : 0;
            return spinner + Math.Max(tail, Math.Max(fin + FinTip * 0.99, Math.Max(stab + Tan(StabSweep) * StabSpan / 2 + StabTip * 0.92, StabUp > 0.8 ? stab + StabRoot * 1.2 : 0)));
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
            Id = "", Form = PlaneForm.Wide, Nose = NoseShape.Wide, Deck = Deck.Classic, Length = 61.2, Wide = 6.02, High = 6.02, NoseLong = 9, TailLong = 18, TailTip = 0.40, Span = 51.7, WingAt = 21.4, Root = 11.6, Mid = 7.2, Tip = 2.7, Bend = 0.34, Sweep = 38, Rise = 6.5,
            End = WingEnd.Canted, EndHigh = 2.1,
            Lines = new("0 -.56,.64 .3,1.4 .94,3.07 1.69,4.4 2.36,5.9 2.81,7.75 2.99,9 3.01", "0 -.56,.45 -.94,1.76 -1.69,3.26 -2.25,5.5 -2.73,8.5 -2.96,10 -3.01", "0 0,.15 .4,.6 1,1.5 1.62,3 2.3,5 2.8,7 2.98,8.5 3.01",
                "0 1.85,7 2.25,12.7 2.65,18 3.01", "0 .3,3.4 -.75,7.1 -1.5,10.9 -2.25,15 -2.88,18 -3.01", "0 .08,1.5 .5,4 1.2,8 2.1,12 2.7,17 3.01", 3, "2 .95 35 .75 33 1.35 2 1.55,39 .72 62 .6 58 1.22 36 1.32,66 .58 92 .56 88 1.15 63 1.2"),
            FinHigh = 9.5, FinRoot = 7.7, FinTip = 2.7, FinSweep = 43, FinBack = 3, StabSpan = 18.0, StabRoot = 6.4, StabTip = 2.2, StabSweep = 38, Engines = 3, EngineAt = 8.6, EngineWide = 2.75, EngineLong = 5.9, EngineAhead = 0.92,
            PaneFrom = 8.4, PaneTo = 45, Doors = [6.6, 15.6, 32.6, 46.6], PaneY = 0.7,
        };
        Add("MD11", trijet); Add("DC10", trijet with { Length = 55.35, Span = 50.4, WingAt = 18.6, End = WingEnd.Plain, PaneTo = 39, Doors = [6.6, 14.6, 28.6, 41], StabSpan = 21.7 });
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
        Add("CRJ2,CRJ1", crj2);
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
        var fokker = all["B712"] with { Nose = NoseShape.Blunt, Length = 35.5, Wide = 3.3, High = 3.3, Span = 28.1, WingAt = 13.8, Sweep = 20, Root = 5.8, EngineWide = 1.75, EngineLong = 5, EngineAhead = 23.2, PaneFrom = 7.2, PaneTo = 23, Doors = [5.1, -13.5, -14.4], FinHigh = 4.8, TailLong = 9.6,
            Lines = new("0 -.55,.38 -.1,1.3 .39,2.08 .79,3.2 1.34,4.15 1.57,5.5 1.65", "0 -.55,.28 -.86,1.3 -1.2,3.2 -1.5,5 -1.65", "0 0,.1 .3,.4 .6,1 .95,2 1.32,3 1.53,4 1.62,5 1.65",
                "0 .5,1.5 .7,5 1.4,8 1.65", "0 0,.9 -.25,2.6 -.6,6.1 -1.25,9.6 -1.65", "0 .15,1 .4,3 .9,6 1.4,9 1.65", 4.1, "2 .62 35 .58 32 1.08 2 1.16,40 .55 64 .5 60 .98 37 1.06,68 .5 92 .5 88 .95 64 1") };
        Add("F100", fokker); Add("F70", fokker with { Length = 30.9, WingAt = 11.4, EngineAhead = 18.6, PaneTo = 18.4, Doors = [5.1, -11.6] });
        Add("SU95", ejet with { Lines = null, Form = PlaneForm.Narrow, NoseLong = 4.8, TailLong = 9.8, Length = 29.9, Wide = 3.46, High = 3.6, Span = 27.8, WingAt = 10.4, End = WingEnd.Plain, EngineWide = 1.9, PaneTo = 22.8, Doors = [4.5, 24.2] });
        var bae = new Airframe
        {
            Id = "", Form = PlaneForm.FourEngines, Nose = NoseShape.Blunt, Deck = Deck.Classic, Length = 28.6, Wide = 3.56, High = 3.56, NoseLong = 4.6, TailLong = 10, TailTip = 0.40, Span = 26.3, WingAt = 10.4, Root = 4.6, Mid = 3.7, Tip = 1.6, Bend = 0.36, Sweep = 17, Rise = -3, WingY = 0.86, End = WingEnd.Plain,
            FinHigh = 4.5, FinRoot = 5.4, FinTip = 3.4, FinSweep = 40, FinBack = 0.1, StabSpan = 11.1, StabRoot = 3.0, StabTip = 1.5, StabSweep = 23, StabUp = 1, Engines = 4, EngineAt = 4.1, EngineAt2 = 7.4, EngineWide = 1.4, EngineLong = 2.7, EngineAhead = 0.72,
            Lines = new("0 -1.03,.76 -.5,1.67 .09,2.5 .52,3.3 1.19,4 1.5,4.95 1.7,5.85 1.78", "0 -1.03,.15 -1.2,.4 -1.32,1.5 -1.62,3.3 -1.78", "0 0,.1 .2,.4 .5,1 .86,2 1.28,3 1.57,4 1.7,5 1.78",
                "0 1.2,1 1.35,3 1.6,5.5 1.78", "0 .48,1.6 .04,3.4 -.44,6.2 -1.2,8.9 -1.72,10 -1.78", "0 .12,1.6 .55,3.4 1,6.2 1.5,8.9 1.76,10 1.78", 4, "2 .5 35 .35 32 .95 2 1.1,40 .3 62 .15 58 .75 37 .9,68 .12 90 .1 86 .66 64 .72"),
            StabY = 6.1, StabAt = 0.6, Pitch = 0.58, PaneFrom = 6, PaneTo = 20.5, Doors = [5.4, 21.2], PaneY = 0.3,
        };
        Add("B462,RJ85", bae); Add("B463,RJ1H", bae with { Length = 31, WingAt = 11.6, PaneTo = 22.8, Doors = [5.4, 23.6] }); Add("B461,RJ70", bae with { Length = 26.2, WingAt = 9.3, PaneTo = 18.2, Doors = [5.4, 18.8] });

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
        Add("DH8D", dash); Add("DH8C", dash with { Length = 25.7, Span = 27.4, WingAt = 10.6, EngineAt = 3.94, Nacelle = "-1.9 1.32 .05 .46,-1 1.5 -.05 .54,.1 1.6 -.05 .57,1.6 1.6 -.02 .57,2.8 1.45 .05 .52,3.6 1.05 .2 .38,4.1 .72 .42 .1", Blades = 4, PropWide = 3.96, PaneTo = 17.5, Doors = [4.7, 18.6] }); Add("DH8A,DH8B", dash with { Length = 22.25, Span = 25.9, WingAt = 8.7, EngineAt = 3.94, Nacelle = "-1.9 1.32 .05 .46,-1 1.5 -.05 .54,.1 1.6 -.05 .57,1.6 1.6 -.02 .57,2.8 1.45 .05 .52,3.6 1.05 .2 .38,4.1 .72 .42 .1", Blades = 4, PropWide = 3.96, PaneTo = 14.1, Doors = [4.7, 15.2] });
        var saab = prop with { Length = 19.7, Wide = 2.31, High = 2.31, NoseLong = 3.8, TailLong = 6.4, TailTip = 0.5, Span = 21.4, WingAt = 7.6, Root = 2.9, Mid = 2.3, Tip = 1.1, Sweep = 5, Rise = 7, WingY = -0.72, FinHigh = 4.4, FinRoot = 3.4, FinTip = 1.5, StabSpan = 9.3, StabUp = 0, EngineAt = 3.36, EngineWide = 0.95, EngineLong = 4.0, EngineAhead = 0.60, Blades = 4, PropWide = 3.35, PaneFrom = 4.8, PaneTo = 13.6, Doors = [3.8], PaneY = 0.3 };
        Add("JS41", saab with { Length = 19.25, Wide = 1.98, High = 1.98, Span = 18.4, StabUp = 0.35, PropWide = 2.9, Blades = 5 });
        Add("F50,F27", prop with { Length = 25.25, Wide = 2.7, High = 2.7, NoseLong = 4.6, Span = 29, WingAt = 9.8, Root = 3.4, Mid = 3.1, Tip = 1.4, Rise = 2.5, FinHigh = 5.2, FinRoot = 4.6, StabSpan = 9.75, StabUp = 0, EngineAt = 3.5, EngineLong = 5.2, PropWide = 3.66, PaneTo = 18.4, Doors = [4.6, 19.6] });
        Add("D328", atr with
        {
            Length = 21.22, Wide = 2.4, High = 2.5, TailLong = 8,
            Lines = new("0 -.84,.58 -.3,1.09 .15,1.73 .6,2.24 .91,3 1.13,3.65 1.24,4.2 1.25", "0 -.84,.2 -.96,.58 -1.04,1.35 -1.16,2.4 -1.21,3.5 -1.25", "0 0,.05 .18,.3 .45,.8 .74,1.5 .98,2.3 1.12,3.3 1.2",
                "0 .58,2.1 .85,4.5 1.1,7 1.25", "0 .5,.83 .29,2.1 -.05,4 -.45,6 -.96,7.9 -1.25", "0 .04,1 .3,2.1 .5,4 .83,6 1.1,8 1.2", 3, "2 .4 40 .36 36 .76 2 .84,46 .34 84 .3 76 .73 43 .77"),
            Span = 20.98, WingAt = 7.7, WingY = 1.15, Root = 2.4, Mid = 2.1, Tip = 1.1, EngineAt = 3.3, EngineLong = 3.8, PropWide = 3.6,
            Nacelle = "-1.87 1.2 .35 .4,-1.4 1.34 .32 .46,-.5 1.44 .36 .5,.6 1.44 .4 .5,1.6 1.32 .44 .46,2.3 1 .48 .36,2.9 .7 .6 .04", Belly = "-1.2 -.9 -1.05 .8,-.4 -.6 -1.4 1.3,.8 -.45 -1.6 1.5,2.6 -.5 -1.5 1.45,4.2 -.75 -1.25 1",
            FinHigh = 3.9, FinRoot = 3.4, FinTip = 1.6, FinSweep = 40, FinBack = 1.35, Ridge = 3.1, RidgeHigh = 1.1, StabSpan = 6.7, StabRoot = 1.6, StabTip = 1, StabSweep = 10, StabUp = 0.86, StabAt = 1, StabY = 4.3,
            Pitch = 0.826, PaneWide = 0.25, PaneHigh = 0.38, PaneFrom = 4.79, PaneTo = 13.87, Doors = [4], PaneY = 0.27,
        }); Add("J328", all["D328"] with { Form = PlaneForm.Regional, Power = Power.Fans, EngineAhead = 0.8, EngineWide = 1.1, EngineLong = 2.6 });

        // ---- Business jets ----
        var citation = new Airframe
        {
            Id = "", Form = PlaneForm.Business, Nose = NoseShape.Slim, Deck = Deck.Business, Length = 15.8, Wide = 1.76, High = 1.82, NoseLong = 4.0, TailLong = 5.2, TailTip = 0.35, Span = 17.2, WingAt = 7.0, Root = 3.0, Mid = 2.1, Tip = 0.9, Bend = 0.30, Sweep = 3, Rise = 4, End = WingEnd.Plain,
            FinHigh = 2.9, FinRoot = 3.4, FinTip = 1.5, FinSweep = 42, FinBack = 0.5, StabSpan = 6.5, StabRoot = 1.5, StabTip = 0.8, StabSweep = 14, StabUp = 0.30, Power = Power.TailFans, EngineWide = 0.98, EngineLong = 2.7, EngineAhead = 9.6,
            Pitch = 0.86, PaneWide = 0.34, PaneHigh = 0.38, PaneFrom = 5.4, PaneTo = 9.4, Doors = [4.4], PaneY = 0.26, Mixed = true,
        };
        // Each measured on a photo of it from the side.
        Add("C510", citation with // Citation Mustang
        {
            NoseLong = 3.03, TailLong = 3, Length = 12.37, Wide = 1.5, High = 1.52,
            Lines = new("0 -.302,.118 -.128,.396 -.003,1 .149,1.507 .267,2 .344,2.271 .51,2.549 .649,2.757 .705,3.035 .74,3.59 .76", "0 -.302,.083 -.476,.292 -.559,.569 -.622,1.021 -.684,1.785 -.74,2.826 -.76", "0 0,.06 .144,.2 .262,.5 .361,1 .457,1.5 .529,2 .575,2.5 .704,3 .75,3.6 .75,4.2 .75",
                "0 .288,.035 .378,.118 .497,.59 .635,2.188 .698,3.229 .76", "0 .205,.451 -.024,.938 -.198,1.562 -.441,2.257 -.628,3.16 -.76", "0 .048,.3 .259,1 .443,2 .622,3 .733,4 .75,5 .75,6 .75", 3.49, "2 .344 39 .135 31 .635 2 .677,47 .184 80 .253 73 .531 50 .566"),
            Span = 13.16, WingAt = 4.88, Root = 2.05, Mid = 1.75, Tip = 0.9, Sweep = 10, Rise = 4.5, WingY = -0.85, End = WingEnd.Plain,
            Belly = "-2 -0.65 -0.71 0.18,-1.7 -0.55 -0.77 0.46,-0.31 -0.42 -0.95 0.65,0.73 -0.27 -1 0.75,1.77 -0.19 -0.98 0.78,2.53 -0.23 -0.86 0.73,3.16 -0.38 -0.7 0.52,3.46 -0.46 -0.57 0.3",
            FinHigh = 1.61, FinRoot = 2.26, FinTip = 1.25, FinSweep = 53.16, FinBack = 0.03,
            StabSpan = 5.2, StabRoot = 1.25, StabTip = 0.65, StabSweep = 30.23, StabUp = 0.91, StabAt = 0.31, StabY = 2.09, StabRise = 3,
            EngineWide = 0.76, EngineLong = 1.83, EngineAhead = 6.8, EngineY = 0.43,
            Pitch = 0.66, PaneWide = 0.4, PaneHigh = 0.24, PaneY = 0.43, PaneFrom = 4.28, PaneTo = 6.26, Doors = [3.95], Row = "111 111",
        });
        Add("C525", citation with // CitationJet, CJ1 and M2
        {
            NoseLong = 3.17, TailLong = 3.24, Length = 12.98, Wide = 1.62, High = 1.66,
            Lines = new("0 -.424,.097 -.262,.407 -.124,.952 .014,1.372 .117,1.717 .221,2.062 .462,2.407 .703,2.683 .786,3.166 .821,3.855 .828", "0 -.424,.076 -.572,.407 -.71,.959 -.786,1.786 -.821,2.89 -.828", "0 0,.06 .147,.2 .251,.5 .36,1 .452,1.5 .522,2 .647,2.5 .784,3 .81,3.6 .81,4.2 .81",
                "0 .359,.069 .566,.607 .648,2.179 .807,3.021 .828", "0 .303,.676 .048,1.641 -.228,2.331 -.434,3.159 -.641,4.055 -.828", "0 .04,.3 .216,1 .373,2 .561,3 .704,4 .805,5 .81,6 .81", 3.46, "2 .276 44 .131 32 .69 2 .717,52 .221 81 .207 66 .621 44 .648"),
            Span = 14.3, WingAt = 4.63, Root = 2.25, Mid = 1.85, Tip = 0.95, Sweep = 4, Rise = 5, WingY = -0.86, End = WingEnd.Plain,
            Belly = "-1.9 -0.7 -0.77 0.19,-1.6 -0.6 -0.83 0.5,-1.05 -0.46 -0.96 0.7,-0.08 -0.29 -1.06 0.81,0.95 -0.21 -1.04 0.84,1.71 -0.25 -0.92 0.79,2.33 -0.41 -0.72 0.57,2.63 -0.5 -0.62 0.32",
            FinHigh = 1.78, FinRoot = 2.35, FinTip = 1.25, FinSweep = 49.55, FinBack = 0,
            StabSpan = 5.72, StabRoot = 1.25, StabTip = 0.65, StabSweep = 37.34, StabUp = 0.91, StabAt = 0.12, StabY = 2.28, StabRise = 3,
            EngineWide = 0.81, EngineLong = 1.86, EngineAhead = 6.82, EngineY = 0.49,
            Pitch = 0.51, PaneWide = 0.26, PaneHigh = 0.34, PaneY = 0.37, PaneFrom = 3.74, PaneTo = 5.79, Doors = [3.99], Row = "1111 1111",
        });
        Add("C25A", citation with // CJ2
        {
            NoseLong = 3.17, TailLong = 3, Length = 14.53, Wide = 1.62, High = 1.61,
            Lines = new("0 -.444,.105 -.29,.347 -.194,.992 0,1.556 .161,1.815 .258,2.121 .46,2.444 .661,2.806 .742,3.169 .782,3.895 .806", "0 -.444,.105 -.605,.387 -.677,.992 -.766,1.637 -.798,3.089 -.806", "0 0,.06 .128,.2 .24,.5 .329,1 .44,1.5 .521,2 .634,2.5 .767,3 .807,3.6 .81,4.2 .81",
                "0 .315,.097 .46,.903 .621,2.177 .75,4.129 .806", "0 .242,.903 -.065,1.952 -.427,2.677 -.653,3.323 -.806", "0 .043,.3 .195,1 .381,2 .599,3 .758,4 .808,5 .81,6 .81", 3.37, "2 .258 43 .202 23 .702 2 .685,51 .274 81 .274 66 .645 37 .677"),
            Span = 15.19, WingAt = 5.87, Root = 2.35, Mid = 1.95, Tip = 0.95, Sweep = 4, Rise = 5, WingY = -0.83, End = WingEnd.Plain,
            Belly = "-3 -0.69 -0.75 0.19,-2.7 -0.58 -0.81 0.5,-1.65 -0.44 -0.96 0.7,-0.36 -0.28 -1.08 0.81,1.09 -0.2 -1.12 0.84,2.22 -0.24 -1 0.79,2.94 -0.4 -0.76 0.57,3.24 -0.48 -0.6 0.32",
            FinHigh = 1.87, FinRoot = 2.38, FinTip = 1.39, FinSweep = 48.61, FinBack = 0.02,
            StabSpan = 6.3, StabRoot = 1.3, StabTip = 0.65, StabSweep = 35.1, StabUp = 0.89, StabAt = 0.18, StabY = 2.27, StabRise = 3,
            EngineWide = 0.8, EngineLong = 2.24, EngineAhead = 7.78, EngineY = 0.6,
            Pitch = 0.48, PaneWide = 0.27, PaneHigh = 0.31, PaneY = 0.43, PaneFrom = 3.67, PaneTo = 6.55, Doors = [3.91], Row = "111111 111111",
        });
        Add("C25B", citation with // CJ3
        {
            NoseLong = 2.97, TailLong = 3.24, Length = 15.59, Wide = 1.62, High = 1.59,
            Lines = new("0 -.427,.112 -.28,.388 -.168,1 -.013,1.595 .116,1.983 .237,2.284 .435,2.629 .668,2.974 .763,3.491 .797", "0 -.427,.112 -.616,.388 -.685,1.078 -.763,1.94 -.789,4.181 -.797", "0 0,.06 .129,.2 .252,.5 .339,1 .431,1.5 .494,2 .573,2.5 .727,3 .81,3.6 .81,4.2 .81",
                "0 .435,.103 .565,.948 .599,2.586 .72,4.655 .797", "0 .349,.086 .237,1.293 -.168,2.5 -.556,3.362 -.728,4.052 -.797", "0 .051,.3 .222,1 .357,2 .555,3 .712,4 .796,5 .81,6 .81", 3.35, "2 .237 40 .151 29 .668 2 .651,49 .237 81 .237 72 .608 43 .625"),
            Span = 16.26, WingAt = 6.59, Root = 2.5, Mid = 2.05, Tip = 0.95, Sweep = 4, Rise = 5, WingY = -0.86, End = WingEnd.Plain,
            Belly = "-2.37 -0.68 -0.74 0.19,-2.07 -0.57 -0.8 0.5,-0.69 -0.44 -0.91 0.7,0.43 -0.28 -1.04 0.81,1.55 -0.2 -1.08 0.84,2.5 -0.24 -0.95 0.79,3.28 -0.4 -0.76 0.57,3.58 -0.48 -0.6 0.32",
            FinHigh = 2.17, FinRoot = 2.75, FinTip = 1.49, FinSweep = 51.88, FinBack = 0,
            StabSpan = 6.3, StabRoot = 1.35, StabTip = 0.65, StabSweep = 26.74, StabUp = 0.94, StabAt = 0, StabY = 2.63, StabRise = 3,
            EngineWide = 0.85, EngineLong = 2.28, EngineAhead = 8.71, EngineY = 0.54,
            Pitch = 0.51, PaneWide = 0.27, PaneHigh = 0.33, PaneY = 0.39, PaneFrom = 3.71, PaneTo = 7.25, Doors = [3.94], Row = "1111111 1111111",
        });
        Add("C25C,C25M", citation with // CJ4
        {
            NoseLong = 2.95, TailLong = 3.45, Length = 16.26, Wide = 1.62, High = 1.62,
            Lines = new("0 -.437,.108 -.261,.423 -.135,1.009 .027,1.505 .117,1.91 .234,2.225 .45,2.586 .658,2.946 .766,3.486 .811", "0 -.437,.108 -.604,.514 -.676,1.054 -.73,2.045 -.784,2.676 -.811", "0 0,.06 .134,.2 .249,.5 .334,1 .428,1.5 .487,2 .584,2.5 .734,3 .809,3.6 .81,4.2 .81",
                "0 .387,.072 .505,1.153 .595,2.595 .703,5.207 .811", "0 .342,.883 -.018,2.324 -.514,3.405 -.721,4.306 -.811", "0 .04,.3 .165,1 .335,2 .541,3 .687,4 .772,5 .806,6 .81", 3.41, "2 .252 40 .144 36 .631 2 .631,43 .162 81 .162 69 .613 42 .631"),
            Span = 15.49, WingAt = 6.32, Root = 2.9, Mid = 2.3, Tip = 1.1, Sweep = 14, Rise = 5, WingY = -0.91, End = WingEnd.Plain,
            Belly = "-2.42 -0.69 -0.75 0.19,-2.12 -0.58 -0.83 0.5,-0.77 -0.45 -0.97 0.7,0.59 -0.28 -1.1 0.81,1.94 -0.2 -1.15 0.84,3.11 -0.24 -1.01 0.79,4.01 -0.41 -0.79 0.57,4.31 -0.49 -0.61 0.32",
            FinHigh = 2.2, FinRoot = 2.57, FinTip = 1.55, FinSweep = 50.36, FinBack = 0.16,
            StabSpan = 6.3, StabRoot = 1.4, StabTip = 0.7, StabSweep = 30.55, StabUp = 0.92, StabAt = 0.16, StabY = 2.59, StabRise = 3,
            EngineWide = 0.95, EngineLong = 2.61, EngineAhead = 9.07, EngineY = 0.45,
            Pitch = 0.53, PaneWide = 0.27, PaneHigh = 0.34, PaneY = 0.36, PaneFrom = 3.98, PaneTo = 7.68, Doors = [4.32, -8.29], Row = "0011111 1011111",
        });
        Add("C550,C55B,C551", citation with // Citation II and Bravo
        {
            NoseLong = 2.9, TailLong = 3.98, Length = 14.19, Wide = 1.63, High = 1.6,
            Lines = new("0 -.424,.1 -.32,.42 -.176,1.004 0,1.54 .144,1.98 .28,2.26 .52,2.58 .696,2.9 .784,3.46 .8", "0 -.424,.1 -.6,.42 -.704,.98 -.776,1.7 -.8,3.7 -.8", "0 0,.06 .122,.2 .233,.5 .342,1 .449,1.5 .523,2 .603,2.5 .765,3 .815,3.6 .815,4.2 .815",
                "0 .36,.176 .72,1.776 .8,5.776 .8", "0 .264,1.296 0,2.416 -.28,3.776 -.6,4.976 -.8", "0 .056,.3 .282,1 .372,2 .51,3 .629,4 .736,5 .815,6 .815", 3.28, "2 .24 42 .144 34 .656 2 .672,53 .176 81 .2 73 .664 46 .672"),
            Span = 15.9, WingAt = 6.02, Root = 2.7, Mid = 2.2, Tip = 1, Sweep = 1, Rise = 4, WingY = -0.75, End = WingEnd.Plain,
            Belly = "-1.82 -0.68 -0.74 0.2,-1.52 -0.58 -0.81 0.51,-0.72 -0.28 -0.85 0.81,0.48 -0.2 -0.9 0.85,1.68 -0.2 -0.87 0.85,2.48 -0.4 -0.77 0.57,2.78 -0.48 -0.6 0.33",
            FinHigh = 2.38, FinRoot = 2.29, FinTip = 1.04, FinSweep = 38.59, FinBack = -0.07, Ridge = 3.3, RidgeHigh = 0.55, RidgeBow = 1.7,
            StabSpan = 5.8, StabRoot = 1.5, StabTip = 0.75, StabSweep = 10, StabUp = 0.06, StabAt = 1.78, StabY = 0.72, StabRise = 9,
            EngineWide = 0.92, EngineLong = 2.18, EngineAhead = 7.84, EngineY = 0.3,
            Pitch = 0.51, PaneWide = 0.27, PaneHigh = 0.32, PaneY = 0.37, PaneFrom = 4.06, PaneTo = 7.13, Doors = [4.32], Row = "111111 111111",
        });
        Add("C500,C501", citation with // Citation I
        {
            NoseLong = 2.81, TailLong = 3.8, Length = 13.17, Wide = 1.63, High = 1.62,
            Lines = new("0 -.4,.107 -.285,.367 -.152,1.004 .033,1.552 .167,1.996 .293,2.256 .5,2.515 .7,2.811 .789,3.256 .811", "0 -.4,.107 -.559,.441 -.67,1.033 -.767,1.922 -.804,4.144 -.811", "0 0,.06 .112,.2 .227,.5 .34,1 .453,1.5 .523,2 .597,2.5 .775,3 .815,3.6 .815,4.2 .815",
                "0 .144,.163 .626,1.644 .737,5.348 .811", "0 -.1,.533 -.189,1.644 -.263,2.756 -.411,3.867 -.648,4.756 -.811", "0 .135,.3 .41,1 .47,2 .541,3 .625,4 .736,5 .812,6 .815", 3.32, "2 .33 42 .159 33 .7 2 .678,53 .196 81 .181 74 .7 44 .685"),
            Span = 14.35, WingAt = 5.22, Root = 2.5, Mid = 2, Tip = 0.95, Sweep = 1, Rise = 4, WingY = -0.74, End = WingEnd.Plain,
            Belly = "-1.67 -0.69 -0.75 0.2,-1.37 -0.58 -0.82 0.51,-0.48 -0.28 -0.88 0.81,0.78 -0.2 -0.91 0.85,1.89 -0.2 -0.86 0.85,2.48 -0.41 -0.77 0.57,2.78 -0.49 -0.61 0.33",
            FinHigh = 2.48, FinRoot = 2.29, FinTip = 1.07, FinSweep = 36.76, FinBack = -0.09, Ridge = 3.6, RidgeHigh = 0.6, RidgeBow = 1.7,
            StabSpan = 5.74, StabRoot = 1.45, StabTip = 0.75, StabSweep = 10, StabUp = 0.06, StabAt = 1.76, StabY = 0.81, StabRise = 9,
            EngineWide = 0.84, EngineLong = 1.87, EngineAhead = 6.72, EngineY = 0.3,
            Pitch = 0.52, PaneWide = 0.25, PaneHigh = 0.33, PaneY = 0.38, PaneFrom = 3.95, PaneTo = 6.03, Doors = [4.21], Row = "1111 1111",
        });
        Add("C560", citation with // Citation V, Ultra and Encore
        {
            NoseLong = 3.01, TailLong = 3.93, Length = 14.82, Wide = 1.63, High = 1.63,
            Lines = new("0 -.421,.116 -.219,.446 -.054,1 .112,1.603 .236,2.017 .335,2.306 .566,2.595 .748,3.008 .798,3.587 .814", "0 -.421,.116 -.632,.446 -.715,1 -.773,1.851 -.814,4.661 -.814", "0 0,.06 .148,.2 .293,.5 .397,1 .495,1.5 .555,2 .616,2.5 .776,3 .815,3.6 .815,4.2 .815",
                "0 .442,.074 .731,2.017 .814,4.909 .814", "0 .302,1.19 -.012,2.43 -.277,3.669 -.55,4.909 -.814", "0 .079,.3 .275,1 .382,2 .512,3 .618,4 .722,5 .815,6 .815", 3.3, "2 .335 41 .153 34 .69 2 .674,54 .178 81 .169 75 .674 43 .682"),
            Span = 15.9, WingAt = 6.15, Root = 3, Mid = 2.3, Tip = 1, Sweep = 2, Rise = 4, WingY = -0.73, End = WingEnd.Plain,
            Belly = "-1.62 -0.69 -0.76 0.2,-1.32 -0.59 -0.82 0.51,-0.66 -0.28 -0.88 0.81,0.58 -0.2 -0.93 0.85,1.82 -0.2 -0.89 0.85,2.81 -0.41 -0.79 0.57,3.11 -0.49 -0.61 0.33",
            FinHigh = 2.42, FinRoot = 2.29, FinTip = 1.14, FinSweep = 36.71, FinBack = -0.06, Ridge = 2.7, RidgeHigh = 0.58, RidgeBow = 1.7,
            StabSpan = 6.55, StabRoot = 1.5, StabTip = 0.75, StabSweep = 12, StabUp = 0.06, StabAt = 1.89, StabY = 0.86, StabRise = 9,
            EngineWide = 0.88, EngineLong = 1.98, EngineAhead = 8.38, EngineY = 0.35,
            Pitch = 0.52, PaneWide = 0.26, PaneHigh = 0.33, PaneY = 0.38, PaneFrom = 4.11, PaneTo = 7.74, Doors = [4.36], Row = "1111111 1111111",
        });
        Add("C56X", citation with // Excel and XLS
        {
            NoseLong = 3.24, TailLong = 4.3, Length = 15.67, Wide = 1.83, High = 1.88,
            Lines = new("0 -.482,.124 -.283,.407 -.177,1 .053,1.558 .221,1.823 .336,2.265 .646,2.708 .823,3.239 .912,3.947 .938", "0 -.482,.097 -.708,.496 -.814,1.115 -.876,2 -.903,3.062 -.938", "0 0,.06 .16,.2 .293,.5 .391,1 .508,1.5 .589,2 .711,2.5 .841,3 .904,3.6 .915,4.2 .915",
                "0 .496,.248 .867,2.018 .938,4.319 .938", "0 .425,.956 .027,2.018 -.283,3.08 -.593,4.673 -.903,5.381 -.938", "0 .041,.3 .295,1 .448,2 .606,3 .743,4 .838,5 .906,6 .915", 3.1, "2 .274 39 .248 40 .602 2 .619,40 .248 54 .248 64 .575 47 .584,64 .265 80 .274 80 .558 70 .575"),
            Span = 17.17, WingAt = 6.25, Root = 3.1, Mid = 2.4, Tip = 1.05, Sweep = 2, Rise = 4, WingY = -0.82, End = WingEnd.Plain,
            Belly = "-3.31 -0.8 -0.87 0.22,-3.01 -0.68 -0.94 0.57,-1.06 -0.52 -1.04 0.79,0.53 -0.33 -1.19 0.92,1.86 -0.23 -1.2 0.95,3.01 -0.28 -1.13 0.9,4.07 -0.47 -0.93 0.64,4.37 -0.56 -0.7 0.37",
            FinHigh = 2.34, FinRoot = 2.3, FinTip = 1.07, FinSweep = 37.98, FinBack = -0.09, Ridge = 2.2, RidgeHigh = 0.5, RidgeBow = 1.7,
            StabSpan = 6.8, StabRoot = 1.65, StabTip = 0.85, StabSweep = 14, StabUp = 0.06, StabAt = 1.93, StabY = 0.97, StabRise = 8,
            EngineWide = 1.02, EngineLong = 2.48, EngineAhead = 8.64, EngineY = 0.54,
            Pitch = 0.77, PaneWide = 0.25, PaneHigh = 0.35, PaneY = 0.42, PaneFrom = 4.61, PaneTo = 8.48, Doors = [4.25, -8.19], Row = "11111 11111",
        });
        Add("C680", citation with // Sovereign
        {
            NoseLong = 3.24, TailLong = 3.88, Length = 19.35, Wide = 1.85, High = 1.91,
            Lines = new("0 -.483,.129 -.333,.558 -.15,.987 -.011,1.631 .172,1.953 .279,2.328 .526,2.758 .794,3.24 .923,3.991 .955", "0 -.483,.182 -.655,.773 -.762,1.845 -.869,2.918 -.923,4.421 -.955", "0 0,.06 .094,.2 .226,.5 .321,1 .44,1.5 .53,2 .63,2.5 .784,3 .89,3.6 .925,4.2 .925",
                "0 .365,.075 .526,1.631 .74,3.777 .955", "0 .204,.129 .064,1.631 -.333,3.777 -.815,4.85 -.955", "0 .088,.3 .277,1 .414,2 .592,3 .744,4 .874,5 .925,6 .925", 3.4, "2 .258 34 .236 42 .655 2 .655,40 .268 54 .268 59 .601 45 .612,67 .268 82 .268 78 .569 70 .569"),
            Span = 19.3, WingAt = 8.28, Root = 3.9, Mid = 2.7, Tip = 1.15, Sweep = 15, Rise = 4, WingY = -0.85, End = WingEnd.Plain,
            Belly = "-4.16 -0.81 -0.89 0.22,-3.86 -0.69 -0.96 0.57,-1.93 -0.53 -1.07 0.8,-0.21 -0.33 -1.2 0.93,1.07 -0.24 -1.32 0.96,2.79 -0.24 -1.32 0.96,4.29 -0.29 -1.2 0.91,5.36 -0.48 -0.96 0.65,5.66 -0.57 -0.72 0.37",
            FinHigh = 3.09, FinRoot = 3.59, FinTip = 1.56, FinSweep = 41.87, FinBack = 0.04, Ridge = 0.6, RidgeHigh = 0.6, RidgeBow = 1.7,
            StabSpan = 8, StabRoot = 2.2, StabTip = 1, StabSweep = 30.05, StabUp = 0.22, StabAt = 2.38, StabY = 1.43, StabRise = 3,
            EngineWide = 1.26, EngineLong = 3.29, EngineAhead = 11.64, EngineY = 0.35,
            Pitch = 0.76, PaneWide = 0.28, PaneHigh = 0.38, PaneY = 0.42, PaneFrom = 4.2, PaneTo = 10.27, Doors = [4.5, -10.05], Row = "01111110 11111111",
        });
        Add("C68A", citation with // Latitude
        {
            NoseLong = 3.42, TailLong = 4.43, Length = 18.97, Wide = 2.13, High = 2.27,
            Lines = new("0 -.6,.124 -.393,.549 -.202,1.005 -.042,1.717 .202,2.035 .329,2.407 .648,2.884 .913,3.415 1.072,4.264 1.136", "0 -.6,.177 -.786,.655 -.86,1.823 -.966,3.097 -1.072,4.37 -1.136", "0 0,.06 .116,.2 .264,.5 .356,1 .47,1.5 .57,2 .674,2.5 .858,3 .98,3.6 1.05,4.2 1.065",
                "0 .541,.234 .648,2.357 .966,3.949 1.136", "0 .435,1.72 -.149,3.418 -.626,4.692 -.966,5.541 -1.136", "0 .058,.3 .167,1 .332,2 .553,3 .738,4 .907,5 1.017,6 1.065", 3.64, "2 .255 45 .255 52 .648 2 .669,46 .255 83 .308 80 .626 53 .669"),
            Span = 22.05, WingAt = 8.03, Root = 3.9, Mid = 2.8, Tip = 1.15, Sweep = 14, Rise = 4, WingY = -0.83, End = WingEnd.Sharklet, EndHigh = 0.95,
            Belly = "-3.96 -0.97 -1.06 0.26,-3.66 -0.82 -1.14 0.66,-1.96 -0.62 -1.25 0.92,0.16 -0.4 -1.43 1.06,2.07 -0.28 -1.5 1.11,3.66 -0.34 -1.37 1.04,4.72 -0.57 -1.09 0.75,5.02 -0.68 -0.85 0.43",
            FinHigh = 3.18, FinRoot = 3.7, FinTip = 1.55, FinSweep = 42.17, FinBack = 0.02, Ridge = 0.75, RidgeHigh = 0.3, RidgeBow = 1,
            StabSpan = 8.6, StabRoot = 2.3, StabTip = 1, StabSweep = 29.44, StabUp = 0.24, StabAt = 2.36, StabY = 1.62, StabRise = 3,
            EngineWide = 1.14, EngineLong = 3.26, EngineAhead = 11.41, EngineY = 0.35,
            Pitch = 0.63, PaneWide = 0.32, PaneHigh = 0.42, PaneY = 0.31, PaneFrom = 5.7, PaneTo = 8.87, Doors = [4.9, -9.52], Row = "11111 11111",
        });
        Add("C700", citation with // Longitude
        {
            NoseLong = 3.91, TailLong = 3.73, Length = 22.3, Wide = 2.13, High = 2.24,
            Lines = new("0 -.701,.127 -.488,.432 -.329,1.005 -.098,1.651 .146,2.017 .268,2.444 .61,2.871 .878,3.359 1.061,3.907 1.11,4.822 1.122", "0 -.701,.188 -.915,.92 -1.012,2.139 -1.061,3.724 -1.098,5.066 -1.122", "0 0,.06 .121,.2 .286,.5 .381,1 .507,1.5 .604,2 .691,2.5 .864,3 .988,3.6 1.059,4.2 1.065",
                "0 .305,.146 .488,1.61 .829,2.829 1.122", "0 .146,1 -.244,2.829 -.829,4.659 -1.122", "0 .086,.3 .253,1 .462,2 .72,3 .945,4 1.017,5 1.065,6 1.065", 3.84, "2 .268 43 .305 33 .732 2 .732,48 .329 83 .366 77 .707 37 .732"),
            Span = 21, WingAt = 8.18, Root = 4.8, Mid = 3.3, Tip = 1.2, Sweep = 27, Rise = 4, WingY = -0.92, End = WingEnd.Sharklet, EndHigh = 1.2,
            Belly = "-3.29 -0.95 -1.04 0.26,-2.99 -0.81 -1.13 0.66,-1.65 -0.62 -1.35 0.92,0.06 -0.39 -1.61 1.06,1.89 -0.28 -1.74 1.11,3.72 -0.34 -1.69 1.04,5.18 -0.56 -1.35 0.75,5.48 -0.67 -0.84 0.43",
            FinHigh = 2.83, FinRoot = 3.22, FinTip = 2.38, FinSweep = 41.62, FinBack = 0.15, Ridge = 1.2, RidgeHigh = 0.35, RidgeBow = 1,
            StabSpan = 8.3, StabRoot = 2.3, StabTip = 1, StabSweep = 46.03, StabUp = 0.86, StabAt = 0.7, StabY = 3.27, StabRise = 5,
            EngineWide = 1.24, EngineLong = 3.68, EngineAhead = 12.91, EngineY = 0.44,
            Pitch = 0.6, PaneWide = 0.3, PaneHigh = 0.44, PaneY = 0.37, PaneFrom = 6.05, PaneTo = 10.25, Doors = [5.1], Row = "1111111 1111111",
        });
        Add("C750", citation with // Citation X
        {
            NoseLong = 3.43, TailLong = 3.81, Length = 22.04, Wide = 1.95, High = 1.99,
            Lines = new("0 -.524,.12 -.295,.542 -.139,1 .066,1.627 .307,1.988 .488,2.349 .753,2.831 .934,3.434 .982,4.518 .994", "0 -.524,.241 -.741,1.024 -.837,2.108 -.898,3.313 -.958,4.518 -.994", "0 0,.06 .122,.2 .275,.5 .369,1 .507,1.5 .612,2 .733,2.5 .882,3 .952,3.6 .975,4.2 .975",
                "0 .488,.181 .584,2.349 .849,4.759 .994", "0 .367,1.145 .006,2.952 -.536,4.759 -.994", "0 .068,.3 .175,1 .329,2 .535,3 .716,4 .864,5 .975,6 .975", 3.48, "2 .247 40 .223 41 .693 2 .681,46 .247 58 .283 62 .633 47 .657,69 .283 83 .307 78 .608 70 .62"),
            Span = 19.38, WingAt = 6.93, Root = 5.2, Mid = 3.2, Tip = 1.1, Sweep = 38, Rise = 3, WingY = -0.78, End = WingEnd.Plain,
            Belly = "-2.95 -0.84 -0.92 0.23,-2.65 -0.72 -1 0.6,-1.2 -0.55 -1.3 0.84,0.6 -0.35 -1.5 0.97,2.41 -0.25 -1.47 1.01,4.22 -0.3 -1.26 0.96,5.42 -0.5 -0.9 0.68,5.72 -0.6 -0.75 0.39",
            FinHigh = 2.9, FinRoot = 3.27, FinTip = 2.34, FinSweep = 48.34, FinBack = -0.02,
            StabSpan = 7.95, StabRoot = 2.5, StabTip = 1.1, StabSweep = 49.06, StabUp = 0.74, StabAt = 0.06, StabY = 2.84, StabRise = 2,
            EngineWide = 1.3, EngineLong = 4.52, EngineAhead = 10.72, EngineY = 0.84,
            Pitch = 0.71, PaneWide = 0.25, PaneHigh = 0.36, PaneY = 0.46, PaneFrom = 4.25, PaneTo = 9.19, Doors = [4.6], Row = "0111111 1111111",
        });
        Add("C650", citation with // Citation III, VI and VII
        {
            NoseLong = 2.97, TailLong = 3.96, Length = 16.9, Wide = 1.83, High = 1.89,
            Lines = new("0 -.5,.121 -.29,.542 -.15,1.009 -.009,1.477 .159,1.738 .299,2.084 .551,2.505 .766,2.972 .897,3.533 .944", "0 -.5,.168 -.729,1.009 -.776,2.131 -.85,3.439 -.925,4.187 -.944", "0 0,.06 .13,.2 .285,.5 .344,1 .432,1.5 .534,2 .694,2.5 .826,3 .896,3.6 .915,4.2 .915",
                "0 .411,.093 .505,1.215 .598,2.617 .832,4.019 .944", "0 .318,1.215 -.15,2.617 -.57,4.019 -.832,4.953 -.944", "0 .053,.3 .169,1 .331,2 .554,3 .737,4 .861,5 .915,6 .915", 3.3, "2 .327 37 .252 38 .673 2 .682,41 .299 55 .299 57 .626 44 .645,67 .318 82 .327 79 .579 71 .598"),
            Span = 16.31, WingAt = 5.73, Root = 2.9, Mid = 2.2, Tip = 0.9, Sweep = 27, Rise = 3, WingY = -0.85, End = WingEnd.Plain,
            Belly = "-2.03 -0.8 -0.88 0.22,-1.73 -0.68 -0.95 0.57,-0.42 -0.33 -1.12 0.92,0.98 -0.24 -1.18 0.95,2.38 -0.24 -1.14 0.95,3.79 -0.47 -0.93 0.64,4.09 -0.57 -0.71 0.37",
            FinHigh = 2.56, FinRoot = 2.52, FinTip = 1.71, FinSweep = 37.02, FinBack = -0.05, Ridge = 0.75, RidgeHigh = 0.25, RidgeBow = 1,
            StabSpan = 5.6, StabRoot = 1.8, StabTip = 0.85, StabSweep = 41.67, StabUp = 0.85, StabAt = 0.37, StabY = 2.78, StabRise = 3,
            EngineWide = 1.02, EngineLong = 2.73, EngineAhead = 8.75, EngineY = 0.53,
            Pitch = 0.65, PaneWide = 0.25, PaneHigh = 0.34, PaneY = 0.46, PaneFrom = 4.02, PaneTo = 7.94, Doors = [4.41], Row = "011111 111111",
        });
        Add("HDJT", citation with // HondaJet
        {
            NoseLong = 2.75, TailLong = 3, EngineAt = 1.42, Length = 12.99, Wide = 1.52, High = 1.71,
            Lines = new("0 -.46,.138 -.355,.5 -.196,1.007 -.014,1.442 .13,1.804 .275,2.094 .529,2.42 .746,2.746 .833,3.181 .855", "0 -.46,.21 -.558,.645 -.688,1.225 -.812,2.022 -.855,2.964 -.855", "0 0,.06 .054,.2 .139,.5 .249,1 .383,1.5 .483,2 .614,2.5 .741,3 .76,3.6 .76,4.2 .76",
                "0 .457,.072 .587,.87 .674,2.319 .783,3.406 .855", "0 .312,.29 .13,.87 -.087,1.957 -.558,2.681 -.855", "0 .073,.3 .23,1 .381,2 .6,3 .749,4 .76,5 .76,6 .76", 3.58, "2 .239 32 .29 29 .674 2 .623,39 .254 57 .297 77 .601 39 .659"),
            Span = 12.12, WingAt = 5.61, Root = 2, Mid = 1.6, Tip = 0.8, Sweep = 7, Rise = 5, WingY = -0.86, End = WingEnd.Canted, EndHigh = 0.75,
            Belly = "-3.16 -0.73 -0.8 0.18,-2.86 -0.62 -0.86 0.47,-1.85 -0.47 -1 0.65,-0.83 -0.3 -1.13 0.76,0.62 -0.21 -1.18 0.79,1.7 -0.26 -1.07 0.74,2.64 -0.43 -0.78 0.53,2.94 -0.51 -0.64 0.3",
            FinHigh = 2.23, FinRoot = 2.47, FinTip = 1.36, FinSweep = 49.54, FinBack = -0.03, Ridge = 0.7, RidgeHigh = 0.3, RidgeBow = 1.7,
            StabSpan = 5, StabRoot = 1, StabTip = 0.55, StabSweep = 37.61, StabUp = 0.74, StabAt = 0.16, StabY = 2.34, StabRise = 1,
            EngineWide = 0.83, EngineLong = 2.03, EngineAhead = 7.38, EngineY = 0.18,
            Pitch = 0.7, PaneWide = 0.26, PaneHigh = 0.35, PaneY = 0.37, PaneFrom = 4.39, PaneTo = 6.49, Doors = [3.98], Row = "111 111",
        });
        // Measured on photos the same way. Where only one side was seen, the other has as many windows.
        Add("LJ45,LJ75", citation with // Learjet 45 and 75
        {
            NoseLong = 3.43, TailLong = 4.27, Strakes = [13.4, -0.05, 2.2, 0.6], Length = 17.68, Wide = 1.75, High = 1.73,
            Lines = new("0 -.578,.141 -.431,.484 -.265,.975 -.088,1.563 .108,2.004 .245,2.298 .471,2.641 .667,2.984 .804,3.425 .853,4.112 .863", "0 -.578,.19 -.686,.778 -.784,1.661 -.833,3.131 -.863,5.582 -.863", "0 0,.06 .077,.2 .193,.5 .3,1 .423,1.5 .519,2 .601,2.5 .764,3 .866,3.6 .875,4.2 .875",
                "0 .49,.637 .549,2.206 .765,3.676 .853,5.147 .863", "0 .294,1.225 .029,2.206 -.118,3.186 -.333,4.167 -.608,5.343 -.863", "0 .111,.3 .16,1 .28,2 .433,3 .573,4 .725,5 .839,6 .875", 3.58, "2 .245 37 .245 37 .637 2 .618,40 .245 82 .275 79 .608 40 .647"),
            Span = 14.56, WingAt = 7.84, Root = 2.7, Mid = 2, Tip = 0.9, Sweep = 17, Rise = 3, WingY = -0.78, End = WingEnd.Canted, EndHigh = 0.9,
            Belly = "-1.57 -0.73 -0.8 0.21,-1.27 -0.62 -0.87 0.54,-0.49 -0.47 -0.98 0.75,0.29 -0.3 -1.03 0.88,1.18 -0.22 -1.05 0.91,2.25 -0.22 -0.99 0.91,3.14 -0.26 -0.76 0.86,4.12 -0.43 -0.47 0.61,4.42 -0.52 -0.65 0.35",
            FinHigh = 1.94, FinRoot = 2.21, FinTip = 1.55, FinSweep = 41.19, FinBack = 0.22,
            StabSpan = 5.2, StabRoot = 1.7, StabTip = 0.7, StabSweep = 38.14, StabUp = 0.8, StabAt = 0.64, StabY = 2.14, StabRise = 3,
            EngineWide = 0.79, EngineLong = 2.64, EngineAhead = 10.15, EngineY = 0.55,
            Pitch = 0.56, PaneWide = 0.25, PaneHigh = 0.37, PaneY = 0.35, PaneFrom = 4.57, PaneTo = 9.05, Doors = [4.23, -7.74], Row = "11111111 11111111",
        });
        Add("LJ60,LJ55", citation with // Learjet 60
        {
            NoseLong = 3.76, TailLong = 4.91, Strakes = [14.05, 0.1, 2.3, 0.6], Length = 17.88, Wide = 1.96, High = 1.93,
            Lines = new("0 -.639,.146 -.5,.591 -.322,1.185 -.094,1.779 .114,2.126 .233,2.522 .51,2.868 .728,3.264 .876,3.759 .946,4.452 .965", "0 -.639,.195 -.777,.789 -.856,1.68 -.926,2.67 -.965,5.641 -.965", "0 0,.06 .081,.2 .205,.5 .295,1 .426,1.5 .536,2 .633,2.5 .785,3 .916,3.6 .98,4.2 .98",
                "0 .668,1.485 .728,3.465 .896,4.95 .965", "0 .5,.99 .252,2.178 -.025,3.465 -.292,4.752 -.639,6.139 -.965", "0 .097,.3 .143,1 .25,2 .401,3 .55,4 .701,5 .85,6.439 .98", 3.98, "2 .223 30 .223 29 .698 2 .708,33 .223 82 .401 80 .688 32 .698"),
            Span = 13.35, WingAt = 8.12, Root = 3, Mid = 2.1, Tip = 0.95, Sweep = 17, Rise = 3, WingY = -0.71, End = WingEnd.Canted, EndHigh = 0.8,
            Belly = "-1.39 -0.82 -0.9 0.24,-1.09 -0.7 -0.97 0.61,-0.5 -0.53 -1 0.84,0.5 -0.34 -1.04 0.98,1.49 -0.24 -1.04 1.02,2.28 -0.24 -1 1.02,2.97 -0.29 -0.89 0.96,3.76 -0.48 -0.64 0.69,4.06 -0.58 -0.72 0.39",
            FinHigh = 2.17, FinRoot = 3.08, FinTip = 1.41, FinSweep = 43.51, FinBack = -0.14,
            StabSpan = 4.5, StabRoot = 1.5, StabTip = 0.7, StabSweep = 33.97, StabUp = 0.86, StabAt = 0.81, StabY = 2.55, StabRise = 3,
            EngineWide = 1.01, EngineLong = 2.97, EngineAhead = 10.59, EngineY = 0.76,
            Pitch = 0.7, PaneWide = 0.28, PaneHigh = 0.37, PaneY = 0.27, PaneFrom = 4.36, PaneTo = 8.58, Doors = [4.48, -8.22], Row = "011111 111111",
        });
        Add("LJ31", citation with // Learjet 31
        {
            NoseLong = 2.88, TailLong = 4.46, Strakes = [12, 0, 1.6, 0.5], Length = 14.83, Wide = 1.6, High = 1.54,
            Lines = new("0 -.545,.196 -.405,.609 -.256,1.105 -.091,1.642 .107,1.89 .298,2.179 .521,2.51 .669,2.882 .744,3.419 .769", "0 -.545,.279 -.669,.857 -.736,1.766 -.769,4.659 -.769", "0 0,.06 .059,.2 .163,.5 .259,1 .374,1.5 .475,2 .638,2.5 .769,3 .8,3.6 .8,4.2 .8",
                "0 .529,1.446 .628,3.099 .752,4.339 .769", "0 .421,.95 .174,1.86 -.033,3.099 -.306,4.339 -.57,5.579 -.769", "0 .064,.3 .119,1 .241,2 .396,3 .546,4 .663,5 .754,6 .8", 3.24, "2 .165 37 .165 34 .628 2 .645,39 .174 79 .314 77 .57 38 .628"),
            Span = 13.35, WingAt = 6.35, Root = 2.7, Mid = 2, Tip = 0.95, Sweep = 13, Rise = 3, WingY = -0.63, End = WingEnd.Canted, EndHigh = 0.9,
            Belly = "-0.67 -0.65 -0.71 0.19,-0.37 -0.55 -0.77 0.5,0.37 -0.42 -0.79 0.69,1.2 -0.27 -0.79 0.8,2.02 -0.19 -0.76 0.83,2.85 -0.19 -0.64 0.83,3.68 -0.23 -0.48 0.78,4.09 -0.38 -0.34 0.56,4.39 -0.46 -0.58 0.32",
            FinHigh = 1.66, FinRoot = 2.64, FinTip = 1.46, FinSweep = 39.99, FinBack = -0,
            StabSpan = 4.5, StabRoot = 1.25, StabTip = 0.65, StabSweep = 38.09, StabUp = 0.81, StabAt = 1.07, StabY = 1.93, StabRise = 4,
            EngineWide = 0.81, EngineLong = 2.36, EngineAhead = 8.09, EngineY = 0.58,
            Pitch = 0.6, PaneWide = 0.22, PaneHigh = 0.31, PaneY = 0.36, PaneFrom = 3.68, PaneTo = 7.28, Doors = [3.91, -6.34], Row = "011111 111111",
        });
        Add("LJ35", citation with // Learjet 35
        {
            NoseLong = 2.88, TailLong = 4.44, Length = 14.83, Wide = 1.6, High = 1.55,
            Lines = new("0 -.558,.155 -.405,.526 -.24,1.022 -.074,1.642 .091,1.89 .314,2.179 .529,2.51 .686,2.882 .752,3.419 .777", "0 -.558,.196 -.678,.774 -.744,1.766 -.777,4.659 -.777", "0 0,.06 .077,.2 .198,.5 .291,1 .399,1.5 .474,2 .642,2.5 .773,3 .8,3.6 .8,4.2 .8",
                "0 .512,1.835 .711,3.488 .777,4.727 .777", "0 .421,1.008 .215,2.248 -.033,3.488 -.322,4.314 -.529,5.554 -.777", "0 .054,.3 .106,1 .222,2 .376,3 .509,4 .639,5 .746,6 .8", 3.22, "2 .132 39 .132 42 .587 2 .612,40 .149 81 .314 77 .562 44 .603"),
            Span = 12.04, WingAt = 6.23, Root = 2.75, Mid = 2.1, Tip = 1.55, Sweep = 13, Rise = 2.5, WingY = -0.63, End = WingEnd.Tank, EndHigh = 4.4,
            Belly = "-0.55 -0.66 -0.72 0.19,-0.25 -0.56 -0.78 0.5,0.5 -0.43 -0.8 0.69,1.32 -0.27 -0.8 0.8,2.15 -0.19 -0.77 0.83,2.98 -0.19 -0.65 0.83,3.8 -0.23 -0.45 0.78,4.21 -0.39 -0.34 0.56,4.51 -0.47 -0.58 0.32",
            FinHigh = 1.67, FinRoot = 2.66, FinTip = 1.45, FinSweep = 39.99, FinBack = -0.04,
            StabSpan = 4.5, StabRoot = 1.25, StabTip = 0.65, StabSweep = 31.73, StabUp = 0.81, StabAt = 1.09, StabY = 1.97, StabRise = 3,
            EngineWide = 0.8, EngineLong = 2.41, EngineAhead = 8.11, EngineY = 0.49,
            Pitch = 0.62, PaneWide = 0.22, PaneHigh = 0.31, PaneY = 0.3, PaneFrom = 3.56, PaneTo = 7.28, Doors = [3.95, -6.34], Row = "011111 111111",
        });
        Add("E55P", citation with // Phenom 300
        {
            NoseLong = 3.18, TailLong = 3.53, Keel = [12.6, -0.2, 1.5, 0.25], Length = 15.64, Wide = 1.73, High = 1.76,
            Lines = new("0 -.696,.135 -.548,.483 -.374,1.004 -.148,1.613 .104,1.943 .243,2.309 .522,2.7 .722,3.178 .835,3.874 .878", "0 -.696,.222 -.8,.743 -.852,2.309 -.878,4.396 -.878", "0 0,.06 .073,.2 .182,.5 .283,1 .407,1.5 .51,2 .62,2.5 .771,3 .846,3.6 .865,4.2 .865",
                "0 .348,.113 .504,1.635 .696,3.374 .878", "0 .174,.243 0,1.2 -.261,2.504 -.522,3.809 -.809,4.417 -.878", "0 .096,.3 .284,1 .421,2 .581,3 .73,4 .843,5 .865,6 .865", 3.54, "2 .243 30 .252 22 .67 2 .678,42 .304 79 .357 78 .635 34 .67"),
            Span = 16.2, WingAt = 6.22, Root = 2.6, Mid = 2, Tip = 0.9, Sweep = 24, Rise = 3, WingY = -0.81, End = WingEnd.Canted, EndHigh = 0.9,
            Belly = "-2.13 -0.75 -0.82 0.21,-1.83 -0.63 -0.88 0.54,-0.96 -0.48 -1.05 0.74,0 -0.31 -1.27 0.86,1.22 -0.22 -1.44 0.9,2.17 -0.22 -1.4 0.9,3.04 -0.26 -1.25 0.85,4.17 -0.44 -0.94 0.61,4.47 -0.53 -0.66 0.35",
            FinHigh = 2.29, FinRoot = 2.38, FinTip = 1.78, FinSweep = 32.6, FinBack = 0.15, Ridge = 1.8, RidgeHigh = 0.5, RidgeBow = 1,
            StabSpan = 6, StabRoot = 1.5, StabTip = 0.8, StabSweep = 24.67, StabUp = 0.92, StabAt = 0.85, StabY = 2.76, StabRise = 3,
            EngineWide = 0.97, EngineLong = 2.5, EngineAhead = 9.38, EngineY = 0.6,
            Pitch = 0.35, PaneWide = 0.3, PaneHigh = 0.35, PaneY = 0.41, PaneFrom = 4.48, PaneTo = 8.68, Doors = [4.63, -7.46], Row = "001010101001 101010101001",
        });
        Add("E50P", citation with // Phenom 100
        {
            NoseLong = 3.27, TailLong = 3, Length = 12.82, Wide = 1.6, High = 1.65,
            Lines = new("0 -.618,.129 -.489,.486 -.296,.986 -.104,1.557 .111,1.843 .204,2.129 .418,2.414 .632,2.771 .754,3.271 .811,3.843 .825", "0 -.618,.2 -.761,.771 -.804,1.843 -.825,3.7 -.825", "0 0,.06 .077,.2 .197,.5 .292,1 .398,1.5 .491,2 .599,2.5 .747,3 .797,3.6 .8,4.2 .8",
                "0 .275,.086 .418,1.229 .596,2.443 .811", "0 .132,.229 -.082,1.014 -.296,1.943 -.475,3.014 -.725,3.514 -.825", "0 .078,.3 .283,1 .428,2 .601,3 .746,4 .793,5 .793,6 .8", 3.31, "2 .204 29 .225 31 .611 2 .625,42 .282 78 .368 78 .568 41 .611"),
            Span = 12.3, WingAt = 5.2, Root = 2.2, Mid = 1.7, Tip = 0.85, Sweep = 6, Rise = 3, WingY = -0.94, End = WingEnd.Plain,
            Belly = "-1.8 -0.7 -0.77 0.19,-1.5 -0.59 -0.83 0.5,-0.93 -0.45 -0.94 0.69,-0.21 -0.29 -1.09 0.8,0.57 -0.21 -1.22 0.83,1.14 -0.21 -1.19 0.83,1.86 -0.25 -1.02 0.78,2.57 -0.41 -0.84 0.56,2.87 -0.49 -0.62 0.32",
            FinHigh = 1.81, FinRoot = 1.94, FinTip = 1.34, FinSweep = 39.59, FinBack = 0.11, Ridge = 2.2, RidgeHigh = 0.5, RidgeBow = 1,
            StabSpan = 5.3, StabRoot = 1.5, StabTip = 0.75, StabSweep = 28.95, StabUp = 0.98, StabAt = 0.62, StabY = 2.33, StabRise = 1,
            EngineWide = 0.71, EngineLong = 1.94, EngineAhead = 6.97, EngineY = 0.45,
            Pitch = 0.58, PaneWide = 0.3, PaneHigh = 0.3, PaneY = 0.31, PaneFrom = 4.1, PaneTo = 6.41, Doors = [3.72], Row = "1111 1111",
        });
        Add("CL30", citation with // Challenger 300
        {
            NoseLong = 3.84, TailLong = 4.2, Length = 20.92, Wide = 2.19, High = 2.32,
            Lines = new("0 -.592,.217 -.356,.734 -.046,1.309 .218,1.597 .356,1.999 .701,2.459 .931,3.148 1.103,3.838 1.161,4.872 1.161", "0 -.592,.275 -.793,.849 -.908,1.999 -1.069,3.148 -1.138,4.872 -1.161", "0 0,.06 .083,.2 .231,.5 .379,1 .548,1.5 .686,2 .887,2.5 1.001,3 1.065,3.6 1.095,4.2 1.095",
                "0 .356,.08 .494,1.575 .644,3.874 .989,5.598 1.138", "0 .069,1.575 -.276,2.954 -.621,4.448 -.966,5.253 -1.161", "0 .15,.3 .261,1 .368,2 .534,3 .718,4 .888,5 1.034,6 1.095", 3.14, "2 .368 38 .379 39 .759 2 .759,43 .425 83 .494 80 .782 45 .782"),
            Span = 19.46, WingAt = 7.63, Root = 4.6, Mid = 3, Tip = 1.1, Sweep = 28, Rise = 3, WingY = -1, End = WingEnd.Canted, EndHigh = 1,
            Belly = "-3.06 -0.99 -1.08 0.26,-2.76 -0.84 -1.14 0.68,-1.72 -0.64 -1.26 0.94,-0.57 -0.41 -1.41 1.09,0.8 -0.29 -1.51 1.14,2.41 -0.29 -1.55 1.14,4.14 -0.35 -1.46 1.07,5.63 -0.58 -1.2 0.77,5.93 -0.7 -0.87 0.44",
            FinHigh = 2.88, FinRoot = 3.3, FinTip = 2.51, FinSweep = 44.71, FinBack = 0.29, Ridge = 1.1, RidgeHigh = 0.2, RidgeBow = 1,
            StabSpan = 7.7, StabRoot = 2.4, StabTip = 1.1, StabSweep = 30.6, StabUp = 0.8, StabAt = 0.89, StabY = 2.98, StabRise = 1,
            EngineWide = 1.32, EngineLong = 3.68, EngineAhead = 12.29, EngineY = 0.39,
            Pitch = 0.82, PaneWide = 0.28, PaneHigh = 0.38, PaneY = 0.28, PaneFrom = 5, PaneTo = 10.72, Doors = [4.04, -9.49], Row = "1111110 0111111",
        });
        Add("CL60,CL65", citation with // Challenger 600 series
        {
            NoseLong = 4.07, TailLong = 4.97, Length = 20.86, Wide = 2.69, High = 2.69,
            Lines = new("0 -.785,.275 -.529,.734 -.206,1.194 .096,1.597 .347,1.941 .68,2.344 .952,2.918 1.173,3.493 1.304,4.068 1.344,6.597 1.324", "0 -.785,.39 -.962,1.194 -1.163,1.999 -1.294,3.148 -1.344,5.447 -1.344", "0 0,.06 .072,.2 .199,.5 .393,1 .633,1.5 .835,2 1.073,2.5 1.214,3 1.303,3.6 1.345,4.2 1.345",
                "0 .398,.172 .519,1.264 .75,3.333 1.103,5.632 1.304", "0 .277,1.264 -.005,2.759 -.458,4.483 -.911,6.207 -1.314", "0 .071,.3 .186,1 .344,2 .577,3 .806,4 .989,5 1.15,6.507 1.345", 4.22, "2 .317 31 .448 36 .8 2 .78,39 .478 85 .478 77 .901 37 .851"),
            Span = 19.6, WingAt = 7.8, Root = 4.6, Mid = 3, Tip = 1.25, Sweep = 27, Rise = 2.5, WingY = -0.79, End = WingEnd.Canted, EndHigh = 1.1,
            Belly = "-2.43 -1.14 -1.25 0.32,-2.13 -0.97 -1.35 0.83,-0.98 -0.74 -1.52 1.16,0.17 -0.47 -1.65 1.34,1.67 -0.34 -1.72 1.4,3.39 -0.34 -1.67 1.4,4.54 -0.4 -1.52 1.32,5.69 -0.67 -1.17 0.94,5.99 -0.81 -1.01 0.54",
            FinHigh = 2.77, FinRoot = 3.13, FinTip = 2.05, FinSweep = 39.32, FinBack = 0.75,
            StabSpan = 8.5, StabRoot = 2.3, StabTip = 1.1, StabSweep = 36.43, StabUp = 0.92, StabAt = 1.26, StabY = 3.39, StabRise = 3,
            EngineWide = 1.39, EngineLong = 3.85, EngineAhead = 11.65, EngineY = 0.89,
            Pitch = 0.73, PaneWide = 0.3, PaneHigh = 0.38, PaneY = 0.53, PaneFrom = 5.37, PaneTo = 11.19, Doors = [5.48, -8.64], Row = "01111111 11111111",
        });
        Add("G280", citation with // Gulfstream G280
        {
            Oval = true, NoseLong = 3.74, TailLong = 4.07, Length = 20.3, Wide = 2.18, High = 2.25,
            Lines = new("0 -.725,.262 -.483,.824 -.112,1.161 .112,1.666 .281,2.06 .562,2.509 .843,3.071 1.045,3.745 1.124,5.318 1.124", "0 -.725,.262 -.899,.824 -1.011,2.509 -1.09,4.419 -1.124", "0 0,.06 .076,.2 .211,.5 .372,1 .57,1.5 .684,2 .827,2.5 .975,3 1.057,3.6 1.09,4.2 1.09",
                "0 .562,.146 .73,1.719 .899,3.742 1.09", "0 .225,1.494 -.225,3.18 -.618,4.865 -1.067,5.09 -1.124", "0 .18,.3 .317,1 .456,2 .633,3 .787,4 .942,5 1.064,6 1.09", 3.6, "2 .315 36 .337 37 .708 2 .685,47 .371 83 .382 81 .764 45 .73"),
            Span = 19.2, WingAt = 7.96, Root = 4.4, Mid = 3, Tip = 1.1, Sweep = 34, Rise = 3, WingY = -0.85, End = WingEnd.Sharklet, EndHigh = 1.3,
            Belly = "-3.73 -0.96 -1.04 0.26,-3.43 -0.81 -1.13 0.68,-2.19 -0.62 -1.21 0.94,-0.84 -0.39 -1.3 1.09,0.73 -0.28 -1.41 1.13,2.42 -0.28 -1.47 1.13,3.88 -0.34 -1.39 1.07,5.11 -0.56 -1.09 0.76,5.41 -0.67 -0.84 0.44",
            FinHigh = 3.05, FinRoot = 3.29, FinTip = 1.9, FinSweep = 39.92, FinBack = 0.02, Ridge = 0.8, RidgeHigh = 0.2, RidgeBow = 1,
            StabSpan = 6.7, StabRoot = 2.2, StabTip = 1, StabSweep = 32.72, StabUp = 0.82, StabAt = 0.82, StabY = 3.37, StabRise = 4,
            EngineWide = 1.29, EngineLong = 3.65, EngineAhead = 12.62, EngineY = 0.37,
            Pitch = 0.74, PaneWide = 0.34, PaneHigh = 0.39, PaneY = 0.27, PaneFrom = 3.93, PaneTo = 11.33, Doors = [3.91, -9.48], Row = "0111111111 1111111111",
        });
        Add("GALX", citation with // Gulfstream G200
        {
            Oval = true, NoseLong = 3.76, TailLong = 4.6, Length = 18.97, Wide = 2.18, High = 2.28,
            Lines = new("0 -.719,.221 -.464,.742 -.151,1.262 .13,1.679 .297,2.044 .609,2.512 .839,3.137 1.026,3.762 1.12,4.908 1.141", "0 -.719,.325 -.88,.846 -1.005,1.783 -1.078,3.346 -1.13,4.388 -1.141", "0 0,.06 .077,.2 .215,.5 .37,1 .554,1.5 .681,2 .847,2.5 .966,3 1.038,3.6 1.09,4.2 1.09",
                "0 .526,.125 .714,1.583 .839,3.667 1.068,5.229 1.13", "0 .339,1.062 .005,2.625 -.359,4.187 -.776,5.75 -1.141", "0 .102,.3 .25,1 .385,2 .544,3 .71,4 .874,5 1.001,6.05 1.09", 3.53, "2 .318 30 .339 32 .745 2 .734,47 .339 83 .339 81 .745 45 .745"),
            Span = 17.7, WingAt = 7.62, Root = 4.2, Mid = 2.9, Tip = 1.1, Sweep = 34, Rise = 3, WingY = -0.84, End = WingEnd.Canted, EndHigh = 0.6,
            Belly = "-3.43 -0.97 -1.06 0.26,-3.13 -0.82 -1.15 0.68,-2.08 -0.63 -1.25 0.94,-0.83 -0.4 -1.35 1.09,0.42 -0.29 -1.46 1.13,1.98 -0.29 -1.51 1.13,3.33 -0.34 -1.41 1.07,4.69 -0.57 -1.12 0.76,4.99 -0.68 -0.86 0.44",
            FinHigh = 3.12, FinRoot = 2.61, FinTip = 1.06, FinSweep = 37.89, FinBack = 0.27, Ridge = 1, RidgeHigh = 0.2, RidgeBow = 1,
            StabSpan = 6.9, StabRoot = 1.75, StabTip = 0.9, StabSweep = 31.81, StabUp = 0.26, StabAt = 1.95, StabY = 1.65, StabRise = 3,
            EngineWide = 1.2, EngineLong = 3.18, EngineAhead = 12.72, EngineY = 0.34,
            Pitch = 0.76, PaneWide = 0.3, PaneHigh = 0.36, PaneY = 0.26, PaneFrom = 4.59, PaneTo = 9.91, Doors = [4.09], Row = "1111111 1111111",
        });
        Add("G150", citation with // Gulfstream G150
        {
            Oval = true, NoseLong = 3.51, TailLong = 4.78, Length = 17.3, Wide = 1.75, High = 1.91,
            Lines = new("0 -.719,.271 -.529,.748 -.271,1.319 .014,1.795 .186,2.129 .462,2.462 .681,2.938 .871,3.51 .938,4.652 .957", "0 -.719,.462 -.843,1.414 -.91,2.748 -.948,4.462 -.957", "0 0,.06 .046,.2 .127,.5 .256,1 .396,1.5 .51,2 .635,2.5 .781,3 .858,3.6 .875,4.2 .875",
                "0 .633,.267 .776,1.981 .824,4.362 .938", "0 .49,.552 .252,1.981 .062,2.933 -.033,4.076 -.319,5.314 -.7,5.981 -.957", "0 .074,.3 .205,1 .292,2 .366,3 .437,4 .571,5 .712,6.281 .875", 3.47, "2 .186 29 .205 31 .662 2 .662,39 .271 79 .233 79 .662 35 .662"),
            Span = 16.94, WingAt = 6.7, Root = 3.6, Mid = 2.5, Tip = 1, Sweep = 30, Rise = 2, WingY = -0.86, End = WingEnd.Canted, EndHigh = 0.8,
            Belly = "-1.97 -0.81 -0.89 0.21,-1.67 -0.69 -0.96 0.54,-0.9 -0.53 -1.01 0.75,0.05 -0.34 -1.1 0.88,1.1 -0.24 -1.16 0.91,2.05 -0.24 -1.13 0.91,3 -0.29 -1.01 0.86,3.95 -0.48 -0.7 0.61,4.25 -0.57 -0.72 0.35",
            FinHigh = 2.71, FinRoot = 2.36, FinTip = 0.87, FinSweep = 38.88, FinBack = 0.14,
            StabSpan = 6.4, StabRoot = 1.8, StabTip = 0.9, StabSweep = 34.28, StabUp = 0.16, StabAt = 1.68, StabY = 1.19, StabRise = 3,
            EngineWide = 0.88, EngineLong = 2.69, EngineAhead = 11.59, EngineY = 0.74,
            Pitch = 0.69, PaneWide = 0.29, PaneHigh = 0.33, PaneY = 0.23, PaneFrom = 4.41, PaneTo = 7.84, Doors = [3.95, -7.5], Row = "11111 11111",
        });
        Add("E550", citation with // Legacy 500 and Praetor 600
        {
            NoseLong = 3.9, TailLong = 3.39, Length = 20.74, Wide = 2.24, High = 2.2,
            Lines = new("0 -.705,.268 -.42,.836 -.136,1.348 .125,1.745 .284,2.086 .58,2.541 .886,3.109 1.057,3.905 1.102,5.382 1.091", "0 -.705,.382 -.898,1.177 -1.011,2.541 -1.08,4.7 -1.102", "0 0,.06 .078,.2 .217,.5 .383,1 .55,1.5 .688,2 .85,2.5 1.023,3 1.1,3.6 1.12,4.2 1.12",
                "0 .545,.091 .659,1.739 .83,3.443 1.057", "0 .375,.489 -.023,1.739 -.364,3.443 -.818,4.239 -1.102", "0 .098,.3 .299,1 .486,2 .677,3 .874,4 1.057,5 1.098,6 1.12", 3.37, "2 .261 39 .284 40 .716 2 .716,44 .33 84 .318 82 .716 48 .739"),
            Span = 20.25, WingAt = 7.26, Root = 4.4, Mid = 3, Tip = 1.1, Sweep = 28, Rise = 3, WingY = -0.95, End = WingEnd.Sharklet, EndHigh = 1.2,
            Belly = "-2.74 -0.94 -1.03 0.27,-2.44 -0.79 -1.11 0.69,-1.19 -0.61 -1.3 0.96,0.17 -0.39 -1.54 1.12,1.53 -0.28 -1.65 1.16,3.24 -0.28 -1.7 1.16,4.94 -0.33 -1.47 1.1,6.42 -0.55 -1.02 0.78,6.72 -0.66 -0.83 0.45",
            FinHigh = 2.75, FinRoot = 3.46, FinTip = 2.09, FinSweep = 44.54, FinBack = 0.42, Ridge = 0.8, RidgeHigh = 0.15, RidgeBow = 1,
            StabSpan = 7.4, StabRoot = 2.3, StabTip = 1, StabSweep = 37.02, StabUp = 0.9, StabAt = 0.89, StabY = 3.33, StabRise = 4,
            EngineWide = 1.22, EngineLong = 3.59, EngineAhead = 12.45, EngineY = 0.55,
            Pitch = 0.38, PaneWide = 0.32, PaneHigh = 0.36, PaneY = 0.33, PaneFrom = 5.32, PaneTo = 10.63, Doors = [4.55], Row = "10101010101001 10101010101001",
        });
        Add("GLF6,GA8C", citation with // Gulfstream G650 and G800
        {
            Oval = true, NoseLong = 4.7, TailLong = 5.91, Length = 30.41, Wide = 2.6, High = 2.5,
            Lines = new("0 -.625,.367 -.35,1.2 .033,1.867 .367,2.45 .783,3.033 1.067,3.7 1.2,4.7 1.25,8.033 1.25", "0 -.625,.7 -.883,1.867 -1.083,3.867 -1.183,7.2 -1.25", "0 0,.06 .061,.2 .17,.5 .35,1 .544,1.5 .712,2 .884,2.5 1.061,3 1.185,3.6 1.258,4.2 1.3",
                "0 .45,2.883 .867,6.217 1.233", "0 .233,2.05 -.333,3.717 -.667,6.217 -1.133,7.383 -1.25", "0 .127,.3 .197,1 .355,2 .575,3 .751,4 .906,5 1.055,7.683 1.3", 3.72, "2 .4 36 .417 37 .8 2 .783,42 .417 69 .45 82 .817 46 .8"),
            Span = 30.35, WingAt = 9.45, Root = 7.6, Mid = 4.8, Tip = 1.5, Sweep = 36, Rise = 3, WingY = -0.91, End = WingEnd.Sharklet, EndHigh = 1.6,
            Belly = "-2.22 -1.06 -1.16 0.31,-1.92 -0.9 -1.25 0.81,-0.75 -0.69 -1.47 1.12,0.92 -0.44 -1.69 1.3,3.25 -0.31 -1.84 1.35,5.58 -0.31 -1.77 1.35,7.75 -0.38 -1.5 1.27,9.42 -0.62 -1.14 0.91,9.72 -0.75 -0.94 0.52",
            FinHigh = 3.77, FinRoot = 3.82, FinTip = 2.72, FinSweep = 34.78, FinBack = 0.09, Ridge = 0.8, RidgeHigh = 0.25, RidgeBow = 1.7,
            StabSpan = 10.8, StabRoot = 3.2, StabTip = 1.4, StabSweep = 41.17, StabUp = 0.79, StabAt = 1.52, StabY = 3.7, StabRise = 3.5,
            EngineWide = 1.83, EngineLong = 5.97, EngineAhead = 18.23, EngineY = 0.62,
            Pitch = 1.31, PaneWide = 0.68, PaneHigh = 0.47, PaneY = 0.23, PaneFrom = 5.71, PaneTo = 16.17, Doors = [4.75, -11.58], Row = "11111111 11111111",
        });
        Add("GLF5", citation with // Gulfstream V and G550
        {
            Oval = true, NoseLong = 3.73, TailLong = 5.03, Length = 29.39, Wide = 2.39, High = 2.4,
            Lines = new("0 -.621,.506 -.25,1.313 .153,1.845 .427,2.361 .831,2.926 1.073,3.732 1.169,6.152 1.202", "0 -.621,.668 -.976,1.474 -1.089,3.732 -1.185,6.958 -1.202", "0 0,.06 .065,.2 .18,.5 .392,1 .588,1.5 .742,2 .89,2.5 1.053,3 1.146,3.6 1.189,4.2 1.195",
                "0 .395,2.258 .718,5.161 1.121", "0 .202,1.935 -.331,4.355 -.815,6.29 -1.137", "0 .109,.3 .175,1 .326,2 .532,3 .698,4 .862,5 1.013,6.59 1.195", 3.37, "2 .427 44 .46 45 .831 2 .815,49 .476 83 .476 81 .863 53 .863"),
            Span = 28.5, WingAt = 10.99, Root = 6.6, Mid = 4.2, Tip = 1.35, Sweep = 31, Rise = 3, WingY = -0.85, End = WingEnd.Canted, EndHigh = 1.4,
            Belly = "-1.91 -1.02 -1.12 0.29,-1.61 -0.87 -1.21 0.74,-0.32 -0.66 -1.42 1.03,0.97 -0.42 -1.58 1.2,2.58 -0.3 -1.66 1.24,4.19 -0.3 -1.61 1.24,5.65 -0.36 -1.38 1.17,7.42 -0.6 -0.98 0.84,7.72 -0.72 -0.9 0.48",
            FinHigh = 3.6, FinRoot = 4.02, FinTip = 2.74, FinSweep = 35.34, FinBack = 0.06, Ridge = 0.6, RidgeHigh = 0.2, RidgeBow = 1.7,
            StabSpan = 10.72, StabRoot = 3, StabTip = 1.35, StabSweep = 40.49, StabUp = 0.85, StabAt = 1.45, StabY = 3.73, StabRise = 5,
            EngineWide = 1.52, EngineLong = 4.81, EngineAhead = 17.88, EngineY = 0.96,
            Pitch = 1.21, PaneWide = 0.65, PaneHigh = 0.45, PaneY = 0.28, PaneFrom = 5.88, PaneTo = 14.38, Doors = [5.02], Row = "1111111 1111111",
        });
        Add("GLF4", citation with // Gulfstream IV and G450
        {
            Oval = true, NoseLong = 3.28, TailLong = 5.37, Length = 27.23, Wide = 2.39, High = 2.36,
            Lines = new("0 -.597,.446 -.269,1.193 .09,1.685 .328,2.163 .731,2.685 1.03,3.282 1.149,4.476 1.179", "0 -.597,.596 -.91,1.491 -1.09,3.431 -1.179,8.954 -1.179", "0 0,.06 .066,.2 .182,.5 .39,1 .582,1.5 .748,2 .926,2.5 1.087,3 1.172,3.6 1.195,4.2 1.195",
                "0 .388,2.239 .776,5.224 1.104,7.463 1.179", "0 .179,1.791 -.313,3.731 -.687,5.97 -1.09,6.716 -1.179", "0 .12,.3 .192,1 .355,2 .573,3 .731,4 .878,5 1.019,7.016 1.195", 3.24, "2 .328 43 .373 47 .731 2 .716,49 .373 84 .373 82 .761 56 .761"),
            Span = 23.72, WingAt = 9.52, Root = 5.6, Mid = 3.6, Tip = 1.5, Sweep = 31, Rise = 3, WingY = -0.9, End = WingEnd.Canted, EndHigh = 1.1,
            Belly = "-0.72 -1 -1.1 0.29,-0.42 -0.85 -1.18 0.74,0.63 -0.65 -1.38 1.03,1.82 -0.41 -1.54 1.2,3.16 -0.29 -1.62 1.24,4.51 -0.29 -1.56 1.24,6 -0.35 -1.29 1.17,7.49 -0.59 -1.06 0.84,7.79 -0.71 -0.88 0.48",
            FinHigh = 3.63, FinRoot = 4.36, FinTip = 2.67, FinSweep = 41.46, FinBack = 0.02, Ridge = 1.2, RidgeHigh = 0.25, RidgeBow = 1.7,
            StabSpan = 9.75, StabRoot = 2.6, StabTip = 1.2, StabSweep = 37.49, StabUp = 0.86, StabAt = 1.19, StabY = 3.87, StabRise = 4,
            EngineWide = 1.7, EngineLong = 5.34, EngineAhead = 14.51, EngineY = 0.66,
            Pitch = 1.23, PaneWide = 0.64, PaneHigh = 0.45, PaneY = 0.13, PaneFrom = 5.73, PaneTo = 13.11, Doors = [4.83], Row = "111111 111111",
        });
        Add("GA6C", citation with // Gulfstream G600
        {
            Oval = true, NoseLong = 3.73, TailLong = 6.45, Length = 29.29, Wide = 2.5, High = 2.45,
            Lines = new("0 -.565,.506 -.242,1.313 .129,1.845 .403,2.361 .806,2.926 1.081,3.732 1.194,6.152 1.226", "0 -.565,.668 -.887,1.635 -1.048,3.732 -1.177,6.152 -1.226", "0 0,.06 .06,.2 .167,.5 .363,1 .558,1.5 .72,2 .885,2.5 1.061,3 1.173,3.6 1.227,4.2 1.25",
                "0 .484,2.903 .839,6.129 1.194", "0 .242,1.613 -.29,3.71 -.726,6.935 -1.129,8.065 -1.226", "0 .138,.3 .211,1 .377,2 .583,3 .748,4 .893,5 1.009,8.365 1.25", 3.79, "2 .419 37 .452 43 .806 2 .79,42 .468 71 .468 82 .823 49 .806"),
            Span = 28.96, WingAt = 9.22, Root = 7, Mid = 4.5, Tip = 1.45, Sweep = 36, Rise = 3, WingY = -0.92, End = WingEnd.Sharklet, EndHigh = 1.55,
            Belly = "-3.2 -1.04 -1.14 0.3,-2.9 -0.88 -1.23 0.78,-1.45 -0.67 -1.46 1.07,0.16 -0.43 -1.65 1.25,2.1 -0.31 -1.78 1.3,4.35 -0.31 -1.75 1.3,6.61 -0.37 -1.54 1.23,8.23 -0.61 -1.17 0.88,8.53 -0.74 -0.92 0.5",
            FinHigh = 3.88, FinRoot = 4.28, FinTip = 2.71, FinSweep = 38.1, FinBack = -0.06, Ridge = 0.4, RidgeHigh = 0.15, RidgeBow = 1.7,
            StabSpan = 10.4, StabRoot = 3, StabTip = 1.35, StabSweep = 38.62, StabUp = 0.79, StabAt = 1.29, StabY = 3.79, StabRise = 2,
            EngineWide = 1.77, EngineLong = 5.73, EngineAhead = 17.44, EngineY = 0.73,
            Pitch = 1.31, PaneWide = 0.66, PaneHigh = 0.45, PaneY = 0.24, PaneFrom = 6.61, PaneTo = 15.76, Doors = [4.54, -11.2], Row = "1111111 1111111",
        });
        Add("GLEX,GL6T", citation with // Global Express, 6000 and 6500
        {
            NoseLong = 3.28, TailLong = 5.8, Length = 30.3, Wide = 2.69, High = 2.63,
            Lines = new("0 -.667,.367 -.3,1.033 .133,1.617 .467,2.033 .8,2.617 1.117,3.283 1.283,4.033 1.317", "0 -.667,.7 -.967,1.867 -1.183,3.867 -1.267,6.867 -1.317", "0 0,.06 .075,.2 .208,.5 .427,1 .67,1.5 .858,2 1.068,2.5 1.206,3 1.287,3.6 1.336,4.2 1.345",
                "0 .3,1.917 .583,4.417 .967,6.917 1.283", "0 .033,1.917 -.367,3.583 -.7,6.083 -1.167,7.25 -1.317", "0 .153,.3 .21,1 .342,2 .526,3 .704,4 .878,5 1.038,7.55 1.345", 3.44, "2 .5 44 .533 50 .867 2 .833,50 .533 83 .533 83 .883 58 .883"),
            Span = 28.65, WingAt = 10.53, Root = 7, Mid = 4.4, Tip = 1.3, Sweep = 35, Rise = 3, WingY = -0.78, End = WingEnd.Canted, EndHigh = 1.35,
            Belly = "-2.97 -1.12 -1.22 0.32,-2.67 -0.95 -1.32 0.83,-1.17 -0.72 -1.54 1.16,0.5 -0.46 -1.75 1.34,2.5 -0.33 -1.89 1.4,4.67 -0.33 -1.92 1.4,6.67 -0.39 -1.64 1.32,8.5 -0.66 -1.25 0.94,8.8 -0.79 -0.99 0.54",
            FinHigh = 3.88, FinRoot = 4.59, FinTip = 2.85, FinSweep = 47.78, FinBack = 0.94, Ridge = 0.6, RidgeHigh = 0.12, RidgeBow = 1.7,
            StabSpan = 9.7, StabRoot = 3.2, StabTip = 1.2, StabSweep = 45.85, StabUp = 0.81, StabAt = 1.58, StabY = 3.88, StabRise = 5,
            EngineWide = 1.7, EngineLong = 5.08, EngineAhead = 18.2, EngineY = 0.72,
            Pitch = 0.81, PaneWide = 0.38, PaneHigh = 0.4, PaneY = 0.4, PaneFrom = 5.25, PaneTo = 15.73, Doors = [4.55], Row = "1111111111111 1111111111111",
        });
        Add("GL5T", citation with // Global 5000 and 5500
        {
            NoseLong = 3.17, TailLong = 5.65, Length = 29.5, Wide = 2.69, High = 2.63,
            Lines = new("0 -.645,.345 -.282,.99 .121,1.635 .395,2.039 .766,2.603 1.089,3.168 1.25,3.894 1.315", "0 -.645,.668 -1.008,1.797 -1.202,3.732 -1.266,7.442 -1.315", "0 0,.06 .082,.2 .228,.5 .462,1 .699,1.5 .846,2 1.059,2.5 1.204,3 1.289,3.6 1.337,4.2 1.345",
                "0 .363,1.903 .605,4.323 1.008,6.742 1.282", "0 .105,1.903 -.363,3.516 -.685,5.935 -1.121,7.065 -1.315", "0 .148,.3 .209,1 .347,2 .539,3 .724,4 .902,5 1.056,7.365 1.345", 3.38, "2 .427 46 .427 52 .766 2 .75,53 .427 84 .427 83 .782 60 .782"),
            Span = 28.65, WingAt = 10.02, Root = 7, Mid = 4.4, Tip = 1.3, Sweep = 35, Rise = 3, WingY = -0.8, End = WingEnd.Canted, EndHigh = 1.35,
            Belly = "-2.72 -1.12 -1.22 0.32,-2.42 -0.95 -1.32 0.83,-0.97 -0.72 -1.55 1.16,0.65 -0.46 -1.74 1.34,2.58 -0.33 -1.84 1.4,4.68 -0.33 -1.82 1.4,6.61 -0.39 -1.61 1.32,8.39 -0.66 -1.25 0.94,8.69 -0.79 -0.99 0.54",
            FinHigh = 3.96, FinRoot = 4.62, FinTip = 2.81, FinSweep = 47.89, FinBack = 0.95, Ridge = 0.6, RidgeHigh = 0.12, RidgeBow = 1.7,
            StabSpan = 9.7, StabRoot = 3.2, StabTip = 1.2, StabSweep = 45.98, StabUp = 0.83, StabAt = 1.61, StabY = 4.07, StabRise = 1,
            EngineWide = 1.76, EngineLong = 5.06, EngineAhead = 17.41, EngineY = 0.52,
            Pitch = 0.81, PaneWide = 0.35, PaneHigh = 0.4, PaneY = 0.31, PaneFrom = 6.04, PaneTo = 14.94, Doors = [4.51], Row = "11111111111 11111111111",
        });
        Add("F2TH", citation with // Falcon 2000
        {
            Oval = true, NoseLong = 4.03, TailLong = 4.67, Length = 20.23, Wide = 2.5, High = 2.46,
            Lines = new("0 -.622,.256 -.339,.811 -.028,1.478 .217,1.811 .361,2.2 .694,2.644 .95,3.256 1.128,4.033 1.217,5.256 1.228", "0 -.622,.367 -.839,1.144 -1.006,2.478 -1.161,4.367 -1.228", "0 0,.06 .085,.2 .237,.5 .42,1 .602,1.5 .73,2 .899,2.5 1.084,3 1.176,3.6 1.236,4.2 1.25",
                "0 .661,.611 .806,2.833 1.139,4.5 1.217", "0 .472,.611 .139,1.722 -.272,3.389 -.717,5.278 -1.139,5.833 -1.228", "0 .109,.3 .235,1 .466,2 .713,3 .911,4 1.051,5 1.171,6.133 1.25", 3.62, "2 .35 31 .372 35 .728 2 .728,34 .394 49 .417 53 .75 37 .739,56 .439 84 .439 74 .772 57 .761"),
            Span = 21.38, WingAt = 8.59, Root = 5, Mid = 3.4, Tip = 1.2, Sweep = 31, Rise = 3, WingY = -0.66, End = WingEnd.Sharklet, EndHigh = 1.4,
            Belly = "-4.3 -1.04 -1.14 0.3,-4 -0.88 -1.23 0.78,-2.67 -0.68 -1.31 1.07,-1.33 -0.43 -1.37 1.25,0 -0.31 -1.42 1.3,1.44 -0.31 -1.4 1.3,2.67 -0.37 -1.31 1.23,3.89 -0.61 -1.17 0.88,4.19 -0.74 -0.92 0.5",
            FinHigh = 3.24, FinRoot = 3.39, FinTip = 1, FinSweep = 42.76, FinBack = 0.82, Ridge = 0.5, RidgeHigh = 0.15, RidgeBow = 1.7,
            StabSpan = 7.7, StabRoot = 2.05, StabTip = 0.9, StabSweep = 46.74, StabUp = 0.23, StabAt = 2.78, StabY = 1.81, StabRise = 1,
            EngineWide = 1.28, EngineLong = 3.53, EngineAhead = 12.83, EngineY = 0.67,
            Pitch = 0.49, PaneWide = 0.27, PaneHigh = 0.33, PaneY = 0.36, PaneFrom = 5.76, PaneTo = 10.2, Doors = [4.48], Row = "111111111 111111111",
        });
        Add("F900", citation with // Falcon 900
        {
            Oval = true, NoseLong = 4.03, TailLong = 4.87, Engines = 3, Duct = [12.17, 2.22, 1.25, 17.03], Length = 20.21, Wide = 2.5, High = 2.43,
            Lines = new("0 -.561,.256 -.283,.811 .028,1.478 .272,1.867 .417,2.2 .717,2.7 .972,3.256 1.117,4.033 1.206,5.256 1.217", "0 -.561,.367 -.806,1.144 -.972,2.478 -1.139,4.367 -1.194,7.478 -1.217", "0 0,.06 .088,.2 .246,.5 .436,1 .618,1.5 .747,2 .9,2.5 1.084,3 1.172,3.6 1.228,4.2 1.25",
                "0 .639,.2 .806,1.533 1.028,3.311 1.139,4.978 1.206", "0 .361,.533 .083,2.2 -.306,3.533 -.694,4.978 -1.028,6.089 -1.217", "0 .159,.3 .34,1 .519,2 .697,3 .868,4 1.022,5 1.154,6.389 1.25", 3.52, "2 .328 35 .361 36 .728 2 .728,37 .361 53 .383 54 .739 41 .728,61 .383 84 .383 77 .728 61 .728"),
            Span = 19.3, WingAt = 8.64, Root = 5, Mid = 3.4, Tip = 1.2, Sweep = 33, Rise = 1, WingY = -0.73, End = WingEnd.Plain,
            Belly = "-2.13 -1.03 -1.13 0.3,-1.83 -0.88 -1.22 0.78,-0.94 -0.67 -1.31 1.07,-0.06 -0.43 -1.38 1.25,1.06 -0.3 -1.4 1.3,2.17 -0.3 -1.33 1.3,3.28 -0.36 -1.22 1.23,4.28 -0.61 -1.14 0.88,4.58 -0.73 -0.91 0.5",
            FinHigh = 3.67, FinRoot = 3.44, FinTip = 1.09, FinSweep = 42.89, FinBack = 1.17,
            StabSpan = 7.74, StabRoot = 2, StabTip = 0.9, StabSweep = 43.57, StabUp = 0.28, StabAt = 2.87, StabY = 2.08, StabRise = 1,
            EngineWide = 1.02, EngineLong = 3.22, EngineAhead = 12.81, EngineY = 0.48,
            Pitch = 0.5, PaneWide = 0.24, PaneHigh = 0.33, PaneY = 0.28, PaneFrom = 5.66, PaneTo = 11.64, Doors = [4.37], Row = "111111111111 111111111111",
        });
        Add("FA7X", citation with // Falcon 7X
        {
            Oval = true, NoseLong = 3.75, TailLong = 4.71, Engines = 3, Duct = [14.13, 2.26, 1.26, 19.57], Length = 23.19, Wide = 2.5, High = 2.47,
            Lines = new("0 -.639,.333 -.297,.966 .057,1.599 .209,2.042 .373,2.485 .715,2.991 1.006,3.751 1.171,4.763 1.234", "0 -.639,.333 -.854,1.219 -1.019,2.865 -1.158,5.396 -1.234", "0 0,.06 .084,.2 .233,.5 .427,1 .613,1.5 .704,2 .808,2.5 .998,3 1.143,3.6 1.209,4.2 1.25",
                "0 .816,.57 1.006,3.101 1.133,5.633 1.196", "0 .665,.823 .247,2.089 -.196,3.734 -.639,5 -1.019,5.886 -1.234", "0 .088,.3 .224,1 .45,2 .651,3 .813,4 .962,5 1.12,6.186 1.25", 3.59, "2 .373 37 .411 36 .741 2 .715,49 .411 84 .411 81 .741 53 .741"),
            Span = 26.21, WingAt = 9.19, Root = 6.4, Mid = 4, Tip = 1.3, Sweep = 34, Rise = 2, WingY = -0.72, End = WingEnd.Sharklet, EndHigh = 1.4,
            Belly = "-3.72 -1.05 -1.15 0.3,-3.42 -0.89 -1.24 0.78,-2.15 -0.68 -1.34 1.07,-0.63 -0.43 -1.42 1.25,0.89 -0.31 -1.47 1.3,2.53 -0.31 -1.47 1.3,4.18 -0.37 -1.37 1.23,5.7 -0.62 -1.19 0.88,6 -0.74 -0.93 0.5",
            FinHigh = 3.67, FinRoot = 3.63, FinTip = 0.95, FinSweep = 40.06, FinBack = 0.61,
            StabSpan = 8.4, StabRoot = 2.25, StabTip = 1, StabSweep = 46.78, StabUp = 0.28, StabAt = 2.72, StabY = 2.06, StabRise = 1,
            EngineWide = 1.18, EngineLong = 3.13, EngineAhead = 15.24, EngineY = 0.58,
            Pitch = 0.52, PaneWide = 0.3, PaneHigh = 0.38, PaneY = 0.35, PaneFrom = 6.28, PaneTo = 13.56, Doors = [4.29, -10.79], Row = "11111111111111 11111111111111",
        });
        Add("FA50", citation with // Falcon 50
        {
            Oval = true, NoseLong = 3.58, TailLong = 4.67, Engines = 3, Duct = [10.72, 1.95, 1.03, 16.13], Length = 18.52, Wide = 1.86, High = 1.98,
            Lines = new("0 -.5,.261 -.224,.72 .031,1.231 .184,1.537 .286,1.894 .592,2.251 .796,2.863 .929,3.578 .98,4.802 .99", "0 -.5,.414 -.704,1.129 -.827,2.251 -.939,4.802 -.99", "0 0,.06 .07,.2 .196,.5 .357,1 .494,1.5 .592,2 .777,2.5 .872,3 .913,3.6 .93,4.2 .93",
                "0 .541,.122 .663,1.245 .745,3.286 .898,5.327 .98", "0 .184,.224 .031,1.755 -.327,3.286 -.684,4.816 -.908,5.837 -.99", "0 .183,.3 .329,1 .429,2 .571,3 .712,4 .811,5 .89,6.137 .93", 3.06, "2 .235 25 .255 24 .602 2 .602,28 .255 45 .276 43 .602 28 .602,49 .276 82 .276 80 .602 50 .602"),
            Span = 18.86, WingAt = 7.1, Root = 4.7, Mid = 3.2, Tip = 1.2, Sweep = 32, Rise = 1, WingY = -0.72, End = WingEnd.Plain,
            Belly = "-1.98 -0.84 -0.92 0.22,-1.68 -0.71 -0.99 0.58,-0.77 -0.54 -1.06 0.8,0.26 -0.35 -1.13 0.93,1.28 -0.25 -1.17 0.97,2.3 -0.25 -1.14 0.97,3.32 -0.3 -1.05 0.91,4.13 -0.49 -0.94 0.65,4.43 -0.59 -0.74 0.37",
            FinHigh = 3.71, FinRoot = 3.51, FinTip = 1.16, FinSweep = 42.97, FinBack = 1,
            StabSpan = 7.74, StabRoot = 1.95, StabTip = 0.9, StabSweep = 40.87, StabUp = 0.29, StabAt = 2.93, StabY = 1.87, StabRise = 1,
            EngineWide = 0.89, EngineLong = 2.86, EngineAhead = 10.87, EngineY = 0.22,
            Pitch = 0.61, PaneWide = 0.33, PaneHigh = 0.39, PaneY = 0.37, PaneFrom = 5.1, PaneTo = 9.38, Doors = [3.96, -8.47], Row = "1111111 1111111",
        });
        Add("H25B", citation with // Hawker 800 and 900
        {
            NoseLong = 3.06, TailLong = 3, Length = 15.6, Wide = 1.93, High = 1.97,
            Lines = new("0 -.457,.217 -.272,.648 -.039,1.166 .159,1.553 .263,1.855 .478,2.2 .711,2.631 .909,3.062 .97,4.01 .987", "0 -.457,.217 -.599,.821 -.772,1.855 -.927,2.976 -.978,4.183 -.987", "0 0,.06 .072,.2 .199,.5 .338,1 .502,1.5 .609,2 .784,2.5 .912,3 .965,3.6 .965,4.2 .965",
                "0 .047,.491 .263,1.784 .608,3.078 .866,4.371 .978", "0 -.082,.922 -.513,1.784 -.772,2.647 -.987", "0 .072,.3 .212,1 .474,2 .732,3 .902,4 .946,5 .961,6 .965", 3.35, "2 .263 32 .289 27 .694 2 .72,42 .349 61 .349 52 .694 36 .694,65 .349 82 .349 78 .711 57 .711"),
            Span = 15.66, WingAt = 6.34, Root = 3.6, Mid = 2.6, Tip = 1, Sweep = 22, Rise = 3, WingY = -0.91, End = WingEnd.Canted, EndHigh = 0.9,
            Belly = "-2.37 -0.84 -0.92 0.23,-2.07 -0.71 -0.99 0.6,-1.29 -0.54 -1.12 0.83,-0.43 -0.35 -1.28 0.96,0.52 -0.25 -1.34 1,1.55 -0.25 -1.36 1,2.67 -0.3 -1.34 0.95,3.97 -0.49 -1.08 0.68,4.27 -0.59 -0.74 0.39",
            FinHigh = 2.58, FinRoot = 3.51, FinTip = 1.17, FinSweep = 56.93, FinBack = -0.35, Ridge = 2, RidgeHigh = 0.3, RidgeBow = 1,
            StabSpan = 6.1, StabRoot = 1.85, StabTip = 0.9, StabSweep = 35.07, StabUp = 0.63, StabAt = 0.49, StabY = 2.07, StabRise = 1,
            EngineWide = 1.02, EngineLong = 3.23, EngineAhead = 9.4, EngineY = -0,
            Pitch = 0.56, PaneWide = 0.23, PaneHigh = 0.33, PaneY = 0.31, PaneFrom = 5.04, PaneTo = 8.39, Doors = [3.95, -6.99], Row = "111111 111111",
        });
        Add("BE40", citation with // Beechjet and Hawker 400
        {
            Oval = true, NoseLong = 2.98, TailLong = 4.13, Length = 14.76, Wide = 1.68, High = 1.8,
            Lines = new("0 -.516,.274 -.303,.766 -.098,1.257 .082,1.667 .27,1.872 .352,2.159 .557,2.528 .762,2.979 .877,3.634 .902", "0 -.516,.356 -.672,1.011 -.77,2.159 -.869,3.798 -.902", "0 0,.06 .056,.2 .156,.5 .28,1 .409,1.5 .522,2 .648,2.5 .783,3 .84,3.6 .84,4.2 .84",
                "0 .41,1.148 .557,3.197 .803,4.836 .902", "0 .23,.41 -.18,1.557 -.41,3.197 -.59,4.426 -.82,5.164 -.902", "0 .094,.3 .257,1 .405,2 .533,3 .637,4 .746,5 .832,6 .84", 3.39, "2 .295 49 .18 20 .697 2 .689,54 .197 80 .352 78 .639 27 .689"),
            Span = 13.26, WingAt = 5.44, Root = 2.6, Mid = 1.9, Tip = 0.9, Sweep = 23, Rise = 2.5, WingY = -0.65, End = WingEnd.Plain,
            Belly = "-0.79 -0.77 -0.84 0.2,-0.49 -0.65 -0.91 0.52,-0.08 -0.5 -0.94 0.72,0.49 -0.32 -0.95 0.84,1.15 -0.23 -0.95 0.87,1.8 -0.23 -0.92 0.87,2.46 -0.27 -0.89 0.82,2.95 -0.45 -0.81 0.59,3.25 -0.54 -0.68 0.34",
            FinHigh = 2.08, FinRoot = 3.03, FinTip = 1.45, FinSweep = 52.48, FinBack = -0.1, Ridge = 0.8, RidgeHigh = 0.15, RidgeBow = 1.7,
            StabSpan = 5, StabRoot = 1.45, StabTip = 0.75, StabSweep = 34.31, StabUp = 0.82, StabAt = 0.37, StabY = 2.28, StabRise = 4,
            EngineWide = 0.76, EngineLong = 2.42, EngineAhead = 7.69, EngineY = 0.3,
            Pitch = 0.73, PaneWide = 0.3, PaneHigh = 0.37, PaneY = 0.33, PaneFrom = 3.36, PaneTo = 7.71, Doors = [4.5, -4.45], Row = "111111 111110",
        });
        Add("PC24", citation with // Pilatus PC-24
        {
            NoseLong = 3.44, TailLong = 4, Keel = [11.7, -0.2, 2, 0.45], Length = 16.85, Wide = 1.82, High = 2.03,
            Lines = new("0 -.692,.261 -.444,.728 -.164,1.289 .07,1.709 .257,2.036 .491,2.504 .771,2.971 .911,3.438 .986,4.373 1.014", "0 -.692,.261 -.864,.728 -.958,2.036 -1.005,3.625 -1.014", "0 0,.06 .07,.2 .195,.5 .335,1 .473,1.5 .573,2 .705,2.5 .829,3 .888,3.6 .91,4.2 .91",
                "0 .631,.234 .724,2.103 .911,3.505 .995", "0 .35,.421 .164,1.636 -.164,3.037 -.491,4.439 -.864,5 -1.014", "0 .139,.3 .247,1 .373,2 .531,3 .66,4 .788,5 .902,6 .91", 3.81, "2 .276 37 .322 31 .752 2 .752,40 .36 82 .379 79 .724 36 .743"),
            Span = 17, WingAt = 6.76, Root = 2.7, Mid = 2.2, Tip = 1.05, Sweep = 10, Rise = 4, WingY = -0.94, End = WingEnd.Sharklet, EndHigh = 0.7,
            Belly = "-3.15 -0.86 -0.94 0.22,-2.85 -0.73 -1.02 0.56,-1.82 -0.56 -1.2 0.78,-0.98 -0.35 -1.4 0.91,0.05 -0.25 -1.59 0.95,1.17 -0.25 -1.59 0.95,2.29 -0.3 -1.38 0.89,3.22 -0.51 -1.06 0.64,3.52 -0.61 -0.76 0.36",
            FinHigh = 2.49, FinRoot = 2.62, FinTip = 1.71, FinSweep = 35.56, FinBack = 0.03, Ridge = 1.8, RidgeHigh = 0.35, RidgeBow = 1,
            StabSpan = 7, StabRoot = 1.9, StabTip = 1, StabSweep = 37.91, StabUp = 0.85, StabAt = 0.75, StabY = 2.95, StabRise = 3,
            EngineWide = 0.95, EngineLong = 2.38, EngineAhead = 10.68, EngineY = 0.67,
            Pitch = 0.66, PaneWide = 0.26, PaneHigh = 0.39, PaneY = 0.45, PaneFrom = 5.24, PaneTo = 9.2, Doors = [4.6, -7.72], Row = "111111 111111",
        });
        Add("SF50", citation with // Cirrus Vision Jet
        {
            NoseLong = 2.96, TailLong = 3.82, Engines = 1, Vee = 42, Strakes = [7, 0.06, 1.7, 0.35], Length = 9.42, Wide = 1.5, High = 1.76,
            Lines = new("0 -.503,.101 -.334,.395 -.163,.876 .029,1.411 .201,1.732 .441,2.106 .655,2.534 .805,2.962 .874,3.39 .88", "0 -.503,.181 -.628,.556 -.719,1.197 -.816,1.946 -.869,2.695 -.88", "0 0,.06 .09,.2 .197,.5 .3,1 .414,1.5 .515,2 .654,2.5 .732,3 .75,3.6 .75,4.2 .75",
                "0 .372,.225 .414,1.294 .452,2.364 .495,3.166 .521,3.701 .655,4.235 .762,4.77 .826,5.305 .874", "0 .281,.225 .174,1.294 -.013,2.364 -.334,3.166 -.548,3.968 -.735,4.77 -.88", "0 .045,.3 .12,1 .185,2 .315,3 .447,4 .627,5 .737,6 .75", 2.65, "2 .158 57 .094 78 .521 2 .607"),
            Span = 11.79, WingAt = 3.76, Root = 1.75, Mid = 1.4, Tip = 0.8, Sweep = 4, Rise = 5, WingY = -0.84, End = WingEnd.Plain,
            Belly = "-1.37 -0.75 -0.82 0.18,-1.07 -0.63 -0.88 0.46,-0.64 -0.48 -0.9 0.65,-0.21 -0.31 -0.91 0.75,0.21 -0.22 -0.91 0.78,0.53 -0.22 -0.9 0.78,0.86 -0.26 -0.86 0.73,1.18 -0.44 -0.79 0.52,1.48 -0.53 -0.66 0.3",
            FinHigh = 1.54, FinRoot = 1.32, FinTip = 0.7, FinSweep = 36.21, FinBack = 0.27,
            StabSpan = 0.2, StabRoot = 0.1, StabTip = 0.05, StabSweep = 84.89, StabUp = 0.08, StabAt = 0.76, StabY = 0.52, StabRise = 1,
            EngineWide = 0.48, EngineLong = 2.25, EngineAhead = 4.65, EngineY = 0.9,
            Pitch = 0.65, PaneWide = 0.45, PaneHigh = 0.4, PaneY = 0.4, PaneFrom = 2.65, PaneTo = 4.59, Doors = [2.99], Row = "111 111",
        });
        // Those that are longer or shorter ones of these, by their published lengths and rows of windows.
        void Longer(string codes, string of, double by, int panes, Func<Airframe, Airframe>? also = null)
        {
            var a = all[of]; a = a with { Length = a.Length + by, WingAt = a.WingAt + by * 0.5, EngineAhead = a.EngineAhead + by, PaneTo = a.PaneTo + panes * a.Pitch, Row = string.Join(' ', a.Row.Split(' ').Select(r => panes < 0 ? r[..^-panes] : r + new string('1', panes))) };
            Add(codes, also?.Invoke(a) ?? a);
        }
        Longer("LJ40,LJ70", "LJ45", -0.75, -1);
        Longer("CL35", "CL30", 0, 0, a => a with { Span = 21, EndHigh = 1.3 });
        Longer("E545", "E550", -1.05, 0, a => a with { Row = "1010101001 1010101001", PaneTo = a.PaneTo - 4 * a.Pitch });
        Longer("ASTR", "G150", -0.4, 0, a => a with { Wide = 1.57 });
        Longer("GLF3,GLF2", "GLF4", -1.9, -1, a => a with { EndHigh = 1.4 });
        Longer("GA5C", "GA6C", -1.5, -1, a => a with { Span = 26.55 });
        Longer("GA7C", "GLF6", 3.1, 2, a => a with { Span = 31.4 });
        Longer("GL7T,GL8T", "GLEX", 3.6, 1, a => a with { Span = 31.7, Pitch = 0.93, PaneWide = 0.45, PaneHigh = 0.55, PaneTo = a.PaneFrom + 14 * 0.93 });
        Longer("FA8X", "FA7X", 1.25, 1);
        Longer("FA6X", "F2TH", 0.75, 5, a => a with { Wide = 2.7, Span = 25.9 });
        Longer("FA20,FA10", "F2TH", -3.1, -3, a => a with { Wide = 2.0, Span = 16.3, End = WingEnd.Plain, Root = 4, Mid = 2.8 });
        Longer("H25C", "H25B", 0.82, 1); Longer("PRM1", "BE40", -0.7, 0, a => a with { Row = "001110 011110", Doors = [4.4] }); Longer("WW24", "G150", -1.3, 0, a => a with { Wide = 1.57 });
        // The shape of the Mustang, made as small as it is. Its windows were counted on photos.
        Add("EA50", citation with
        {
            NoseLong = 2.4, TailLong = 3, Length = 10.2, Wide = 1.5, High = 1.46,
            Lines = new("0 -.289,.097 -.123,.327 -.003,.825 .143,1.243 .256,1.65 .329,1.873 .488,2.103 .621,2.274 .675,2.504 .708,2.962 .728", "0 -.289,.069 -.455,.241 -.535,.47 -.595,.842 -.655,1.472 -.708,2.332 -.728", "0 0,.06 .17,.2 .28,.5 .384,1 .488,1.5 .561,2 .687,2.5 .75,3 .75,3.6 .75,4.2 .75",
                "0 .276,.029 .362,.097 .475,.487 .608,1.805 .668,2.664 .728", "0 .196,.372 -.023,.773 -.189,1.289 -.422,1.862 -.601,2.607 -.728", "0 .048,.3 .285,1 .487,2 .677,3 .75,4 .75,5 .75,6 .75", 2.9, "2 .329 44 .13 35 .608 2 .648,51 .176 80 .243 74 .508 54 .542"),
            Span = 11.4, WingAt = 4.02, Root = 1.8, Mid = 1.45, Tip = 0.75, Sweep = 4, Rise = 4.5, WingY = -0.74, End = WingEnd.Plain,
            Belly = "-1.7 -0.62 -0.68 0.18,-1.4 -0.52 -0.73 0.46,-0.26 -0.4 -0.91 0.65,0.6 -0.25 -0.96 0.75,1.46 -0.18 -0.94 0.78,2.09 -0.22 -0.83 0.73,2.61 -0.36 -0.67 0.52,2.91 -0.44 -0.55 0.3",
            FinHigh = 1.54, FinRoot = 1.86, FinTip = 1.03, FinSweep = 49.01, FinBack = 0.02,
            StabSpan = 4.3, StabRoot = 1, StabTip = 0.55, StabSweep = 29.81, StabUp = 0.96, StabAt = 0.26, StabY = 2.07, StabRise = 1,
            EngineWide = 0.63, EngineLong = 1.51, EngineAhead = 5.61, EngineY = 0.35,
            Pitch = 0.54, PaneWide = 0.33, PaneHigh = 0.19, PaneY = 0.36, PaneFrom = 3.53, PaneTo = 5.16, Doors = [3.26], Row = "011 111",
        });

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
        Add("C172,C72R,C177,C150,C152,AA5", cessna); Add("C170,BL8,PA18,CH7A,HUSK,C180,C185", cessna with { TailWheel = true, Bare = true }); Add("C182,C82R,C206,C207,C210,P06T,C337", cessna with { Length = 8.84, Wide = 1.2, High = 1.42, Blades = 3, PropWide = 2.08 });
        Add("DHC2", cessna with { Length = 9.22, Wide = 1.3, High = 1.6, Span = 14.63, Root = 1.59, Mid = 1.59, Tip = 1.59, WingAt = 2.6, FinHigh = 1.6, StabSpan = 4.8, PropWide = 2.59, TailWheel = true, Bare = true });
        Add("DH3T", cessna with { Length = 12.7, Wide = 1.62, High = 1.75, Span = 15.9, WingAt = 3.6, Root = 1.98, Mid = 1.98, Tip = 1.22, FinHigh = 2.3, FinRoot = 2.0, FinTip = 1.0, StabSpan = 6.25, StabRoot = 1.5, StabTip = 0.9, Blades = 3, PropWide = 2.69, PaneFrom = 4.6, PaneTo = 8.0, Pitch = 0.86, PaneWide = 0.45, PaneHigh = 0.42, PaneY = 0.22 });
        Add("DHC6", saab with
        {
            Form = PlaneForm.Small, Length = 15.77, Wide = 1.75, High = 1.77,
            Lines = new("0 -.7,.2 -.42,.6 -.24,1.6 .08,2.7 .26,3.2 .73,3.7 .87,4.8 .885,6.6 .88", "0 -.78,.2 -.85,.8 -.885,3 -.885", "0 0,.1 .2,.4 .4,1 .58,2 .76,3 .85,4 .875",
                "0 .15,1 .42,2.25 .53,6.4 .78,8 .885", "0 -.12,1.75 -.47,3.55 -.8,5 -.885", "0 .1,2 .38,4 .66,6 .82,8 .875", 3.6, "2 .32 38 .28 46 .74 2 .8,52 .08 108 .08 104 .62 68 .62"),
            Span = 19.81, WingAt = 5.5, Root = 1.98, Mid = 1.98, Tip = 1.98, Sweep = 0, Rise = 2, WingY = 1.05, Strut = true, Wheels = true, Bare = true, EngineAt = 2.8, EngineWide = 0.74, EngineLong = 2.6, EngineAhead = 0.62, Blades = 3, PropWide = 2.59,
            FinHigh = 3.3, FinRoot = 2.42, FinTip = 1.1, FinSweep = 25.5, FinBack = -0.07, StabSpan = 6.3, StabRoot = 1.5, StabTip = 1.2, StabSweep = 3, StabUp = 0.18, StabAt = 1.65, StabY = 1.13,
            PaneFrom = 4.6, PaneTo = 10.0, Pitch = 0.76, PaneWide = 0.3, PaneHigh = 0.36, PaneY = 0.18, Doors = [9.0],
        });
        var piper = cessna with { Form = PlaneForm.LowWing, Nose = NoseShape.Low, Length = 7.25, Wide = 1.14, High = 1.22, Span = 10.8, WingAt = 2.1, Root = 1.62, Mid = 1.6, Tip = 1.07, Bend = 0.45, Rise = 7, WingY = -0.72, Strut = false, FinHigh = 1.2, FinRoot = 1.15, FinTip = 0.55, StabSpan = 3.9, StabRoot = 0.8, StabTip = 0.8, StabSweep = 0, Blades = 2, PropWide = 1.88 };
        Add("P28A,PA28,P28R,P28B,PA24,PA32,P32R,M20P,TOBA,DR40", piper);
        Add("T6,TEX2", piper with { Length = 8.4, Span = 10.2, Wheels = false, WingAt = 2.4, Root = 2.0, Mid = 1.8, FinHigh = 1.4, Blades = 3 }); 
        var twin = piper with { Length = 9.1, Span = 11.5, Wheels = false, WingAt = 2.9, Root = 2.1, Mid = 1.8, Tip = 0.9, Power = Power.Props, Engines = 2, EngineAt = 1.75, EngineWide = 0.75, EngineLong = 2.2, EngineAhead = 0.55, Blades = 3, PropWide = 1.93, FinHigh = 1.7, FinRoot = 1.6, FinTip = 0.7, StabSpan = 4.8, StabRoot = 1.1, StabTip = 0.6 };
        var golden = twin with
        {
            Length = 11.09, Span = 13.45, WingAt = 3.35, Root = 2.05, Mid = 1.85, Tip = 1.1, Rise = 5, PropWide = 1.93, EngineAt = 2.35, EngineWide = 0.74, EngineLong = 3.5, EngineAhead = 0.5,
            Wide = 1.42, High = 1.61, Body = "0 -0.203 -0.237 0.11,0.027 0.012 -0.427 0.452,0.075 0.198 -0.649 0.648,0.123 0.298 -0.805 0.75,0.158 0.331 -0.909 0.8,0.192 0.362 -0.926 0.817,0.26 0.384 -0.96 0.836,0.281 0.392 -0.966 0.841,0.315 0.67 -0.976 0.934,0.349 0.932 -0.986 1,0.397 1 -1 1,0.534 0.96 -0.968 1,0.603 0.957 -0.951 0.994,0.671 0.954 -0.862 0.949,0.705 0.954 -0.817 0.927,0.808 0.955 -0.574 0.806,0.877 0.581 -0.383 0.52,0.911 0.439 -0.289 0.398,1 0.067 -0.118 0.108", Eye = 0.39,
            Glass = "T -20 0.391 47 0.331 58 0.833 -20 0.873,S 0.356 0.356 0.401 0.371 0.401 0.824 0.358 0.811,O 0.44 0.345 0.483 0.345 0.483 0.69 0.44 0.69 0.058 5",
            FinHigh = 1.97, FinRoot = 2.44, FinTip = 1.15, FinSweep = 47.7, FinBack = -0.33,
            StabSpan = 5.2, StabRoot = 1.5, StabTip = 0.8, StabSweep = 13,
        };
        Add("C414", golden); Add("C421", golden with { Span = 12.53 });
        // Shorter, with a window less and tanks on the ends of the wings.
        Add("C340", golden with { Length = 10.46, Span = 11.62, End = WingEnd.Tank, EndHigh = 3.1, WingAt = 3.1, Glass = golden.Glass[..^1] + "4" });
        // The same hull with engines that burn kerosene.
        Add("C425", golden with { Length = 10.93, PropWide = 2.36, EngineWide = 0.74, EngineLong = 3.6, EngineAhead = 0.56 });
        Add("C441", golden with { Length = 11.89, Span = 15.04, PropWide = 2.29, Blades = 4, EngineWide = 0.74, EngineLong = 3.6, EngineAhead = 0.56, EngineAt = 2.6 });
        var tanks = twin with
        {
            Length = 9.74, Span = 11.25, WingAt = 2.75, Root = 1.95, Mid = 1.7, Tip = 1.15, Rise = 5, End = WingEnd.Tank, EndHigh = 3.25, PropWide = 1.93, EngineAt = 1.8, EngineWide = 0.64, EngineLong = 2.7, EngineAhead = 0.52,
            Wide = 1.32, High = 1.48, Body = "0 -0.403 -0.434 0.106,0.019 -0.229 -0.573 0.395,0.074 0.069 -0.736 0.63,0.142 0.265 -0.819 0.743,0.173 0.287 -0.852 0.763,0.259 0.346 -0.942 0.816,0.296 0.667 -0.962 0.929,0.333 0.934 -0.977 1,0.37 0.999 -0.992 1,0.389 0.983 -1 1,0.42 0.955 -0.98 1,0.481 0.813 -0.941 0.918,0.543 0.646 -0.868 0.798,0.605 0.478 -0.795 0.677,0.698 0.365 -0.668 0.555,0.728 0.333 -0.626 0.518,0.79 0.268 -0.585 0.463,0.852 0.144 -0.543 0.377,0.914 0.018 -0.513 0.295,1 -0.314 -0.471 0.093", Eye = 0.384,
            Glass = "T -20 0.346 43 0.286 56 0.781 -20 0.821,S 0.321 0.219 0.4 0.244 0.402 0.693 0.347 0.751,S 0.414 0.208 0.531 0.171 0.534 0.4 0.416 0.625",
            FinHigh = 1.56, FinRoot = 1.82, FinTip = 0.65, FinSweep = 49.6, FinBack = 0.31,
            StabSpan = 5.2, StabRoot = 1.3, StabTip = 0.75, StabSweep = 12,
        };
        Add("C310", tanks);
        var seneca = twin with
        {
            Length = 8.72, Span = 11.86, WingAt = 2.5, Root = 1.9, Mid = 1.6, Tip = 1.1, Rise = 7, PropWide = 1.93, EngineAt = 1.85, EngineWide = 0.7, EngineLong = 2.4, EngineAhead = 0.68,
            Wide = 1.24, High = 1.38, Body = "0 -0.109 -0.162 0.142,0.032 0.168 -0.346 0.493,0.084 0.287 -0.571 0.653,0.117 0.361 -0.623 0.704,0.182 0.417 -0.724 0.764,0.201 0.433 -0.744 0.777,0.273 0.504 -0.82 0.829,0.312 0.788 -0.862 0.935,0.351 0.994 -0.892 1,0.403 0.999 -0.932 1,0.442 0.935 -0.962 0.989,0.506 0.828 -0.981 0.945,0.571 0.702 -1 0.892,0.636 0.575 -0.958 0.808,0.701 0.506 -0.916 0.752,0.766 0.437 -0.82 0.669,0.831 0.336 -0.724 0.569,0.864 0.284 -0.654 0.506,1 -0.156 -0.363 0.121", Eye = 0.403,
            Glass = "T -20 0.502 46 0.442 54 0.871 -20 0.911,S 0.347 0.379 0.419 0.378 0.419 0.753 0.364 0.792,S 0.447 0.382 0.497 0.349 0.494 0.608 0.447 0.634,S 0.523 0.26 0.581 0.208 0.579 0.444 0.521 0.512,S 0.607 0.119 0.649 0.09 0.644 0.256 0.607 0.303",
            FinHigh = 1.52, FinRoot = 1.65, FinTip = 0.68, FinSweep = 43.3, FinBack = -0.16,
            StabSpan = 4.14, StabRoot = 1.0, StabTip = 1.0, StabSweep = 0,
        };
        Add("PA34", seneca);
        var navajo = twin with
        {
            Length = 9.94, Span = 12.4, WingAt = 2.75, Root = 2.4, Mid = 1.95, Tip = 1.1, Rise = 5, PropWide = 2.03, EngineAt = 2.05, EngineWide = 0.78, EngineLong = 3.1, EngineAhead = 0.62,
            Wide = 1.33, High = 1.59, Body = "0 -0.237 -0.316 0.175,0.024 -0.006 -0.516 0.49,0.085 0.166 -0.68 0.648,0.153 0.278 -0.776 0.731,0.186 0.324 -0.823 0.766,0.214 0.367 -0.834 0.785,0.254 0.656 -0.849 0.889,0.285 0.853 -0.86 0.955,0.322 0.923 -0.873 0.98,0.458 0.995 -1 1,0.593 1 -0.971 1,0.695 0.981 -0.802 0.932,0.729 0.974 -0.697 0.877,0.831 0.907 -0.381 0.684,0.898 0.67 -0.167 0.455,1 0.29 0.157 0.079", Eye = 0.334,
            Glass = "T -20 0.363 49 0.355 56 0.784 -20 0.824,S 0.285 0.383 0.359 0.42 0.359 0.772 0.296 0.788,S 0.383 0.159 0.451 0.193 0.451 0.74 0.383 0.722,S 0.481 0.146 0.549 0.165 0.549 0.712 0.481 0.709,S 0.58 0.101 0.637 0.115 0.637 0.639 0.58 0.649,S 0.664 0.144 0.698 0.193 0.695 0.504 0.664 0.614",
            FinHigh = 1.71, FinRoot = 1.86, FinTip = 0.74, FinSweep = 47.5, FinBack = -0.06,
            StabSpan = 5.5, StabRoot = 1.35, StabTip = 0.85, StabSweep = 9,
        };
        Add("PA31", navajo);
        var seminole = twin with
        {
            Length = 8.41, Span = 11.77, WingAt = 2.35, Root = 1.85, Mid = 1.6, Tip = 1.15, Rise = 7, Blades = 2, PropWide = 1.88, EngineAt = 1.8, EngineWide = 0.66, EngineLong = 2.3, EngineAhead = 0.62,
            Wide = 1.17, High = 1.31, Body = "0 -0.265 -0.347 0.179,0.033 0.018 -0.504 0.497,0.06 0.102 -0.633 0.6,0.1 0.224 -0.744 0.698,0.133 0.265 -0.836 0.749,0.167 0.307 -0.857 0.772,0.227 0.39 -0.894 0.815,0.267 0.635 -0.919 0.905,0.333 0.998 -0.951 1,0.38 1 -0.974 1,0.433 0.892 -1 0.986,0.5 0.755 -0.984 0.911,0.533 0.674 -0.976 0.866,0.6 0.51 -0.937 0.765,0.633 0.456 -0.919 0.728,0.7 0.347 -0.864 0.646,0.78 0.249 -0.799 0.563,0.833 0.103 -0.755 0.466,1 -0.469 -0.592 0.073", Eye = 0.376,
            Glass = "T -20 0.388 38 0.328 52 0.902 -20 0.942,S 0.303 0.184 0.403 0.143 0.403 0.633 0.333 0.714,S 0.423 0.061 0.483 0.02 0.487 0.469 0.427 0.608,S 0.51 0.102 0.557 0.061 0.557 0.249 0.513 0.445",
            FinHigh = 1.41, FinRoot = 1.69, FinTip = 0.94, FinSweep = 39.6, FinBack = -0.05,
            StabSpan = 3.05, StabRoot = 0.95, StabTip = 0.85, StabSweep = 3, StabUp = 0.88,
        };
        Add("PA44", seminole); Add("BE76", seminole with { Length = 8.86, Span = 11.58, Root = 1.6, Mid = 1.5, Tip = 1.4, StabUp = 1, StabSpan = 3.8, FinSweep = 33 });
        var star = twin with
        {
            Length = 8.56, Span = 13.42, WingAt = 2.6, Root = 1.45, Mid = 1.25, Tip = 0.8, Rise = 5, End = WingEnd.Blended, EndHigh = 0.55, PropWide = 1.9, EngineAt = 1.72, EngineWide = 0.64, EngineLong = 2.6, EngineAhead = 0.62,
            Wide = 1.18, High = 1.24, Body = "0 -0.078 -0.147 0.163,0.036 0.146 -0.33 0.472,0.102 0.363 -0.475 0.644,0.148 0.428 -0.544 0.699,0.18 0.474 -0.614 0.744,0.239 0.491 -0.743 0.798,0.272 0.749 -0.8 0.904,0.311 0.92 -0.861 0.976,0.344 0.971 -0.913 1,0.364 1 -0.926 1,0.43 0.99 -0.966 1,0.475 0.88 -0.981 0.971,0.521 0.622 -0.99 0.847,0.574 0.232 -1 0.656,0.639 -0.085 -0.971 0.48,0.692 -0.224 -0.948 0.396,0.836 -0.259 -0.888 0.347,1 -0.371 -0.759 0.219", Eye = 0.345,
            Glass = "T -20 0.505 40 0.475 53 0.828 -20 0.868,S 0.269 0.06 0.343 0.06 0.354 0.75 0.298 0.819,S 0.374 0.121 0.452 0.155 0.489 0.405 0.385 0.819",
            FinHigh = 0.93, FinRoot = 1.26, FinTip = 0.85, FinSweep = 29.5, FinBack = -0.12,
            StabSpan = 3.29, StabRoot = 0.85, StabTip = 0.6, StabSweep = 6, StabUp = 1, Keel = [5.75, -0.55, 2.3, 0.42],
        };
        Add("DA42", star); Add("DA62", star with { Length = 9.19, Span = 14.55, Wide = 1.32, High = 1.34, WingAt = 2.8, Keel = [6.2, -0.6, 2.4, 0.42], EngineAt = 1.85 });
        var diamond = piper with
        {
            Length = 8.01, Span = 11.94, WingAt = 2.2, Root = 1.35, Mid = 1.15, Tip = 0.75, Rise = 5, End = WingEnd.Canted, EndHigh = 0.35, Blades = 3, PropWide = 1.8,
            Wide = 1.15, High = 1.25, Body = "0.04 0.45 -0.2 0.45,0.093 0.56 -0.42 0.685,0.12 0.606 -0.466 0.738,0.187 0.554 -0.762 0.826,0.213 0.534 -0.803 0.833,0.293 0.812 -0.927 0.963,0.32 0.86 -0.969 0.99,0.4 1 -0.988 1,0.453 0.959 -1 1,0.507 0.916 -0.979 0.988,0.587 0.687 -0.948 0.859,0.653 0.277 -0.917 0.637,0.72 -0.14 -0.886 0.408,0.813 -0.429 -0.835 0.229,0.853 -0.457 -0.814 0.202,0.92 -0.503 -0.762 0.149,1 -0.575 -0.699 0.074", Eye = 0.399,
            Glass = "T -20 0.67 31 0.64 52 0.896 -20 0.936,S 0.3 0.192 0.473 0.171 0.473 0.813 0.371 0.845,S 0.504 0.171 0.633 0.119 0.593 0.503 0.504 0.793",
            FinHigh = 0.9, FinRoot = 1.11, FinTip = 0.69, FinSweep = 29, FinBack = 0.05,
            StabSpan = 3.3, StabRoot = 0.8, StabTip = 0.6, StabSweep = 5, StabUp = 1, Keel = [6.55, -0.4, 1.0, 0.3],
        };
        Add("DA40", diamond); Add("DA20", diamond with { Length = 7.16, Span = 10.87, WingAt = 1.95, Blades = 2, StabSpan = 2.7, Keel = [5.8, -0.4, 0.9, 0.25] });
        var rv = piper with
        {
            Length = 6.2, Span = 7.62, WingAt = 1.52, Root = 1.47, Mid = 1.47, Tip = 1.47, Rise = 3.5, WingY = -0.78, TailWheel = true, PropWide = 1.83,
            Wide = 1.12, High = 1.11, Body = "0.065 0.284 -0.099 0.419,0.113 0.357 -0.422 0.619,0.174 0.402 -0.767 0.774,0.215 0.433 -0.85 0.815,0.311 0.472 -0.929 0.855,0.345 0.712 -0.947 0.938,0.386 0.906 -0.967 1,0.433 0.999 -0.99 1,0.454 0.987 -1 1,0.481 0.97 -0.999 1,0.536 0.845 -0.998 0.963,0.59 0.579 -0.997 0.83,0.659 0.461 -0.972 0.758,0.761 0.273 -0.935 0.644,0.795 0.205 -0.922 0.603,0.884 0.026 -0.905 0.503,1 -0.259 -0.883 0.344", Eye = 0.455,
            Glass = "T -20 0.485 43 0.455 51 0.861 -20 0.901,S 0.362 0.275 0.487 0.245 0.498 0.827 0.394 0.868,S 0.507 0.241 0.56 0.402 0.58 0.551 0.515 0.801",
            FinHigh = 1.18, FinRoot = 1.33, FinTip = 0.64, FinSweep = 24.7, FinBack = -0.58,
            StabSpan = 3.0, StabRoot = 0.95, StabTip = 0.65, StabSweep = 8, StabAt = 0.69, StabY = -0.2,
        };
        Add("RV7", rv); Add("RV6", rv with { Length = 6.15, Span = 7.01 }); Add("RV4", rv with { Length = 6.2, Span = 7.01, Wide = 0.86 }); Add("RV8", rv with { Length = 6.4, Span = 7.32, Wide = 0.91 });
        Add("RV14", rv with { Length = 6.43, Span = 8.23, Wide = 1.2, TailWheel = false }); Add("RV10", rv with { Length = 7.44, Span = 9.68, Wide = 1.27, High = 1.3, WingAt = 1.9, TailWheel = false, StabSpan = 3.4 });
        Add("LEG2", rv with { Length = 6.71, Span = 7.77, Tip = 0.85, Mid = 1.2, Blades = 3, TailWheel = false, Wheels = false });
        var cirrus = piper with
        {
            Length = 7.91, Wide = 1.27, High = 1.38, Span = 11.68, WingAt = 2.45, Root = 1.45, Mid = 1.3, Tip = 0.85, Rise = 4.5, Blades = 3, PropWide = 1.98,
            Body = "0.045 0.148 -0.264 0.436,0.077 0.205 -0.485 0.579,0.109 0.263 -0.673 0.685,0.183 0.332 -0.825 0.769,0.212 0.361 -0.859 0.793,0.247 0.615 -0.901 0.893,0.301 0.918 -0.965 1,0.388 1 -0.989 1,0.429 0.95 -1 1,0.484 0.884 -0.978 0.972,0.58 0.649 -0.94 0.836,0.676 0.324 -0.872 0.638,0.728 0.225 -0.835 0.569,0.782 0.123 -0.799 0.498,0.888 0.069 -0.73 0.435,0.942 0.042 -0.662 0.386,1 -0.088 -0.589 0.28", Eye = 0.376,
            Glass = "T -20 0.393 47 0.312 55 0.884 -20 0.924,S 0.333 0.147 0.42 0.2 0.433 0.768 0.349 0.814,S 0.458 0.147 0.545 0.463 0.516 0.716 0.455 0.768",
            FinHigh = 1.02, FinRoot = 0.85, FinTip = 0.49, FinSweep = 31.76, FinBack = -0.08,
            StabSpan = 3.95, StabRoot = 0.95, StabTip = 0.5, StabSweep = 8,
        };
        Add("SR22,SR20,S22T", cirrus); Add("COL4", cirrus with { Length = 7.67, Span = 10.97 });
        var caravan = cessna with
        {
            Length = 12.68, Wide = 1.62, High = 1.78, Span = 15.87, WingAt = 3.6, Root = 1.98, Mid = 1.98, Tip = 1.22, Blades = 3, PropWide = 2.69,
            Body = "0.023 0.223 -0.474 0.583,0.083 0.303 -0.768 0.737,0.166 0.431 -0.954 0.85,0.238 0.951 -0.985 1,0.272 0.974 -1 1,0.315 1 -1 1,0.56 0.954 -0.999 1,0.646 0.961 -0.859 0.951,0.712 0.967 -0.516 0.783,0.735 0.948 -0.396 0.713,0.877 0.826 -0.011 0.454,1 0.642 0.395 0.142", Eye = 0.285,
            Glass = "T -20 0.442 48 0.283 61 0.907 -20 0.947,S 0.262 0.163 0.295 0.163 0.295 0.651 0.268 0.651,S 0.311 0.163 0.341 0.163 0.341 0.628 0.311 0.628 0.058 3,S 0.497 0.163 0.536 0.163 0.536 0.628 0.497 0.628 0.052 4",
            FinHigh = 2.36, FinRoot = 1.56, FinTip = 0.62, FinSweep = 24.93, FinBack = -0.05,
            StabSpan = 6.25, StabRoot = 1.5, StabTip = 0.9, StabSweep = 4,
        };
        Add("C208", caravan); Add("KODI", caravan with { Body = "0.047" + caravan.Body[5..], Length = 10.41, Wide = 1.5, High = 1.75, Span = 13.72, WingAt = 3.1, Blades = 4, PropWide = 2.44, StabSpan = 5.4, Bare = true });
        Add("PA46,P46T,M600,M500", piper with
        {
            Length = 9, Wide = 1.27, High = 1.51, Span = 13.11, Wheels = false, WingAt = 3.0, Root = 1.75, Mid = 1.55, Tip = 0.85, Rise = 5, Blades = 4, PropWide = 2.1,
            Body = "0.058 0.191 -0.384 0.524,0.085 0.322 -0.547 0.658,0.109 0.437 -0.654 0.745,0.147 0.445 -0.822 0.809,0.318 0.48 -0.959 0.868,0.368 0.818 -0.97 0.978,0.419 0.984 -0.982 1,0.496 1 -1 1,0.651 0.918 -0.877 0.938,0.705 0.889 -0.771 0.871,0.783 0.862 -0.618 0.781,0.822 0.847 -0.493 0.711,0.911 0.612 -0.207 0.445,0.961 0.479 -0.03 0.283,1 0.355 0.109 0.142", Eye = 0.456,
            Glass = "T -20 0.495 49 0.425 55 0.889 -20 0.929,S 0.419 0.232 0.488 0.232 0.481 0.684 0.43 0.684,S 0.543 0.232 0.589 0.232 0.589 0.561 0.543 0.561 0.079 3",
            FinHigh = 1.27, FinRoot = 1.68, FinTip = 0.68, FinSweep = 49.5, FinBack = -0.5,
            StabSpan = 4.42, StabRoot = 1.05, StabTip = 0.65, StabSweep = 6,
        });
        Add("BE58,BE55", twin with
        {
            Length = 9.07, Wide = 1.07, High = 1.49, Span = 11.53, WingAt = 2.75,
            Body = "0 -.02 -.06 .03,0.01 0.122 -0.217 0.392,0.036 0.234 -0.479 0.59,0.069 0.279 -0.765 0.728,0.144 0.383 -0.888 0.811,0.167 0.392 -0.925 0.827,0.242 0.422 -0.96 0.848,0.288 0.722 -0.981 0.952,0.33 0.944 -1 1,0.428 1 -1 1,0.526 0.869 -1 0.975,0.549 0.843 -1 0.962,0.624 0.757 -0.892 0.866,0.712 0.712 -0.765 0.78,0.843 0.645 -0.505 0.615,0.876 0.541 -0.439 0.528,0.993 0.172 -0.205 0.213", Eye = 0.379,
            Glass = "T -20 0.442 38 0.372 50 0.832 -20 0.872,S 0.317 0.234 0.405 0.234 0.412 0.85 0.343 0.85,S 0.425 0.234 0.484 0.234 0.484 0.85 0.425 0.85,S 0.507 0.159 0.556 0.159 0.556 0.664 0.507 0.664,S 0.575 0.103 0.621 0.103 0.621 0.514 0.575 0.533",
            FinHigh = 1.12, FinRoot = 1.44, FinTip = 0.84, FinSweep = 43.53, FinBack = -0.07,
            StabSpan = 4.85, StabRoot = 1.15, StabTip = 0.65, StabSweep = 14,
        });
        Add("BE36,BE33", piper with
        {
            Length = 8.37, Wide = 1.07, High = 1.47, Span = 10.2, Wheels = false, WingAt = 2.35, Root = 2.05, Mid = 1.75, Tip = 1.05, Rise = 6, Blades = 3,
            Body = "0.043 0.297 -0.434 0.598,0.11 0.409 -0.866 0.812,0.132 0.422 -0.924 0.837,0.174 0.447 -0.947 0.853,0.224 0.713 -0.974 0.947,0.27 0.941 -1 1,0.377 1 -1 1,0.484 0.867 -1 0.974,0.509 0.84 -1 0.961,0.591 0.752 -0.907 0.871,0.687 0.706 -0.798 0.793,0.829 0.638 -0.533 0.626,0.865 0.532 -0.466 0.538,0.993 0.154 -0.227 0.215", Eye = 0.324,
            Glass = "T -20 0.472 38 0.402 50 0.829 -20 0.869,S 0.256 0.219 0.352 0.219 0.359 0.848 0.285 0.848,S 0.374 0.219 0.438 0.219 0.438 0.848 0.374 0.848,S 0.463 0.143 0.516 0.143 0.516 0.657 0.463 0.657,S 0.537 0.086 0.587 0.086 0.587 0.505 0.537 0.524",
            FinHigh = 1.12, FinRoot = 1.44, FinTip = 0.84, FinSweep = 43.53, FinBack = -0.07,
            StabSpan = 3.71, StabRoot = 1.1, StabTip = 0.65, StabSweep = 12,
        });
        Add("BE35", piper with
        {
            Length = 7.9, Wide = 1.07, High = 1.54, Span = 10.2, Wheels = false, WingAt = 2.1, Root = 2.05, Mid = 1.75, Tip = 1.05, Rise = 6, Vee = 57,
            Body = "0.048 0.354 -0.478 0.642,0.087 0.411 -0.869 0.813,0.126 0.468 -0.904 0.846,0.21 0.513 -0.98 0.886,0.232 0.684 -1 0.946,0.303 0.999 -0.935 1,0.339 0.967 -0.902 1,0.384 0.925 -0.902 0.989,0.513 0.687 -0.902 0.836,0.555 0.631 -0.902 0.808,0.684 0.458 -0.824 0.682,0.716 0.407 -0.804 0.646,0.781 0.304 -0.699 0.54,0.877 0.068 -0.544 0.338,0.9 0.011 -0.5 0.285,0.997 -0.184 -0.315 0.078", Eye = 0.37,
            Glass = "T -20 0.518 37 0.448 50 0.892 -20 0.932,S 0.303 0.24 0.4 0.24 0.39 0.869 0.329 0.869,S 0.419 0.207 0.487 0.207 0.474 0.706 0.419 0.794,S 0.506 0.175 0.594 0.142 0.597 0.338 0.506 0.631",
            FinHigh = 0.76, FinRoot = 1.34, FinTip = 0.88, FinSweep = 38.66, FinBack = 0.04,
            StabSpan = 3, StabRoot = 1, StabTip = 0.6, StabSweep = 12,
        });
        var king = saab with { Form = PlaneForm.LowWing, Nose = NoseShape.King, Length = 13.4, Wide = 1.47, High = 1.55, NoseLong = 3.4, TailLong = 5.2, TailTip = 0.35, Span = 16.6, WingAt = 4.6, Root = 2.4, Mid = 2.1, Tip = 0.95, Sweep = 3, Rise = 6, FinHigh = 2.6, FinRoot = 2.6, FinTip = 1.8, FinSweep = 38, StabUp = 1, StabSpan = 5.6, StabRoot = 1.35, StabTip = 0.8, StabSweep = 18, EngineAt = 2.6, EngineWide = 0.72, EngineLong = 3.1, EngineAhead = 0.62, Blades = 4, PropWide = 2.4, PaneFrom = 4.3, PaneTo = 8.2, Pitch = 0.62, PaneWide = 0.36, PaneHigh = 0.36, PaneY = 0.24, Doors = [9.1], Deck = Deck.Business };
        Add("E110", king with { Length = 15.1, Wide = 1.72, High = 1.8, Span = 15.33, WingAt = 5.4, StabUp = 0, StabSpan = 7.5, FinSweep = 30, PropWide = 2.36, Blades = 3, PaneFrom = 4.2, PaneTo = 10.2, Pitch = 0.75 });
        Add("E121", king with { Length = 12.25, Wide = 1.74, High = 1.8, Span = 14.45, WingAt = 4.3, PaneFrom = 3.8, PaneTo = 7.0 });
        // Its engines push, and it has one more small wing at the nose.
        Add("P180", king with
        {
            Length = 14.41, Wide = 1.95, High = 1.8, Oval = true,
            Lines = new("0 -.59,.62 -.2,1.5 .12,2.4 .56,3.3 .78,4.6 .9,6.8 .9,8.6 .82", "0 -.63,.62 -.81,1.95 -.9,6.6 -.9", "0 0,.2 .2,.6 .37,1.5 .63,2.5 .83,3.6 .93,4.6 .975",
                "0 .2,2 .67,3.8 .82,5.6 .9", "0 -.1,2 -.37,3.8 -.77,5.75 -.9", "0 .08,2 .5,3.8 .8,5.6 .95,6.5 .975", 2.55, "2 .14 40 .1 60 .5 2 .56,65 .08 106 .06 104 .47 72 .5"),
            Span = 14.03, WingAt = 7.5, Root = 1.85, Mid = 1.5, Tip = 0.65, Sweep = 1, Rise = 2, WingY = 0.12, Canard = [0.75, 3.38, 0.78, -0.42],
            Push = true, EngineAt = 2.15, EngineWide = 0.75, EngineLong = 3.6, EngineAhead = 0.42, Blades = 5, PropWide = 2.16,
            FinHigh = 1.9, FinRoot = 1.93, FinTip = 1.6, FinSweep = 37.6, FinBack = 0.24, StabSpan = 4.25, StabRoot = 1.3, StabTip = 0.8, StabSweep = 28, StabUp = 1, Strakes = [11.0, -0.35, 1.9, 0.75],
            Pitch = 0.6, PaneWide = 0.2, PaneHigh = 0.33, PaneY = 0.25, PaneFrom = 3.65, PaneTo = 7.25, Doors = [],
        });
        Add("BE20,BE30", king with
        {
            Oval = true, Length = 13.36, Wide = 1.47, High = 1.91,
            Lines = new("0 -.15,.217 .055,.914 .26,1.857 .465,2.225 .588,2.676 .916,3.373 .957,6.242 .957,8.291 .875", "0 -.15,.217 -.355,.791 -.764,1.857 -.957,6.242 -.957", "0 0,.06 .068,.2 .189,.5 .317,1 .461,1.5 .533,2 .599,2.5 .693,3 .735,3.6 .735,4.2 .735",
                "0 .342,1.885 .711,3.402 .875", "0 .26,.82 -.15,2.705 -.559,4.631 -.875,5.451 -.957", "0 .04,.3 .123,1 .293,2 .445,3 .561,4 .637,5 .689,6 .735", 3.41, "2 .527 25 .465 31 .793 2 .855,38 .424 79 .506 69 .773 41 .793"),
            Span = 16.61, WingAt = 4.03, Root = 2.4, Mid = 2.1, Tip = 0.95, Sweep = 3, Rise = 6, WingY = -0.71, End = WingEnd.Plain,
            FinHigh = 1.68, FinRoot = 1.97, FinTip = 1.56, FinSweep = 37.48, FinBack = -0.02,
            StabSpan = 5.61, StabRoot = 1.5, StabTip = 0.8, StabSweep = 22.05, StabUp = 1, StabAt = 0.2, StabY = 2.19, StabRise = 0,
            Pitch = 0.48, PaneWide = 0.37, PaneHigh = 0.43, PaneY = 0.45, PaneFrom = 3.99, PaneTo = 8.31, Doors = [8.17], Row = "111110001 111110001",
        });
        Add("B350", king with
        {
            Oval = true, Length = 14.22, Wide = 1.47, High = 1.96,
            Lines = new("0 -.152,.261 .065,.957 .283,1.913 .5,2.261 .761,2.696 .957,3.565 .978,8.348 .935", "0 -.152,.261 -.413,.783 -.761,1.913 -.978,6.609 -.978", "0 0,.06 .065,.2 .181,.5 .318,1 .458,1.5 .531,2 .613,2.5 .714,3 .735,3.6 .735,4.2 .735",
                "0 .5,1 .717,2.304 .848,4.043 .935", "0 .326,1 .065,2.478 -.37,4.478 -.848,5.783 -.978", "0 .074,.3 .131,1 .259,2 .406,3 .526,4 .631,5 .691,6.083 .735", 3.51, "2 .587 29 .5 25 .848 2 .913,38 .457 79 .543 67 .826 34 .848"),
            Span = 17.65, WingAt = 4.35, Root = 2.4, Mid = 2.1, Tip = 0.95, Sweep = 3, Rise = 6, WingY = -0.73, End = WingEnd.Sharklet, EndHigh = 0.6,
            FinHigh = 1.83, FinRoot = 2.29, FinTip = 1.83, FinSweep = 33.69, FinBack = -0.07,
            StabSpan = 5.61, StabRoot = 1.5, StabTip = 0.8, StabSweep = 33.77, StabUp = 1, StabAt = 0.78, StabY = 2.5, StabRise = 0,
            Pitch = 0.5, PaneWide = 0.39, PaneHigh = 0.46, PaneY = 0.59, PaneFrom = 3.84, PaneTo = 8.84, Doors = [7.83], Row = "1111111001 1111111001",
        });
        Add("B190", king with
        {
            Oval = true, Length = 17.62, Wide = 1.5, High = 2.16, TailLong = 6,
            Lines = new("0 -.61,.3 -.35,.93 -.1,2.06 .18,2.69 .53,2.94 .74,3.44 .95,4.3 1.08", "0 -.61,.3 -.85,.93 -.99,2.8 -1.06,4.3 -1.08", "0 0,.06 .065,.2 .18,.5 .318,1 .458,1.5 .56,2 .64,2.5 .71,3 .75,3.6 .75,4.2 .75",
                "0 .33,1.6 .82,2.6 1.04,3.3 1.08", "0 .05,1.3 -.25,3.2 -.72,5.4 -1.08", "0 .074,.3 .131,1 .259,2 .406,3 .526,4 .631,5 .7,6 .75", 3.75, "2 .36 29 .24 25 .62 2 .7,38 .18 79 .26 67 .54 34 .58"),
            Span = 17.64, WingAt = 5.9, Root = 2.4, Mid = 2.1, Tip = 0.95, Sweep = 3, Rise = 6, WingY = -0.86, End = WingEnd.Sharklet, EndHigh = 0.75, PropWide = 2.78,
            FinHigh = 2.15, FinRoot = 2.1, FinTip = 1.35, FinSweep = 36, FinBack = 0,
            StabSpan = 5.63, StabRoot = 1.5, StabTip = 0.9, StabSweep = 22, StabUp = 1, StabAt = 0.5, StabY = 2.65, StabRise = 0,
            Pitch = 0.73, PaneWide = 0.31, PaneHigh = 0.46, PaneY = 0.21, PaneFrom = 4.8, PaneTo = 10.64, Doors = [4.3], Row = "11111111 11111111",
        });
        Add("SF34", saab with
        {
            Length = 19.73, TailLong = 7,
            Lines = new("0 -.61,.42 -.22,.91 .12,1.5 .45,1.88 .77,2.43 1.06,2.85 1.14,3.4 1.155", "0 -.61,.12 -.84,.42 -1.01,.9 -1.1,2.1 -1.155", "0 0,.05 .2,.2 .42,.5 .66,1 .88,1.5 1,2 1.08,3 1.155,4.2 1.155",
                "0 .33,.55 .5,1.8 .8,3.9 1.09,5.5 1.155", "0 .15,.6 -.05,1.8 -.39,3.6 -.78,5.5 -1.1,6.7 -1.155", "0 .12,.6 .25,1.8 .5,3.6 .85,5.5 1.1,6.7 1.155", 3.1, "2 .38 40 .35 36 .7 2 .76,46 .33 84 .25 76 .68 43 .7"),
            WingAt = 8.1, FinHigh = 3.6, FinRoot = 3.1, FinTip = 1.2, FinSweep = 37.4, FinBack = 0.7, Ridge = 3.6, RidgeHigh = 0.8, StabSpan = 9.25, StabRise = 14,
            Pitch = 0.614, PaneFrom = 5.09, PaneTo = 13.07, Doors = [4.4], PaneY = 0.32,
        });
        Add("E120", saab with
        {
            Length = 20.07, Wide = 2.28, High = 2.28, TailLong = 6.4,
            Lines = new("0 -.96,.7 -.56,1.46 -.2,2.2 .11,2.7 .43,3.3 .87,3.86 1.04,4.75 1.14", "0 -.96,.25 -1.1,.7 -1.14,4.2 -1.14", "0 0,.06 .15,.3 .35,.7 .55,1.5 .82,2.3 1,3.2 1.12,4.2 1.14",
                "0 .72,1 .9,2.2 1.08,3 1.14", "0 .3,1.4 -.14,3 -.58,4.5 -1.02,6.3 -1.14", "0 .08,1.4 .35,3 .75,4.5 1.03,6.3 1.14", 3.75, "2 .22 40 .2 36 .72 2 .78,46 .2 84 .18 76 .66 43 .7"),
            Span = 19.78, WingAt = 8.3, Root = 2.8, EngineAt = 3.29, PropWide = 3.2, FinHigh = 2.75, FinRoot = 3.28, FinTip = 1.75, FinSweep = 40.6, FinBack = 0, Ridge = 3, RidgeHigh = 0.76,
            StabSpan = 6.94, StabRoot = 1.8, StabTip = 0.9, StabSweep = 20, StabUp = 1, StabAt = 0.4, StabY = 3.75, StabRise = 0,
            Pitch = 0.81, PaneFrom = 4.27, PaneTo = 13.18, Doors = [4.4], PaneY = 0.33,
        });
        Add("SW4", saab with
        {
            Length = 18.09, Wide = 1.68, High = 1.7, TailLong = 5,
            Lines = new("0 -.29,.35 0,.8 .16,1.87 .31,2.7 .38,3.2 .71,3.66 .84,4.2 .85", "0 -.29,.24 -.5,.8 -.66,1.9 -.78,3.5 -.85", "0 0,.06 .1,.24 .25,.8 .44,1.9 .63,2.8 .76,3.6 .84,4.2 .84",
                "0 .2,1.6 .6,3 .8,4.2 .85", "0 -.1,.5 -.12,1.6 -.4,3.2 -.82,4 -.85", "0 .06,.5 .15,1.6 .42,3.2 .73,4.4 .84", 3.75, "2 .42 40 .38 36 .68 2 .74,46 .36 84 .34 76 .62 43 .66"),
            Span = 17.37, WingAt = 7.5, Root = 2.6, Mid = 1.95, Tip = 1, EngineAt = 2.3, EngineWide = 0.7, PropWide = 2.69, FinHigh = 2.2, FinRoot = 1.85, FinTip = 0.74, FinSweep = 37, FinBack = 0, Ridge = 2.4, RidgeHigh = 0.45,
            StabSpan = 4.64, StabRoot = 1.5, StabTip = 0.75, StabSweep = 20, StabUp = 0.2, StabAt = 0.9, StabY = 0.95, StabRise = 0,
            Pitch = 0.707, PaneFrom = 5.07, PaneTo = 11.43, Doors = [4.5], PaneY = 0.39,
        });
        Add("SB20", all["SF34"] with { Length = 27.28, Span = 24.76, WingAt = 11.7, PaneTo = 20.44, Blades = 6, PropWide = 3.81, EngineAt = 4.1, StabSpan = 10.36 });
        Add("BE9L,BE9T,BE10", king with
        {
            Oval = true, Length = 10.83, Wide = 1.37, High = 1.87,
            Lines = new("0 -.173,.138 0,.934 .346,1.592 .554,2.215 .779,3.01 .934,5.087 .9,5.779 .865", "0 -.173,.138 -.346,.554 -.623,1.592 -.9,5.087 -.934", "0 0,.06 .082,.2 .194,.5 .32,1 .448,1.5 .547,2 .614,2.5 .659,3 .685,3.6 .685,4.2 .685",
                "0 0,1.107 .519,1.661 .761,4.567 .865", "0 -.104,1.107 -.381,2.491 -.657,5.26 -.934", "0 .044,.3 .128,1 .314,2 .497,3 .562,4 .61,5 .652,6 .685", 3.1, "2 .484 35 .346 28 .761 2 .796,41 .346 79 .311 75 .709 37 .727"),
            Span = 15.32, WingAt = 3.32, Root = 2.2, Mid = 1.95, Tip = 0.95, Sweep = 3, Rise = 7, WingY = -0.7, End = WingEnd.Plain,
            FinHigh = 1.88, FinRoot = 1.88, FinTip = 0.98, FinSweep = 39.67, FinBack = 0.17,
            StabSpan = 5.26, StabRoot = 1.35, StabTip = 0.75, StabSweep = 38.64, StabUp = 0.06, StabAt = 2.32, StabY = 0.31, StabRise = 0,
            Pitch = 0.48, PaneWide = 0.35, PaneHigh = 0.4, PaneY = 0.42, PaneFrom = 3.39, PaneTo = 6.78, Doors = [5.4], Row = "1110101 1110101",
        });
        Add("PC12", king with
        {
            Oval = true, Length = 14.4, Wide = 1.62, High = 1.83,
            Lines = new("0 .007,.158 .257,.728 .401,2.57 .489,3.447 .84,4.105 .914,7.482 .914", "0 .007,.246 -.344,.904 -.651,1.912 -.871,4.105 -.914,7.482 -.871", "0 0,.06 .116,.2 .296,.5 .412,1 .531,1.5 .585,2 .632,2.5 .646,3 .719,3.6 .8,4.2 .81",
                "0 .257,1.798 .59,3.991 .809,5.307 .914", "0 .007,.921 -.125,2.412 -.388,3.86 -.726,5.307 -.871", "0 .122,.3 .168,1 .272,2 .424,3 .558,4 .692,5 .768,6 .81", 3.7, "2 .489 33 .445 20 .752 2 .73,41 .401 80 .401 63 .774 6 .774"),
            Span = 16.28, WingAt = 4.89, Root = 2.2, Mid = 1.9, Tip = 0.95, Sweep = 2, Rise = 5, WingY = -0.86, End = WingEnd.Sharklet, EndHigh = 0.7,
            FinHigh = 1.81, FinRoot = 2.05, FinTip = 1.8, FinSweep = 31.22, FinBack = -0.03,
            StabSpan = 5.2, StabRoot = 1.7, StabTip = 0.95, StabSweep = 22.34, StabUp = 1, StabAt = 0.7, StabY = 2.2, StabRise = 0,
            Pitch = 0.79, PaneWide = 0.35, PaneHigh = 0.46, PaneY = 0.42, PaneFrom = 4.46, PaneTo = 7.61, Doors = [4.19], Row = "1111 1111", Power = Power.Nose, Engines = 1, Blades = 5, PropWide = 2.67,
        });
        Add("TBM9,TBM8,TBM7", king with
        {
            Length = 10.73, Wide = 1.35, High = 1.79,
            Lines = new("0 -.158,.386 .158,1.228 .263,2.386 .344,2.982 .695,3.439 .895,5.684 .895", "0 -.158,.105 -.474,.386 -.614,1.474 -.86,4.035 -.895", "0 0,.06 .12,.2 .243,.5 .352,1 .415,1.5 .47,2 .485,2.5 .519,3 .62,3.6 .675,4.2 .675",
                "0 .649,1.86 .8,3.368 .895", "0 .404,.807 -.263,2.456 -.614,3.86 -.789,5.018 -.895", "0 .102,.3 .208,1 .401,2 .508,3 .59,4 .642,5 .674,6 .675", 4.23, "2 .333 30 .298 34 .737 2 .737,41 .281 79 .263 75 .649 47 .649"),
            Span = 12.83, WingAt = 3.4, Root = 1.9, Mid = 1.65, Tip = 0.85, Sweep = 4, Rise = 6.5, WingY = -0.8, End = WingEnd.Sharklet, EndHigh = 0.5,
            FinHigh = 2.08, FinRoot = 1.97, FinTip = 0.67, FinSweep = 42.88, FinBack = -0.11,
            StabSpan = 4.98, StabRoot = 1.35, StabTip = 0.7, StabSweep = 29.35, StabUp = 0.06, StabAt = 0.74, StabY = 0.61, StabRise = 0,
            Pitch = 0.67, PaneWide = 0.28, PaneHigh = 0.39, PaneY = 0.47, PaneFrom = 4.19, PaneTo = 6.19, Doors = [7.54], Row = "111 1111", Power = Power.Nose, Engines = 1, Blades = 5, PropWide = 2.31,
        });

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
