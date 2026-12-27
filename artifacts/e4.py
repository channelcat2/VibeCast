import re
def sub(f,pairs):
    t=open(f,encoding='utf-8-sig').read(); crlf='\r\n' in t; t=t.replace('\r\n','\n')
    for a,b in pairs:
        assert t.count(a)==1,(f,t.count(a),a[:80]); t=t.replace(a,b)
    open(f,'w',encoding='utf-8',newline='\r\n' if crlf else '\n').write(t)
T='src/VibeCast/Themes/'
t=open(T+'PlaneSkins.cs',encoding='utf-8').read().replace('\r\n','\n')
a=t.index('        // The ruff: tufts'); b=t.index('    /// <summary>A woman with a flower')
t=t[:a]+'''        // The ruff: tufts of fur that the wind moves, around the dark of the hood.
        e.In(800, 765, 1, r =>
        {
            for (var i = 0; i < 62; i++)
            {
                double Any(double k) { var x = Math.Sin(i * k + k) * 43758.5453; return x - Math.Floor(x); }
                var (a, long1, at, bend) = (-126 + i * 252.0 / 61 + (Any(3.1) - 0.5) * 3, 26 + Any(12.9) * 44, 282 + Any(7.7) * 26, -14 + Any(5.3) * 26);
                r.In(0, 0, 1, t => t.Fill(i % 4 == 0 ? 0x8FC3DAu : i % 4 == 2 ? 0xC9E0EAu : white, FormattableString.Invariant($"M -7,{-at:0} C -11,{-at - long1 * 0.4:0} {bend - 6:0},{-at - long1 * 0.7:0} {bend:0},{-at - long1:0} C {bend + 5:0},{-at - long1 * 0.6:0} 9,{-at - long1 * 0.3:0} 8,{-at + 5:0} Z")), a);
            }
        });
        // His face in the light, as in a print of two colours. The dark of the hood is what is not drawn: hair, brows, eyes that smile, and the lines beside his mouth.
        e.In(800, 780, 1.02, f =>
        {
            f.Fill(white, "M -134,-138 C -112,-206 -58,-240 6,-240 C 78,-240 128,-204 148,-136 C 128,-152 108,-150 92,-134 C 70,-112 44,-104 14,-104 C 8,-116 -4,-116 -10,-104 C -42,-104 -66,-114 -88,-132 C -102,-148 -120,-150 -134,-138 Z")
                .Line(navy, 5, "M -70,-160 C -30,-172 30,-172 74,-158").Line(navy, 4, "M -44,-136 C -20,-142 24,-142 48,-134");
            // His nose, and what is above his mouth.
            f.Fill(white, "M -15,-86 C -6,-94 8,-94 16,-86 C 16,-50 22,-14 40,16 C 56,40 44,58 24,52 C 12,64 -12,64 -22,52 C -44,58 -56,40 -40,16 C -22,-14 -16,-50 -15,-86 Z").Line(navy, 6, "M -30,40 C -22,32 -12,34 -8,46").Line(navy, 6, "M 30,40 C 22,32 12,34 8,46")
                .Fill(white, "M -80,100 C -62,78 -34,70 -8,80 C -2,84 4,84 10,80 C 36,70 64,78 82,100 C 54,94 30,98 2,104 C -26,98 -52,94 -80,100 Z")
                .Fill(white, "M -58,120 C -30,130 34,130 62,120 C 46,146 24,154 2,154 C -20,154 -42,146 -58,120 Z")
                .Fill(white, "M -72,186 C -40,170 44,170 76,186 C 66,226 36,250 2,252 C -32,250 -62,226 -72,186 Z").Line(navy, 5, "M -26,206 C -10,214 14,214 30,206");
            // Each side has a lid below the brow, and a cheek that the smile has raised.
            foreach (var side in new[] { -1, 1 })
                f.In(side > 0 ? 4 : 0, 0, 1, h => h
                    .Fill(white, Turned(side, "M 34,-62 C 62,-88 104,-92 140,-70 C 112,-72 88,-68 70,-56 C 56,-48 42,-50 34,-62 Z"))
                    .Fill(white, Turned(side, "M 176,-74 C 190,-20 184,50 164,108 C 154,144 138,172 116,190 C 122,150 116,112 92,82 C 74,60 58,38 56,8 C 74,-14 100,-24 128,-22 C 150,-22 168,-44 176,-74 Z"))
                    .Line(navy, 5, Turned(side, "M 76,16 C 96,4 116,4 136,14")).Line(navy, 5, Turned(side, "M 146,-6 L 172,-12")).Line(navy, 5, Turned(side, "M 148,8 L 174,12")).Line(navy, 5, Turned(side, "M 132,62 C 146,90 146,118 138,144")));
        });
    }
    /// <summary>The same path on the other side, when that is -1.</summary>
    private static string Turned(int side, string path) => side > 0 ? path : string.Join(' ', path.Split(' ').Select(p => p.Contains(',') ? FormattableString.Invariant($"{-double.Parse(p.Split(',')[0], CultureInfo.InvariantCulture)},{p.Split(',')[1]}") : p));

'''+t[b:]
t=t.replace('A smiling Alaska Native man in the hood','An Alaska Native man who smiles, in the hood')
t=t.replace('"KLM", 0x00A1DE, 800, 850, 265','"KLM", 0x00A1DE, 790, 850, 215').replace('0xF7F8FA, 800, 800, 200, "Georgia"','0xF7F8FA, 800, 830, 150, "Georgia"')
i=t.index('        ["FIN"]'); j=t.index('\n',i)
t=t[:i]+'''        ["FIN"] = e => e.All(0xF7F8F9).In(e.Right ? 1690 : 0, 0, 1, l => l.Fill(0x0B1560, e.Right ? "M 1080,1040 L 790,430 H 510 L 580,540 H 715 L 765,650 H 615 L 680,760 H 818 L 950,1040 Z" : "M 610,1040 L 900,430 H 1180 L 1110,540 H 975 L 925,650 H 1075 L 1010,760 H 872 L 740,1040 Z")),'''.replace('e.Right ? 1690 : 0, 0','0, 0')+t[j:]
i=t.index('        for (var i = 0; i < 11; i++)\n        {\n            var y = 60'); j=t.index('        e.Fill(0x30000000',i)
t=t[:i]+'''        for (var i = 0; i < 8; i++)
        {
            var y = 40 + i * 150;
            e.Fill(i < 4 ? 0x14558Fu : 0xC8102Eu, FormattableString.Invariant($"M 0,{y + 110} C 420,{y + 60} 760,{y + 90} 1500,{y - 170} L 1500,{y - 82} C 780,{y + 176} 430,{y + 146} 0,{y + 200} Z"));
        }
'''+t[t.index('\n',j)+1:]
open(T+'PlaneSkins.cs','w',encoding='utf-8',newline='\n').write(t)
def liv(code,**k):
    global L
    m=re.search(r'\n[^\n]*new\("'+code+r'[,"][^\n]*',L); s=m.group(0); n=s
    for a,b in k.items():
        if re.search(a+r' = [^,}]*',n): n=re.sub(a+r' = [^,}]*?( ?)(?=[,}])',lambda x:a+' = '+b+x.group(1),n,1)
        else: n=n.replace(' }',', '+a+' = '+b+' }')
    L=L.replace(s,n)
L=open(T+'Liveries.cs',encoding='utf-8-sig').read()
liv('ASA',Engine='0xF4F6F8',Tip='0xF4F6F8',Size='1.95f')
L=L.replace('"Alaska", 0x01426A, Sign.Lines, 0x2F8F3A, 0x8BD0C8','"Alaska", 0x01284F, Sign.Lines, 0x2B9CC0, 0xB5D334')
for c,s in dict(UAL='1.45f',SWA='1.6f',AAL='1.4f',JBU='1.6f',HAL='1.3f',FFT='1.5f',NKS='1.6f',UAE='1.6f',EZY='1.6f',VLG='1.6f').items(): liv(c,Size=s)
open(T+'Liveries.cs','w',encoding='utf-8',newline='').write(L)
sub(T+'planes.hlsl',[('0.60, 0.34, big)','0.60, 0.42 / max(y.tip.w, 1), big)')])
