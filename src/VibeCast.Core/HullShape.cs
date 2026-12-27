namespace VibeCast.Core;

/// <summary>A pane of the windows in front, by its four corners.</summary>
/// <param name="Around">The corners are given by how far one turns from straight ahead to see them, in degrees, as from a point in the middle between the pilots.
/// Otherwise by how far they are from the nose. The second number is how high, both in metres.</param>
/// <param name="Oval">It is round, and as large as those corners say.</param>
public readonly record struct Pane(bool Around, double A0, double Y0, double A1, double Y1, double A2, double Y2, double A3, double Y3, double Step = 0, int More = 0, bool Oval = false);

/// <summary>The lines of a hull as measured in photos from the side and in drawings, in metres from the middle of the round part.</summary>
/// <param name="Up">Its upper line at the nose, as pairs of how far from the nose and how high. Then the lower one, and how wide half of it is.</param>
/// <param name="TailUp">The same for its end, from there on forward.</param>
/// <param name="Eye">Where the middle of the pilots' windows is, from the nose.</param>
/// <param name="Panes">Those windows on one side, each by four corners: the lower one in front, the lower one behind, and the upper ones back again. In degrees from straight ahead, seen from that middle, and how high.</param>
public sealed record HullLines(string Up, string Down, string Side, string TailUp, string TailDown, string TailSide, double Eye, string Panes);

/// <summary>The hull of an aircraft: how high, how low and how wide it is at each distance from the nose.</summary>
public sealed class HullShape
{
    /// <summary>A curve through points that never swings beyond them. At a blunt nose it begins round.</summary>
    internal sealed class Curve
    {
        private readonly double[] _x, _y, _m;
        public Curve(IReadOnlyList<(double X, double Y)> all)
        {
            var n = all.Count;
            (_x, _y, _m) = (all.Select(p => Math.Sqrt(Math.Max(p.X, 0))).ToArray(), all.Select(p => p.Y).ToArray(), new double[n]);
            var d = new double[n - 1];
            for (var i = 0; i < n - 1; i++) d[i] = (_y[i + 1] - _y[i]) / (_x[i + 1] - _x[i]);
            (_m[0], _m[n - 1]) = (d[0], d[n - 2]);
            for (var i = 1; i < n - 1; i++) _m[i] = d[i - 1] * d[i] <= 0 ? 0 : 2 * d[i - 1] * d[i] / (d[i - 1] + d[i]);
        }
        public double At(double at)
        {
            var x = Math.Sqrt(Math.Max(at, 0));
            if (x <= _x[0]) return _y[0];
            if (x >= _x[^1]) return _y[^1];
            var i = Array.BinarySearch(_x, x); if (i < 0) i = ~i - 1; i = Math.Clamp(i, 0, _x.Length - 2);
            var h = _x[i + 1] - _x[i]; var t = (x - _x[i]) / h;
            return _y[i] * (1 + 2 * t) * (1 - t) * (1 - t) + _m[i] * h * t * (1 - t) * (1 - t) + _y[i + 1] * t * t * (3 - 2 * t) + _m[i + 1] * h * t * t * (t - 1);
        }
    }

    // How each nose is shaped: metres from its tip, and how high its upper and its lower line are there, where 1 is as high as the hull behind it.
    private static readonly Dictionary<NoseShape, (double Long, string Up, string Down, double Eye)> Noses = new()
    {
        [NoseShape.Boeing] = (5.6, "0 -.17,.08 -.02,.3 .09,.8 .22,1.35 .33,1.75 .53,2.15 .74,2.7 .87,3.6 .955,5.6 1", "0 -.17,.08 -.32,.3 -.43,.8 -.58,1.5 -.73,2.5 -.87,3.8 -.96,5.6 -1", 2.55),
        [NoseShape.Airbus] = (6.0, "0 -.24,.08 -.06,.3 .07,.8 .24,1.4 .38,1.9 .56,2.45 .76,3.1 .885,4.2 .965,6 1", "0 -.24,.08 -.40,.3 -.53,.8 -.68,1.5 -.80,2.6 -.91,4 -.98,6 -1", 2.75),
        [NoseShape.Smooth] = (9.4, "0 -.30,.12 -.12,.5 .07,1.2 .28,2.2 .51,3.2 .69,4.5 .84,6.2 .94,9.4 1", "0 -.30,.12 -.45,.5 -.58,1.2 -.70,2.5 -.83,4.5 -.94,9.4 -1", 3.7),
        [NoseShape.Wide] = (9.6, "0 -.26,.12 -.10,.5 .06,1.2 .22,2.0 .35,2.8 .55,3.6 .72,4.8 .86,6.6 .955,9.6 1", "0 -.26,.12 -.42,.5 -.56,1.3 -.69,2.8 -.83,5 -.94,9.6 -1", 3.75),
        [NoseShape.Droop] = (6.4, "0 -.48,.08 -.32,.3 -.2,.9 -.02,1.6 .2,2.1 .42,2.7 .66,3.5 .84,4.8 .955,6.4 1", "0 -.48,.08 -.62,.3 -.72,1 -.84,2.2 -.94,4 -.99,6.4 -1", 2.85),
        [NoseShape.Jumbo] = (12, "0 -.30,.15 -.14,.6 .04,1.4 .25,2.5 .50,3.6 .73,4.6 .90,5.6 1.07,6.6 1.19,8 1.28,10 1.32,12 1.33", "0 -.30,.15 -.47,.6 -.6,1.6 -.74,3.5 -.88,6.5 -.97,12 -1", 6.6),
        [NoseShape.Double] = (12.4, "0 -.42,.15 -.28,.6 -.12,1.4 .02,2.2 .12,3.2 .30,4.4 .53,5.8 .72,7.6 .87,9.8 .96,12.4 1", "0 -.42,.15 -.56,.6 -.67,1.6 -.78,3.4 -.9,6.5 -.98,12.4 -1", 4.4),
        [NoseShape.Slim] = (4.4, "0 -.25,.06 -.13,.3 0,.8 .14,1.3 .26,1.7 .46,2.15 .72,2.7 .88,3.5 .97,4.4 1", "0 -.25,.06 -.38,.3 -.5,.8 -.66,1.6 -.82,2.8 -.95,4.4 -1", 2.4),
        [NoseShape.Blunt] = (4.8, "0 -.2,.06 -.04,.3 .12,.8 .3,1.2 .42,1.7 .62,2.2 .80,2.9 .92,3.8 .98,4.8 1", "0 -.2,.06 -.36,.3 -.52,.8 -.7,1.6 -.86,3 -.97,4.8 -1", 2.35),
        [NoseShape.Turbo] = (4.0, "0 -.3,.06 -.18,.3 -.03,.8 .12,1.25 .27,1.6 .5,2.0 .76,2.5 .92,3.2 .985,4 1", "0 -.3,.06 -.43,.3 -.56,.8 -.72,1.6 -.87,2.8 -.97,4 -1", 2.25),
        [NoseShape.Heavy] = (8.6, "0 -.35,.12 -.16,.5 0,1.2 .16,1.9 .3,2.8 .55,3.8 .76,5.2 .91,7 .98,8.6 1", "0 -.35,.12 -.52,.5 -.66,1.4 -.82,3 -.94,5.5 -.99,8.6 -1", 3.9),
        [NoseShape.Douglas] = (5.4, "0 -.2,.06 -.07,.3 .05,1 .2,1.6 .3,2.0 .5,2.5 .73,3.2 .89,4.2 .97,5.4 1", "0 -.2,.06 -.33,.3 -.45,1 -.63,2 -.82,3.5 -.96,5.4 -1", 2.85),
        [NoseShape.King] = (3.4, "0 -.15,.05 -.05,.3 .05,1.0 .2,1.55 .3,2.0 .6,2.5 .86,3 .97,3.4 1", "0 -.15,.05 -.27,.3 -.4,1 -.62,2 -.86,3.4 -1", 2.6),
        [NoseShape.Fighter] = (4.6, "0 0,.3 .06,1.5 .3,2.4 .42,3.0 .9,3.6 1.25,4.6 1.3", "0 0,.3 -.08,1.5 -.4,3 -.75,4.6 -1", 3.4),
    };
    // Small ones, all of the hull: how far from the nose, where 1 is its length, then how high, how low and how wide.
    private static readonly Dictionary<NoseShape, (string All, double Eye)> Hulls = new()
    {
        [NoseShape.Cub] = (".036 .05 -.45 .55,.054 .15 -.62 .75,.11 .25 -.75 .90,.18 .32 -.85 .96,.212 .37 -.88 .98,.284 1 -.95 1,.36 1.02 -.96 1,.48 .96 -.92 .97,.57 .64 -.74 .80,.72 .38 -.42 .50,.89 .15 -.15 .24,.985 .05 -.02 .08", 0.33),
        [NoseShape.Low] = (".038 .1 -.4 .55,.062 .2 -.55 .75,.14 .35 -.75 .9,.24 .42 -.9 .97,.275 .46 -.93 .98,.345 1 -1 1,.45 1.03 -1 1,.60 .64 -.82 .85,.745 .34 -.45 .52,.91 .12 -.12 .22,.99 .04 0 .08", 0.385),
        [NoseShape.Sail] = ("0 -.1 -.1 .01,.015 .1 -.35 .3,.073 .45 -.7 .7,.176 .9 -.95 .97,.265 1 -1 1,.38 .75 -.85 .8,.50 .25 -.35 .35,.735 .15 -.2 .22,.99 .1 -.1 .14", 0.2),
    };

    private static List<(double, double)> Read(string all) => all.Split(',').Select(p => p.Split(' ')).Select(p => (Of(p[0]), Of(p[1]))).ToList();
    private static double Of(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    private readonly Airframe _a;
    private readonly Curve _up, _down;
    private readonly Curve? _side;
    private readonly double _scale, _h, _w;
    private readonly Curve? _tailUp, _tailDown, _tailSide;
    /// <summary>Small ones are made of one curve from front to back.</summary>
    public bool Whole => _side is not null && _tailUp is null;
    /// <summary>Where their hull begins, behind the propeller.</summary>
    public double From { get; }
    /// <summary>Where the pilots' eyes are, from the nose, for <see cref="Pane"/>.</summary>
    public double Eye { get; }
    public Pane[] Panes { get; }

    public HullShape(Airframe a)
    {
        (_a, _h, _w) = (a, a.High / 2, a.Wide / 2);
        if (a.Own is { } own)
        {
            var rows = Copter.Read(own.Hull).Select(r => r.Of).ToList();
            // Its fin can reach further back than the hull, which ends here.
            if (rows[^1] is var end && a.Length > end[0] + 0.1) rows.Add([end[0] + 0.05, (end[1] + end[2]) / 2 + 0.0005, (end[1] + end[2]) / 2 - 0.0005, 0.0005]);
            (_up, _down, _side) = (new(rows.Select(r => (r[0], r[1] - own.Mid)).ToList()), new(rows.Select(r => (r[0], r[2] - own.Mid)).ToList()), new(rows.Select(r => (r[0], r[3])).ToList()));
            (_scale, _h, _w, Eye) = (1, 1, 1, own.Eye);
            Panes = [.. Copter.Read(own.Panes).Select(r => { var y = own.Mid; var p = r.Of; return new Pane(r.Kind == "T", p[0], p[1] - y, p[2], p[3] - y, p[4], p[5] - y, p[6], p[7] - y, p.Length > 9 ? p[8] : 0, p.Length > 9 ? (int)p[9] - 1 : 0); })];
            return;
        }
        if (Hulls.TryGetValue(a.Nose, out var hull))
        {
            var rows = hull.All.Split(',').Select(r => r.Split(' ').Select(Of).ToArray()).ToList();
            // With its engines on the wings it has a round nose instead of a propeller.
            if (a.Body != "") rows = a.Body.Split(',').Select(r => r.Split(' ').Select(Of).ToArray()).ToList();
            else if (a.Nose == NoseShape.Low && a.Power == Power.Props) rows = [[0.002, -0.10, -0.12, 0.02], [0.008, 0.02, -0.26, 0.20], [0.028, 0.12, -0.42, 0.42], [0.075, 0.24, -0.60, 0.70], .. rows.Skip(2)];
            (_up, _down, _side) = (new(rows.Select(r => (r[0], r[1])).ToList()), new(rows.Select(r => (r[0], r[2])).ToList()), new(rows.Select(r => (r[0], r[3])).ToList()));
            (_scale, From, Eye) = (1 / a.Length, rows[0][0] * a.Length, (a.Eye > 0 ? a.Eye : hull.Eye) * a.Length);
        }
        else if (a.Lines is { } l)
        {
            (_up, _down, _side, _tailUp, _tailDown, _tailSide) = (new(Read(l.Up)), new(Read(l.Down)), new(Read(l.Side)), new(Read(l.TailUp)), new(Read(l.TailDown)), new(Read(l.TailSide)));
            (_scale, Eye) = (1, l.Eye);
            Panes = [.. l.Panes.Split(',').Select(p => p.Split(' ').Select(Of).ToArray()).Select(p => new Pane(true, p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7]))];
            return;
        }
        else
        {
            var n = Noses[a.Nose];
            (_up, _down, _scale, Eye) = (new(Read(n.Up)), new(Read(n.Down)), n.Long / a.NoseLong, n.Eye * a.NoseLong / n.Long);
        }
        Panes = a.Glass == "" ? Look(a, _h) : [.. Copter.Read(a.Glass).Select(r =>
        {
            var p = r.Of; var x = r.Kind == "T" ? 1 : a.Length;
            return new Pane(r.Kind == "T", p[0] * x, p[1] * _h, p[2] * x, p[3] * _h, p[4] * x, p[5] * _h, p[6] * x, p[7] * _h, p.Length > 9 ? p[8] * x : 0, p.Length > 9 ? (int)p[9] - 1 : 0, r.Kind == "O");
        })];
    }

    private double Tail(double s) => Math.Clamp((s - (_a.Length - _a.TailLong)) / _a.TailLong, 0, 1);

    public double Top(double s)
    {
        if (_tailUp is not null) return Math.Min(_up.At(s), _tailUp.At(_a.Length - s));
        if (Whole) return _up.At(s * _scale) * _h;
        var y = _up.At(s * _scale);
        if (_a.Nose == NoseShape.Jumbo) { var u = Math.Clamp((s - _a.Upper) / 6, 0, 1); y -= 0.33 * u * u * (3 - 2 * u) * Math.Clamp((s - 8) / 4, 0, 1); }
        if (_a.Nose == NoseShape.Fighter) { var u = Math.Clamp((s - 4.6) / 3, 0, 1); y -= 0.3 * u * u * (3 - 2 * u); }
        var t = Tail(s);
        return (y + (_a.TailTip + Ends - y) * Math.Pow(t, 2.1)) * _h;
    }
    public double Bottom(double s)
    {
        if (_tailDown is not null) return Math.Max(_down.At(s), _tailDown.At(_a.Length - s));
        if (Whole) return _down.At(s * _scale) * _h;
        var t = Tail(s);
        var f = (Math.Sqrt(t * t + 0.05) - 0.2236) / 0.8011;
        var y = _down.At(s * _scale);
        return (y + (_a.TailTip - Ends - y) * f) * _h;
    }
    /// <summary>How thick the end of the hull is, where the small engine inside blows out.</summary>
    private double Ends => _a.Nose == NoseShape.Fighter ? 0.75 : 0.11;
    public double Half(double s)
    {
        if (_tailSide is not null) return Math.Min(_side!.At(s), _tailSide.At(_a.Length - s));
        if (Whole) return _side!.At(s * _scale) * _w;
        var u = Math.Clamp(s / _a.NoseLong, 0, 1);
        var nose = _a.Nose == NoseShape.Fighter ? Math.Pow(u, 0.7) : Math.Pow(1 - Math.Pow(1 - u, 2.3), _a.Nose is NoseShape.Boeing or NoseShape.Slim or NoseShape.Douglas or NoseShape.King ? 0.66 : 0.58);
        return nose * (1 - (1 - Ends * 1.05) * Math.Pow(Tail(s), _a.Form is PlaneForm.Airlifter or PlaneForm.Hercules ? 2.6 : 1.85)) * _w;
    }

    /// <summary>Where the hull is at this distance from the nose, in this direction: 0 is up, and a quarter of a turn is to the right.</summary>
    public (double Y, double Z) At(double s, double angle)
    {
        var (up, down, half) = (Top(s), Bottom(s), Math.Max(Half(s), 0.0005));
        var (sin, cos) = Math.SinCos(angle);
        var hump = _a.Nose == NoseShape.Jumbo && up > _h;
        var c = ((hump ? _h * Math.Min(1, up / _h) : up) + down) / 2;
        var tall = Math.Max(cos > 0 ? (hump ? _h : up) - c : c - down, 0.0005);
        // Small ones are nearly square, and the others round.
        var n = Whole && _a.Nose is NoseShape.Cub or NoseShape.Low ? 2.0 + 1.1 * Math.Clamp((s * _scale - 0.05) / 0.2, 0, 1) * Math.Clamp((0.8 - s * _scale) / 0.25, 0, 1) : _a.Own?.Square ?? 2.0;
        var r = Math.Pow(Math.Pow(Math.Abs(sin) / half, n) + Math.Pow(Math.Abs(cos) / tall, n), -1 / n);
        if (hump)
        {
            // The upper deck is a round of its own, which goes over softly into the one below.
            var round = _h * 0.71; var d = up - round - c; var under = round * round - d * d * sin * sin;
            if (under > 0) { var other = d * cos + Math.Sqrt(under); var k = 0.16 * _h; var h = Math.Clamp(0.5 + 0.5 * (other - r) / k, 0, 1); r = r + (other - r) * h + k * h * (1 - h) * 0.5; }
        }
        return (c + r * cos, r * sin);
    }

    /// <summary>The windows of the pilots, and the cabin of small ones.</summary>
    private static Pane[] Look(Airframe a, double h)
    {
        Pane Turn(double a0, double y0, double a1, double y1, double a2, double y2, double a3, double y3) => new(true, a0, y0 * h, a1, y1 * h, a2, y2 * h, a3, y3 * h);
        Pane Side(double s0, double y0, double s1, double y1, double s2, double y2, double s3, double y3) => new(false, s0 * a.Length, y0 * h, s1 * a.Length, y1 * h, s2 * a.Length, y2 * h, s3 * a.Length, y3 * h);
        // Each from its lower corner in front: below to the back, above there, and above in front.
        return a.Nose switch
        {
            NoseShape.Boeing => [Turn(1.5, .37, 45, .37, 43, .76, 1.5, .80), Turn(49, .37, 86, .40, 84, .76, 47, .76), Turn(90, .44, 113, .56, 108, .77, 88, .76)],
            NoseShape.Airbus => [Turn(1.5, .41, 43, .40, 41, .80, 1.5, .83), Turn(47, .40, 78, .40, 78, .80, 45, .80), Turn(82, .40, 101, .50, 101, .78, 82, .80)],
            NoseShape.Smooth => a.Form == PlaneForm.Wide && a.Id[0] == 'A'
                ? [Turn(1.5, .36, 41, .35, 41, .66, 1.5, .70), Turn(44, .35, 72, .36, 72, .67, 44, .66), Turn(75, .36, 98, .46, 96, .67, 75, .67)]
                : [Turn(1.2, .36, 53, .33, 52, .64, 1.2, .71), Turn(57, .33, 108, .47, 104, .62, 56, .65)],
            NoseShape.Wide => [Turn(1.5, .38, 40, .37, 39, .69, 1.5, .72), Turn(43.5, .37, 74, .38, 73, .70, 42.5, .69), Turn(77.5, .39, 103, .47, 101, .70, 76.5, .70)],
            NoseShape.Droop => [Turn(1.5, .26, 41, .25, 40, .66, 1.5, .69), Turn(45, .25, 76, .26, 75, .67, 44, .66), Turn(80, .27, 105, .37, 103, .67, 79, .67)],
            NoseShape.Jumbo => [Turn(1.5, .93, 39, .92, 38, 1.14, 1.5, 1.17), Turn(43, .92, 74, .92, 73, 1.14, 42, 1.14), Turn(78, .93, 100, .97, 98, 1.13, 77, 1.14)],
            NoseShape.Double => [Turn(1.5, .14, 40, .13, 39, .37, 1.5, .40), Turn(43, .13, 73, .14, 73, .37, 42, .37), Turn(76, .14, 98, .21, 97, .36, 76, .37)],
            NoseShape.Slim => [Turn(1.5, .30, 52, .30, 48, .72, 1.5, .78), Turn(56, .30, 96, .36, 92, .73, 53, .72)],
            NoseShape.Blunt => [Turn(1.5, .44, 48, .42, 46, .80, 1.5, .84), Turn(52, .42, 95, .47, 92, .79, 50, .80)],
            NoseShape.Turbo => [Turn(1.5, .30, 40, .30, 38, .78, 1.5, .82), Turn(45, .30, 82, .32, 80, .78, 43, .78), Turn(87, .33, 112, .42, 109, .77, 85, .78)],
            NoseShape.Heavy => [Turn(1.5, .34, 34, .34, 33, .68, 1.5, .70), Turn(37, .34, 64, .34, 63, .69, 36, .68), Turn(67, .34, 96, .36, 94, .69, 66, .69), Turn(12, .74, 40, .74, 38, .86, 12, .87)],
            NoseShape.Douglas => [Turn(1.5, .33, 40, .32, 38, .74, 1.5, .77), Turn(44, .32, 78, .34, 75, .75, 42, .74), Turn(82, .37, 108, .50, 104, .74, 80, .75)],
            NoseShape.King => [Turn(1.5, .34, 58, .33, 54, .82, 1.5, .87), Turn(63, .33, 112, .40, 106, .80, 58, .82)],
            NoseShape.Fighter => [Turn(-20, .46, 178, .62, 178, 1.40, -20, 1.40)],
            NoseShape.Cub => [Turn(-20, .42, 72, .40, 60, .93, -20, .97), Side(.255, .36, .385, .36, .378, .88, .300, .88), Side(.395, .36, .475, .40, .465, .86, .389, .88), Side(.487, .44, .560, .60, .535, .74, .478, .84)],
            NoseShape.Low => [Turn(-20, .50, 70, .46, 56, .93, -20, .97), Side(.310, .40, .425, .40, .420, .90, .352, .90), Side(.436, .40, .515, .42, .500, .86, .431, .90), Side(.526, .46, .575, .54, .555, .70, .513, .82)],
            NoseShape.Sail => [Turn(-20, .22, 180, .30, 180, 1.2, -20, 1.2)],
            _ => [],
        };
    }
}
