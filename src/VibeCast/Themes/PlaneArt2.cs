using System.Text;
using System.Windows;
using System.Windows.Media;

namespace VibeCast;

/// <summary>
/// More tails with what belongs to them on the hull, drawn over photos like those before. Here the photo was brought into the places of <see cref="PlaneSkins"/>
/// before, so the numbers are those of the picture itself. Its fin was 950 deep at its foot, and <see cref="Easel.Deep"/> makes it as deep as on their types.
/// </summary>
internal static partial class PlaneSkins
{
    private sealed partial class Easel
    {
        /// <summary>A line through points, with | where it has a corner.</summary>
        public Easel Thread(uint c, double w, string points) => Line(c, w, Way(points).TrimEnd('Z'));
        /// <summary>So deep at its foot, where 1000 is its height. The front edge stays where it is.</summary>
        public Easel Deep(double foot, Action<Easel> draw)
        {
            var r = foot / 950;
            d.PushTransform(new MatrixTransform(r, 0, -0.84 * (1 - r), 1, (1 - r) * (120 + 0.84 * 1100), 0)); draw(this); d.Pop(); return this;
        }
        /// <summary>Letters measured on the right side, a little lower than there. On the left one they are turned round within the fin.</summary>
        public Easel Turned(Action<Easel> draw)
        {
            d.PushTransform(right ? new MatrixTransform(0.86, 0, -0.08, 0.80, 128, 40) : new MatrixTransform(-0.86, 0, -0.72, 0.80, 2122, 40)); draw(this); d.Pop(); return this;
        }
        /// <summary>On both sides of a hull behind this line, down to its lowest one.</summary>
        public Easel Behind(uint c, string line) => Way(c, line + " | 1900,1800 | 1900,1060");
    }

    /// <summary>Each of theirs has another animal. This is their axolotl.</summary>
    private static void Frontier(Easel e) => e.Fade(900, 80, 600, 1100, (0, 0x1583C2), (0.25, 0x3FA5DA), (0.55, 0x5CB9E8), (1, 0x3FA9DE)).Deep(878, l =>
    {
        foreach (var (x, y, w) in new[] { (900, 170, 190), (1010, 215, 230), (1080, 150, 130), (930, 262, 210), (1090, 290, 150), (1020, 120, 160) }) l.Thread(0x60BFE6F7, 7, FormattableString.Invariant($"{x},{y} {x + w / 3},{y - 12} {x + 2 * w / 3},{y + 6} {x + w},{y - 8}"));
        l.Way(0x7FA3B2, "760,800 700,835 640,885 590,930 565,980 | 600,962 622,990 | 640,932 700,925 800,890").Way(0x7FA3B2, "855,860 900,872 950,945 985,958 1045,1035 | 1002,1018 985,1005 | 945,985 895,925 850,880")
            .Way(0x59646C, "735,690 715,740 735,810 770,868 825,888 870,855 900,795 910,735 890,690 800,705").Way(0x7D8990, "765,712 752,760 775,830 820,868 860,840 880,780 880,712 820,722")
            .Way(0x434E56, "738,688 690,730 650,790 | 605,815 562,802 | 588,828 566,848 | 598,846 572,888 | 610,862 622,902 | 645,868 664,838 | 705,792 748,752").Way(0x434E56, "893,690 942,740 962,805 | 968,862 998,920 | 962,895 958,964 | 935,898 902,936 | 912,890 880,885 | 932,850 922,802 888,762")
            .Way(0x8C8C50, "690,530 672,500 684,462 | 696,488 708,484 | 712,510 728,528").Way(0x8C8C50, "668,590 625,565 600,532 | 632,548 | 640,536 | 662,556 690,560").Way(0x8C8C50, "672,652 620,632 580,596 | 620,604 640,606 | 680,614")
            .Way(0x8C8C50, "895,535 905,500 918,460 | 930,492 940,508 | 936,535 925,560").Way(0x8C8C50, "925,575 965,562 1008,530 | 1022,552 | 998,582 | 960,594 930,600").Way(0x8C8C50, "925,612 975,604 1030,602 | 990,620 960,650 | 945,640 910,645")
            .Way(0xC5C184, "668,612 678,565 712,535 760,522 820,520 880,534 918,562 932,598 920,645 885,685 835,702 770,700 712,686 678,655").Way(0x9C9A5C, "680,645 740,655 800,652 870,652 920,635 | 905,668 860,695 800,704 735,695 695,670")
            .Thread(0x3E3F2C, 7, "700,622 745,640 800,636 865,642 922,618").Disc(0x7A7844, 742, 618, 8, 5).Disc(0x7A7844, 828, 618, 8, 5);
        foreach (var x in new[] { 714, 866 }) l.Disc(0xE3DFA8, x, 588, 19).Disc(0x24251C, x, 588, 13).Disc(0xF7F8F9, x - 4, 583, 4);
    });

    private static void Latam(Easel e) => e.All(0xEDEBE6).Deep(850, l => l
        .Way(0xED1650, "700,185 | 909,185 1206,237 1320,250 | 1240,260 1100,285 980,325 879,367 | 760,345 | 600,300").Way(0x14045E, "1330,215 1215,240 1100,285 980,325 879,367 790,425 727,480 620,600 480,790 | 576,798 660,755 757,707 880,675 1000,646 1060,625 1106,592 1157,510 1230,400")
        .Way(0xED1650, "576,798 760,715 940,661 1135,697 1200,700 | 1135,697 1000,735 890,785 788,834 | 680,815").Way(0x14045E, "1200,680 1135,697 1000,735 890,785 788,834 660,900 545,949 420,1000 333,1040 212,1130 100,1230 | 1100,1230 | 990,1100 1040,1030 1085,960 1160,700"));

    private static void Avianca(Easel e) => e.All(0xE3051B).Deep(860, l => l
        .Way(0xA80012, "1054,373 | 700,605 | 364,813 | 290,960 210,1100 | 160,1220 | 900,1220 | 945,1070 1010,950 1050,828 1064,585").Way(0xF4F4F2, "1009,40 | 1054,373 | 1265,205 | 1400,40")
        .Way(0xF05A22, "364,813 300,835 258,858 180,920 100,1000 -60,1080 | 215,1110 | 290,970").Way(0xF6C915, "1160,85 | 1250,85 | 1246,97 | 1158,97").Way(0x1B3FA6, "1158,97 | 1246,97 | 1244,105 | 1157,105"));

    private static void Scandinavian(Easel e) => e.Fade(500, 200, 1000, 1100, (0, 0x101F9C), (1, 0x000F78)).Deep(885, l => l.Text("SAS", 0xF7F8FA, 735, 895, 310, "Arial", true, 0, FontWeights.Black));

    private static void Iceland(Easel e) => e.All(0x1FA0D2).Deep(800, l => l
        .Way(0x001B50, "1076,237 | 1400,237 | 1400,1230 | -10,1230 | 75,1128").Way(0xF4F6F8, "672,892 700,830 750,795 | 860,814 960,806 1032,785 | 1010,850 970,893 900,908 790,888 672,892")
        .Way(0xF4F6F8, "645,940 | 780,925 880,925 987,900 | 965,960 925,995 840,1006 750,988 680,1005 612,1045 | 625,985").Way(0xF4F6F8, "742,1022 | 725,1060 700,1077 622,1084 | 640,1048 680,1028"));

    /// <summary>Atlas, who carries the globe.</summary>
    private static void Atlas(Easel e) => e.All(0x16256E).Deep(1157, l =>
    {
        const uint gold = 0xFFA51F;
        l.Thread(gold, 23, "1150,60 1168,150 1178,240 1165,350 1138,450 1080,560 1010,635 940,690").Thread(gold, 25, "1020,60 1030,200 1025,310 1000,420 955,540 885,690").Thread(gold, 25, "865,150 855,280 852,400 835,530 815,670").Thread(gold, 18, "680,380 700,480 722,580 752,655")
            .Thread(gold, 15, "590,490 620,550 655,605 688,645").Thread(gold, 26, "540,545 580,600 625,645 700,690").Thread(gold, 18, "830,185 870,215 960,252 1040,310 1110,390 1150,445").Thread(gold, 18, "680,375 760,382 850,410 930,448 1005,500 1060,555 1085,600")
            .Thread(gold, 14, "605,592 618,560 650,542 710,535 800,555 880,588 935,630 962,665 970,698")
            .Way(gold, "715,690 738,674 775,671 800,682 812,705 | 860,718 920,722 975,706 1012,690 | 1005,712 965,742 925,770 880,792 | 868,775 860,800 838,850 | 822,890 845,950 862,1000 870,1060 | 832,1060 825,1000 805,930 | 798,980 812,1060 | 776,1060 760,1010 740,960 728,900 722,800 700,745 672,715 | 625,690 600,655 640,665")
            .Way(0x16256E, "812,745 | 822,765 850,772 838,788 822,790 | 810,812 800,790 | 790,775").Thread(0x16256E, 7, "745,810 762,900 790,985").Thread(0x16256E, 6, "790,840 812,850 835,838");
    });

    private static void Cubes(Easel e) => e.All(0xD0122C).Deep(1157, l =>
    {
        foreach (var (x, y) in new[] { (727, 598), (634, 850), (872, 850) })
        {
            string At(params (double X, double Y)[] all) => string.Join(" | ", all.Select(p => FormattableString.Invariant($"{x + p.X * 138 - (p.Y * 6):0.#},{y + p.Y * 152:0.#}")));
            l.Way(0xF4F6F8, At((0, -1), (0.94, -0.52), (0.94, 0.52), (0, 1), (-0.94, 0.52), (-0.94, -0.52)))
                .Way(0xD0122C, At((0, -0.74), (0.46, -0.48), (0, -0.22), (-0.46, -0.48))).Way(0xD0122C, At((-0.68, -0.28), (-0.13, 0.02), (-0.13, 0.62), (-0.68, 0.32))).Way(0xD0122C, At((0.68, -0.28), (0.13, 0.02), (0.13, 0.62), (0.68, 0.32)));
        }
    });

    private static void Polar(Easel e) => e.All(0x12254F).Deep(1157, m =>
    {
        m.Text("POLAR", 0xF4F6F8, 1045, 238, 82, "Arial", false, 0, FontWeights.Black).Disc(0xF4F6F8, 900, 622, 196, 262).Ring(0x12254F, 17, 900, 622, 132, 180);
        for (var i = 0; i < 8; i++)
        {
            var a = i * Math.PI / 4 + 0.2; string At(double t, double r) => FormattableString.Invariant($"{900 + Math.Cos(t) * 196 * r:0.#},{622 + Math.Sin(t) * 262 * r:0.#}");
            m.Thread(0x12254F, 17, $"{At(a, 0.70)} {At(a + 0.16, 0.86)} {At(a + 0.42, 1.03)}");
        }
        m.Narrow(900, 0.85, n => n.Text("P", 0x12254F, 900, 622, 250, "Arial", false, 0, FontWeights.Black));
    });

    /// <summary>The bird of Singapore.</summary>
    private static void Singapore(Easel e) => e.All(0x001446).Deep(900, l => l
        .Way(0xFF8A00, "1265,60 | 1262,100 1050,1095 1020,1240 | 1300,1240 | 1400,60")
        .Way(0xDDB962, "797,322 | 840,365 860,390 858,418 | 645,650 626,690 632,740 655,772 | 842,956 | 760,956 | 570,775 535,725 526,680 540,640")
        .Way(0xDDB962, "880,415 | 918,455 941,488 936,512 | 752,722 738,752 746,795 768,820 | 914,958 | 868,958 | 655,768 640,720 646,680")
        .Way(0xDDB962, "955,508 | 1000,548 1020,582 1014,610 | 866,785 858,806 874,830 | 1054,1013 | 700,1014 662,1006 632,984 | 502,848 470,815 440,807 388,813 | 440,748 | 530,747 565,758 592,780 | 742,913 | 715,911 698,900 | 568,800 545,786 500,784 455,788 | 495,803 520,820 | 655,945 676,960 705,966 | 950,968 | 775,805 756,775 764,742"));

    private static void Italia(Easel e) => e.Fade(900, 100, 500, 1100, (0, 0x2A7FD8), (1, 0x0F62C4)).Deep(880, l =>
    {
        // A faint pattern of small signs.
        for (var y = 140; y < 1200; y += 62) for (var x = 100; x < 1100; x += 68)
            { var (px, py, k) = (x + y / 62 % 2 * 34, y, (x / 68 + y / 62) % 3); if (k == 0) l.Ring(0x903F9AE8, 4, px, py, 15); else if (k == 1) l.Ring(0x903F9AE8, 4, px, py, 9, 17).Ring(0x903F9AE8, 4, px, py, 17, 9); else l.Thread(0x903F9AE8, 4, $"{px},{py - 17} | {px + 15},{py} | {px},{py + 17} | {px - 15},{py} | {px},{py - 17}"); }
        l.Way(0x0A5A3C, "1070,60 | 812,1128 | 780,1240 | 875,1240 | 903,1128 | 1137,60").Way(0xF4F6F8, "1137,60 | 903,1128 | 875,1240 | 970,1240 | 1000,1128 | 1237,60").Way(0xC4161E, "1237,60 | 1000,1128 | 970,1240 | 1300,1240 | 1400,60");
    });

    private static void Portugal(Easel e) => e.All(0xF6F7F8).Deep(915, l => l
        .Way(0xD4141E, "900,60 | 994,60 | 994,100 | 894,1105 | 848,818 | 576,818 485,797 409,767 | 380,740 | 580,518 | 794,518 | 757,373 | 690,373 | 800,220").Way(0xA00F1A, "994,60 | 994,100 | 894,1105 | 890,1240 | 1160,1240 | 1127,903 | 1000,100")
        .Way(0x9CC322, "996,60 | 1000,100 | 1127,903 1175,680 1248,373 | 1190,100 | 1185,60").Way(0x3F8F22, "1185,60 | 1190,100 | 1248,373 1175,680 1127,903 | 1140,1000 | 1300,900 | 1420,60")
        .Text("AIR PORTUGAL", 0xF6F7F8, 957, 700, 104, "Segoe UI", false, e.Right ? 79 : -101, FontWeights.SemiBold));
}
