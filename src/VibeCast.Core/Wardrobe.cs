namespace VibeCast.Core;

/// <summary>Where a character wears something. Of each there is one at a time.</summary>
public enum WearOn { Head, Body, Face }

/// <param name="Id">What the server is told. Never changed once it is out, at most 9 letters, and never the same as another one.</param>
public sealed record Garment(string Id, string Name, WearOn On);

/// <summary>
/// The hats, outfits and things for the face that characters can wear: the one list of them, for VibeCast, its server and phones alike. How they look is made in
/// AvatarDress of the SDK. They are part of a person's avatar, such as "fox:wizard.robe.stache", so whoever knows no clothes sees the character without them.
/// </summary>
public static class Wardrobe
{
    /// <summary>In the order they are shown.</summary>
    public static IReadOnlyList<Garment> All { get; } =
    [
        .. Of(WearOn.Head, "party:Party hat", "tophat:Top hat", "wizard:Wizard hat", "cowboy:Cowboy hat", "propel:Propeller cap", "king:Royal crown", "chef:Chef's hat", "viking:Viking helmet", "pirate:Pirate hat",
            "santa:Santa hat", "antlers:Reindeer antlers", "halo:Halo", "devil:Devil horns", "towel:Towel turban", "duck:Rubber duck", "shark:Hungry shark", "burger:Cheeseburger", "egg:Fried egg", "ufo:Tiny UFO",
            "cake:Birthday cake", "disco:Disco ball", "plunger:Plunger", "cone:Traffic cone", "rain:Rain cloud", "flower:Flower pot", "umbrella:Umbrella hat", "tiny:Tiny top hat"),
        .. Of(WearOn.Body, "tux:Tuxedo", "hero:Superhero", "robe:Wizard robe", "astro:Space suit", "knight:Knight's armor", "holiday:Holiday shirt", "sweater:Ugly sweater", "spa:Bathrobe", "tutu:Ballet tutu", "bee:Bumblebee",
            "dino:Dinosaur", "lobster:Lobster", "chicken:Chicken", "hotdog:Hot dog", "banana:Banana", "toast:Buttered toast", "cactus:Cactus", "pool:Pool party", "muscle:Muscle suit", "barrel:Just a barrel",
            "mummy:Mummy", "box:Cardboard robot", "gift:Gift box"),
        .. Of(WearOn.Face, "shades:Sunglasses", "stars:Star glasses", "monocle:Monocle", "stache:Curly mustache", "beard:Long beard", "disguise:Clever disguise", "clown:Clown nose", "patch:Eye patch", "snorkel:Snorkel",
            "cucumber:Cucumber slices"),
    ];

    private static readonly Dictionary<string, Garment> Known = All.ToDictionary(g => g.Id);

    private static IEnumerable<Garment> Of(WearOn on, params string[] all) => all.Select(a => new Garment(a.Split(':')[0], a.Split(':')[1], on));

    public static IEnumerable<Garment> For(WearOn on) => All.Where(g => g.On == on);
    public static Garment? Find(string id) => Known.GetValueOrDefault(id);

    /// <summary>What an avatar such as "fox:wizard.robe" wears there, or null.</summary>
    public static Garment? On(string? avatar, WearOn on) => Worn(avatar).FirstOrDefault(g => g.On == on);

    /// <summary>All that an avatar wears and this version knows, without the character: head, body, face. Empty for nothing.</summary>
    public static string Clothes(string? avatar) => string.Join('.', Enum.GetValues<WearOn>().Select(o => On(avatar, o)?.Id).OfType<string>());

    /// <summary>The avatar with that on, or with nothing there. Null for nothing.</summary>
    public static string With(string avatar, WearOn on, string? garment) =>
        Dress(avatar.Split(':')[0], string.Join('.', Worn(avatar).Where(g => g.On != on).Select(g => g.Id).Append(garment).OfType<string>()));

    /// <summary>That character in these clothes.</summary>
    public static string Dress(string character, string clothes) => Clothes(":" + clothes) is { Length: > 0 } known ? $"{character}:{known}" : character;

    /// <summary>Something else to wear, and something on nearly every place.</summary>
    public static string Surprise(string avatar, Random random)
    {
        string? One(WearOn on, double often) => random.NextDouble() < often ? For(on).Where(g => g != On(avatar, on)).ToArray() is var all ? all[random.Next(all.Length)].Id : null : null;
        return Dress(avatar.Split(':')[0], string.Join('.', new[] { One(WearOn.Head, 1), One(WearOn.Body, 1), One(WearOn.Face, 0.45) }.OfType<string>()));
    }

    private static IEnumerable<Garment> Worn(string? avatar) => avatar?.IndexOf(':') is >= 0 and var at ? avatar[(at + 1)..].Split('.').Select(Find).OfType<Garment>() : [];
}
