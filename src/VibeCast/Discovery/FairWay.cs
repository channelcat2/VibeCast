using System.Numerics;

namespace VibeCast;

/// <summary>The way into the games. Here it only shows posters fanned out like cards in a hand, and OK opens <see cref="FairScreen"/>.</summary>
internal sealed class FairWay(DiscoverScreen page) : Way(page)
{
    public override string Id => "fair";
    public override string Name => "Play for it";
    public override string About => "Card packs and carnival games. What you win is what you watch, alone or together.";
    public const string Ticket = "M3 5.500h18a1 1 0 0 1 1 1V9.800a2.300 2.300 0 0 0 0 4.400v3.300a1 1 0 0 1-1 1H3a1 1 0 0 1-1-1v-3.300a2.300 2.300 0 0 0 0-4.400V6.500a1 1 0 0 1 1-1zM12 8l1.200 2.600 2.800.3-2.100 1.900.6 2.800L12 14.200l-2.500 1.400.6-2.800L8 10.900l2.800-.3z";
    public override string Mark => Ticket;
    public override Mood Mood => new(Rgb(0x1A0830), Rgb(0xFF4F9A), Rgb(0xFFB23D));

    private const int Hand = 11, Behind = 60;
    private readonly Random _chance = new();

    public override void Show()
    {
        var all = Atlas.Titles.Where(t => t.Fame > 0.72f).OrderBy(_ => _chance.Next()).Take(Hand + Behind).Select(t => t.Index).ToList();
        var to = new Dictionary<int, Pose>();
        for (var i = 0; i < all.Count; i++)
        {
            if (i < Hand)
            {
                var a = (i - (Hand - 1) / 2f) * 0.135f;
                to[all[i]] = new(new(MathF.Sin(a) * 4.6f, MathF.Cos(a) * 4.6f - 3.85f, i * 0.035f), 1.35f, roll: -a);
            }
            else
            {
                // The others whirl like confetti behind it.
                var k = i - Hand;
                to[all[i]] = new(new((k * 0.618f % 1 - 0.5f) * 13, (k * 0.377f % 1 - 0.3f) * 6.5f, -3 - k % 7 * 0.6f), 0.62f, roll: (k * 0.73f % 1 - 0.5f) * 1.6f);
            }
        }
        Page.Do(s =>
        {
            s.Arrange(to, 1.0f, i => all.IndexOf(i) is >= 0 and var n ? Math.Min(0.6f, n * 0.03f) : 0);
            s.Darken(i => all.IndexOf(i) >= Hand ? 0.55f : 0);
            s.Light(_ => 0);
            s.Select(-1);
            s.Look(new(new(0, -0.3f, 7.4f), new(0, -0.55f, 0), 0, Clear: 40), 0.9f);
        });
    }

    public override void Enter() { }
    public override bool OnNav(Nav key) => false;
    public override IEnumerable<(string Keys, string Does)> Hints => [];
}
