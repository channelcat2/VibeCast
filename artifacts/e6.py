import re
def sub(f,pairs):
    t=open(f,encoding='utf-8-sig').read(); crlf='\r\n' in t; t=t.replace('\r\n','\n')
    for a,b in pairs:
        assert t.count(a)==1,(f,t.count(a),a[:90]); t=t.replace(a,b)
    open(f,'w',encoding='utf-8',newline='\r\n' if crlf else '\n').write(t)
f='src/VibeCast.Core/CabinMesh.cs'; t=open(f).read()
t=t.replace('private void Block(Vector3 mid, double s, double y, double w, Inside stuff, double more = 0) => Block(mid, new','private void Box(Vector3 mid, double s, double y, double w, Inside stuff, double more = 0) => Block(mid, new')
def args(m):
    # count top-level commas of a call
    s=m.string; i=m.end(); d=1; n=0; j=i; parts=[]; last=i
    while d:
        c=s[j]
        if c in '([': d+=1
        elif c in ')]': d-=1
        elif c==',' and d==1: parts.append(s[last:j].strip()); last=j+1
        j+=1
    return parts
out='';pos=0
for m in re.finditer(r'\bBlock\(',t):
    p=args(m)
    if len(p)>1 and re.match(r'^[0-9z]|^tall|^strip',p[1]) and not p[1].startswith('Vector') : out+=t[pos:m.start()]+'Box('; pos=m.end()
t=out+t[pos:]
t=t.replace('Vector3.CatmullRom(p0, p1, p2, p3, k / 6f)','Curve(p0, p1, p2, p3, k / 6f)').replace('        private void Ball(','''        private static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) => 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - 3 * c + d - a) * t * t * t);
        private void Ball(''')
open(f,'w',newline='\n').write(t)

T='src/VibeCast/Themes/'
sub(T+'planes.hlsl',[
('''    float4 How;         // 1 when it has a skin of its own, 1 when Shadow is of it, and half of what Shadow shows.
};''','''    float4 How;         // 1 when it has a skin of its own, 1 when Shadow is of it, and half of what Shadow shows.
    float4 Seat;        // Where in it the camera is, when the last one is 1.
    float4 Dials, Dials1; // Up, to the right, where it flies to, how fast. Then how high, how it climbs, and the time in seconds.
};'''),
('''cbuffer Frame : register(b5) { float4 F[48]; }; // See Say() in PlaneMesh.cs.''','''cbuffer Frame : register(b5) { float4 F[48]; }; // See Say() in PlaneMesh.cs, and for the last three CabinMesh.cs.'''),
('''float4 seenat(View e, float3 w, float nearer)
{
    float3 v = w - e.o; float z = dot(v, e.f);''','''/// From the camera to a place on it. In the cockpit both are too near for their places in the world.
float3 fromeye(View e, float3 p)
{
    if (Seat.w > 0.5) { p -= Seat.xyz; return (AX.xyz * p.x + AY.xyz * p.y + AZ.xyz * p.z) * At.w; }
    return At.xyz - e.o + (AX.xyz * p.x + AY.xyz * p.y + AZ.xyz * p.z) * At.w;
}
float4 seenat(View e, float3 v, float nearer)
{
    float z = dot(v, e.f);'''),
('''    float3 w = At.xyz + (AX.xyz * c.p.x + AY.xyz * c.p.y + AZ.xyz * c.p.z) * At.w;
    // Thin parts far away would come and go between the pixels, so they are a bit thicker there.
    float px = dot(w - e.o, e.f) * Size.w / e.k / At.w;
''','''    // Thin parts far away would come and go between the pixels, so they are a bit thicker there.
    float px = dot(fromeye(e, c.p), e.f) * Size.w / e.k / At.w;
'''),
('''    w = At.xyz + (AX.xyz * p.x + AY.xyz * p.y + AZ.xyz * p.z) * At.w;
    b.at = seenat(e, w, 0); b.p''','''    b.at = seenat(e, fromeye(e, p), 0); b.p'''),
('''    float3 a = normalize(cross(abs(to.y)''','''    p -= F[47].xyz;
    float3 a = normalize(cross(abs(to.y)'''),
('''float4 Shade(uint i : SV_VertexID) : SV_Position { float3 q = bylight(Corners[i].p, Key.xyz, How.z); return float4(q.xy, q.z * 0.5 + 0.5, 1); }''','''struct Dim { float4 at : SV_Position; float3 p : TEXCOORD0; nointerpolation float stuff : TEXCOORD1; };
Dim Shade(uint i : SV_VertexID) { Dim o; float3 q = bylight(Corners[i].p, Key.xyz, How.z); o.at = float4(q.xy, q.z * 0.5 + 0.5, 1); o.p = Corners[i].p; o.stuff = Corners[i].stuff; return o; }'''),
('''    OutOpen[id.x] += float2(w * (gap < How.z * 0.004 ? 1 : saturate(gap / (How.z * 1.1)) * 0.75), w);''','''    OutOpen[id.x] += float2(w * (gap < How.z * 0.004 ? 1 : F[47].w > 0.5 ? 0 : saturate(gap / (How.z * 1.1)) * 0.75), w);'''),
('''Paint1 hullpaint(Bit b''','''/// Light comes into a cockpit through its windows.
void Cut(Dim o) { if (abs(o.stuff - 32) < 0.5 && lookout(o.p, F[0].x * 0.5 - o.p.x, 0.01).x > 0.5 || o.stuff > 41.5 && o.stuff < 42.5) discard; }

Paint1 hullpaint(Bit b'''),
('''    float3 w = At.xyz + (AX.xyz * b.p.x + AY.xyz * b.p.y + AZ.xyz * b.p.z) * At.w, d = w - e.o; float far''','''    float3 d = fromeye(e, b.p); float far'''),
('''    float facing1 = dot(n, -d), wide''','''    if (Seat.w > 0.5 && b.stuff < 1.5 && dot(n, d) > 0) discard; // From the inside it is the cockpit that one sees.
    float facing1 = dot(n, -d), wide'''),
('''    float3 w = At.xyz + (AX.xyz * p.x + AY.xyz * p.y + AZ.xyz * p.z) * At.w; float z = max(dot(w - e.o, e.f), 1e-4);''','''    float3 w = fromeye(e, p); float z = max(dot(w, e.f), 1e-4);'''),
('''- normalize(w - e.o) * 0.30 * At.w;''','''- normalize(w) * 0.30 * At.w;'''),
('b.how = float2(length(w - e.o), 0);','b.how = float2(length(w), 0);'),
('''// ---- From many samples to one ----
''','''#include "cabin.hlsli"

// ---- From many samples to one ----
'''),
])
sub(T+'ThemePlanes.cs',[
('public Vector4 At, X, Y, Z, Key, How; }','public Vector4 At, X, Y, Z, Key, How, Seat, Dials, Dials1; }'),
('''        public long Used;
''','''        public long Used;
        /// <summary>It is the inside of a cockpit, with light only from its windows.</summary>
        public bool Inside;
'''),
('private nint _body, _shade,','private nint _cabin, _cut, _body, _shade,'),
('''        if (_lampAt == 0)''','''        if (_cut == 0) _cut = Program("Cut", "ps_5_0");
        if (_lampAt == 0)'''),
('foreach (var p in new[] { _body, _shade','foreach (var p in new[] { _cabin, _cut, _body, _shade'),
('        _body = _shade =','        _cabin = _cut = _body = _shade ='),
('''    private Model Load(''','''    private const int Cabins = 10000;
    /// <summary>The cockpit of that type, as soon as it is made.</summary>
    private Model? TakeCabin(int frame)
    {
        var key = (Cabins + frame, true);
        if (!_models.TryGetValue(key, out var m))
        {
            if (Patient) _meshes[key] = CabinMesh.Of(Airframe.Every[frame]);
            else if (_meshes.TryAdd(key, null)) Task.Run(() => _meshes[key] = CabinMesh.Of(Airframe.Every[frame]));
            if (_meshes[key] is not { } made) return null;
            _models[key] = m = Load(made, Airframe.Every[frame]);
            (m.Inside, m.Around) = (true, 3.0f);
            _meshes.TryRemove(key, out _);
            if (_models.Where(x => x.Value.Inside && x.Value != m).ToList() is { Count: > 1 } many) { var old = many.MinBy(x => x.Value.Used); old.Value.Free(); _models.Remove(old.Key); }
        }
        if (_cabin == 0) _cabin = Program("Cabin", "ps_5_0");
        m.Used = ++_drawn;
        return m;
    }

    private Model Load('''),
('''        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, 0, 0, 0);
        ((delegate* unmanaged<nint, nint, uint, void>)At(c, 36))(c, _depthOn, 0);
        Say''','''        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, m.Inside ? _cut : 0, 0, 0);
        ((delegate* unmanaged<nint, nint, uint, void>)At(c, 36))(c, _depthOn, 0);
        Say'''),
('nint none = 0, write = m.OpenWrite, craft = _craft;','nint none = 0, write = m.OpenWrite, craft = _craft, frame = m.Frame;'),
('''            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 71))(c, 4, 1, &craft);
''','''            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 71))(c, 4, 1, &craft);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 71))(c, 5, 1, &frame);
'''),
('fine && _models.Where(x => x.Key.Item2)','fine && _models.Where(x => x.Key.Item2 && !x.Value.Inside)'),
('''    public string? Number { get; set; }
''','''    public string? Number { get; set; }
    /// <summary>What the screens in its cockpit say: knots, feet, feet a minute, and the time of day in seconds.</summary>
    public Vector4 Dials { get; set; }
    private Layer? _glyphs;
'''),
('''        var lines = new List<int>();
''','''        var lines = new List<int>();
        (Craft Craft, Model Model)? cabin = null;
'''),
('''            all.Add((new()
            {''','''            // In its cockpit both the room and what is to be seen of the wings from there are drawn from the seat.
            Vector4 seat = default;
            if (look.Z > 0.5f && TakeCabin((int)(way.W + 0.5f)) is { } room)
            {
                var a = Airframe.Every[(int)(way.W + 0.5f)]; var scale = size / ((float)a.Length / 2); var o = CabinMesh.Seat(a);
                var from = new Vector3(Vector3.Dot(-v, x), Vector3.Dot(-v, y), Vector3.Dot(-v, z)) / scale;
                // Places in the world are not exact enough for a room.
                if (Vector3.Distance(from, o) < 0.02f) from = o;
                seat = new(from, 1);
                cabin = (new() { At = new(Three(where), scale), X = new(x, more.Y), Y = new(y, look.X), Z = new(z, more.Z), Key = new(Vector3.Dot(key, x), Vector3.Dot(key, y), Vector3.Dot(key, z), 0), How = new(0, 1, room.Around, 0), Seat = seat, Dials = new(way.Y, way.Z, way.X, Dials.X), Dials1 = new(Dials.Y, Dials.Z, Dials.W, 0) }, room);
            }
            else if (look.Z > 0.5f) continue;
            all.Add((new()
            {
                Seat = seat,'''),
('''        // The nearest one casts''','''        if (cabin is { } r) { if (r.Model.Known < Directions) Learn(r.Model, Patient ? Directions : 8); Shadow(r.Model, _shadow!, Three(r.Craft.Key)); shaded = r.Model; }
        // The nearest one casts'''),
('if (all.Count > 0 && all[0] is var first','if (cabin is null && all.Count > 0 && all[0] is var first'),
('''        // Then what is not solid.
''','''        if (cabin is { } inside)
        {
            _glyphs ??= Pictures([PlaneSkins.Glyphs], PlaneSkins.GlyphsWidth, PlaneSkins.GlyphsHeight, 61, 1);
            nint glyphs = _glyphs.View;
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 17, 1, &glyphs);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _cabin, 0, 0);
            Say(inside.Craft); Use(inside.Model); Triangles(0, inside.Model.Solid);
        }
        // Then what is not solid.
'''),
('_tails, _tail, _words }) l','_tails, _tail, _words, _glyphs }) l'),
('_tails = _tail = _words = null;','_tails = _tail = _words = _glyphs = null;'),
('    private static (Vector3 X, Vector3 Y, Vector3 Z) Axes','    public static (Vector3 X, Vector3 Y, Vector3 Z) Axes'),
])
sub(T+'PlaneSkins.cs',[('''    private static Thread Drawing(''','''    public const int GlyphsWidth = 512, GlyphsHeight = 192;
    /// <summary>Letters and digits for the screens of cockpits, from the space on, sixteen in a row.</summary>
    public static byte[] Glyphs => Letters.Value;
    private static readonly Lazy<byte[]> Letters = new(() =>
    {
        var one = new byte[GlyphsWidth * GlyphsHeight];
        Drawing(() =>
        {
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
                for (var i = 1; i < 64; i++)
                {
                    var t = new FormattedText(((char)(32 + i)).ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 42, Brushes.White, 1);
                    d.DrawText(t, new(i % 16 * 32 + 16 - t.Width / 2, i / 16 * 48 + 24 - t.Height / 2));
                }
            var dots = Pixels(v, GlyphsWidth, GlyphsHeight);
            for (var i = 0; i < one.Length; i++) one[i] = dots[i * 4 + 3];
        }).Join();
        return one;
    });

    private static Thread Drawing(''')])
t=open(T+'PlaneSkins.cs').read()
t=t.replace('''    /// <summary>WPF leaves something behind in each thread that draws with it. So this one ends again.</summary>
    public const int GlyphsWidth''','''    public const int GlyphsWidth''').replace('''    private static Thread Drawing(''','''    /// <summary>WPF leaves something behind in each thread that draws with it. So this one ends again.</summary>
    private static Thread Drawing(''')
open(T+'PlaneSkins.cs','w',newline='\n').write(t)
# interface
sub(T+'OutsideView.cs',[('''    int Fill(Vector4[] things, double t, double free);
''','''    int Fill(Vector4[] things, double t, double free);
    /// <summary>The one that the camera is with.</summary>
    Aircraft? Focus { get; }
'''),('''    /// <summary>What is written on the one that the camera is with.</summary>
    public string? Number => _director.Target?.Plane.Registration;
''','''    public Aircraft? Focus => _director.Target;
''')])
sub(T+'ThemeView.cs',[('''        worker.Number = _outside.Number;
''','''        if (_theme.Outside && _outside.Focus is { } s) (worker.Number, worker.Dials) = (s.Plane.Registration, new((float)s.Plane.Knots, (float)s.Plane.Feet, (float)s.Plane.Climb, (float)DateTime.UtcNow.TimeOfDay.TotalSeconds));
'''),
('public volatile string? Number;','public string? Number;\n        /// <summary>See <see cref="ThemePainter.Dials"/>.</summary>\n        public Vector4 Dials;'),
('painter.Number = Number;','(painter.Number, painter.Dials) = (Number, Dials);')])
sub('src/VibeCast/Planes/PlanesScreen.cs',[('''    int IOutside.Fill(''','''    Aircraft? IOutside.Focus => _director.Target;

    int IOutside.Fill(''')])
sub(T+'PlaneScene.cs',[
('''            var q = s.P + s.Way * s.Half * 0.9f + Vector3.UnitY * s.Half * 0.12f;
            return new(q, PlaneCamera.Way(s.Heading + _turn, -0.13f + _up), s.Bank, 1.0f / Math.Clamp(_zoom, 0.6f, 1.6f));
''','''            // In the seat between the pilots. The room stays as it is on the page, and the world leans.
            var (x, y, z) = ThemePainter.Axes(s.Heading, PlaneScene.Climb(s), s.Bank);
            var seat = CabinMesh.Seat(s.Frame) * (s.Half / ((float)s.Frame.Length / 2));
            var (st, ct) = MathF.SinCos(_turn); var (su, cu) = MathF.SinCos(Math.Clamp(-0.20f + _up, -1.2f, 1.2f));
            var ahead = (x * ct + z * st) * cu + y * su; var over = y * cu - (x * ct + z * st) * su;
            var plain = new PlaneCamera(s.P, ahead);
            return new(s.P + x * seat.X + y * seat.Y + z * seat.Z, ahead, MathF.Atan2(-Vector3.Dot(over, plain.Right), Vector3.Dot(over, plain.Up)), 0.74f / Math.Clamp(_zoom, 0.6f, 1.6f));
'''),
('''            var seen = s.Seen * (s ==''','''            var seat = s == director.Target && director.View == PlaneView.Cockpit ? Math.Clamp((director.Arrived - 0.90f) / 0.08f, 0, 1) : 0;
            if (seat > 0) size = s.Half;
            var seen = seat > 0 ? s.Seen * seat : s.Seen * (s =='''),
('''            var climb = Math.Clamp((float)s.Plane.Climb / 9000, -0.25f, 0.25f);
''','''            var climb = Climb(s);
'''),
('new(s.Livery, s == director.Target ? 1 : 0, 0, 0)','new(s.Livery, s == director.Target ? 1 : 0, seat > 0 ? 1 : 0, 0)'),
('''    /// <summary>What is particular about one of them.</summary>''','''    /// <summary>How far its nose points up, in radians.</summary>
    public static float Climb(Aircraft s) => Math.Clamp((float)s.Plane.Climb / 9000, -0.25f, 0.25f);

    /// <summary>What is particular about one of them.</summary>'''),
])
sub('tools/ThemeShots/Program.cs',[
('new(turn, 0.04f, bank, Airframe.Known(near)!.Number)','new(turn, climb, bank, Airframe.Known(near)!.Number)'),
('float turn, int code, float bank, float far)','float turn, int code, float bank, float far, float climb, bool inside)'),
])
