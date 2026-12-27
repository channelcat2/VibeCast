using System.Globalization;
using System.Net;
using System.Text.Json;

namespace VibeCast.Core;

public enum PlaneKind { Airliner, Large, Small, Helicopter, Glider }

/// <summary>An aircraft in the air, where it was when somebody last heard of it.</summary>
/// <param name="Track">Where it flies to, in degrees. North is 0 and east is 90.</param>
/// <param name="Climb">In feet a minute.</param>
/// <param name="Age">Seconds since that place was heard, at the time of the answer.</param>
public sealed record Plane(string Hex, string? Callsign, string? Type, PlaneKind Kind, double Latitude, double Longitude, double Feet, double Knots, double Track, double Climb, double Age, bool Military)
{
    public const double KmPerNauticalMile = 1.852;
    /// <summary>What is painted on it, such as N123AB.</summary>
    public string? Registration { get; init; }

    /// <summary>Kilometres to the east and to the north of a place, so many seconds after the answer. It is taken to fly straight on.</summary>
    public (double East, double North) From(RoughPlace at, double later)
    {
        var gone = Knots * KmPerNauticalMile / 3600 * (later + Age);
        var a = Track * Math.PI / 180;
        // The shorter way round, also over the date line.
        return (Math.IEEERemainder(Longitude - at.Longitude, 360) * 111.32 * Math.Cos(at.Latitude * Math.PI / 180) + gone * Math.Sin(a), (Latitude - at.Latitude) * 110.57 + gone * Math.Cos(a));
    }
    /// <summary>Whether it can belong to an answer about that place: a bit further than was asked is fine, another part of the world is not.</summary>
    public bool Around(RoughPlace at, double km) => From(at, 0) is var (e, n) && Math.Sqrt(e * e + n * n) < km * 1.5;
    public double Height(double later) => Math.Clamp(Feet + Climb / 60 * Math.Min(later, 90), 0, 60000);

    /// <summary>The airline, from the first three letters of the callsign. Others only have the name they call themselves.</summary>
    public string? Airline => Callsign is { Length: > 3 } c && char.IsAsciiDigit(c[3]) ? Flights.Airlines.GetValueOrDefault(c[..3]) : null;
    /// <summary>Such as Airbus A320, or the short name when it is not a common one.</summary>
    public string? TypeName => Type is { } t ? Flights.Types.GetValueOrDefault(t) ?? t : null;
}

public sealed record Airport(string Code, string City, double Latitude, double Longitude);
public sealed record FlightRoute(Airport From, Airport To);

/// <summary>The service wants to be left alone for a while.</summary>
public sealed class FlightsBusy(TimeSpan wait) : Exception("The flight service asks to wait.") { public TimeSpan Wait => wait; }

/// <summary>
/// Asks adsb.lol, where people with an antenna share what aircraft around them send. It is open data (ODbL) and wants no account. Without a key it answers
/// 500 times a day, so between two answers the planes fly on by themselves. It is told a place to a tenth of a degree and how far around it to look.
/// Where a flight goes comes from the standing data of Virtual Radar Server (public domain), which adsb.lol hands out for each callsign.
/// </summary>
public static class Flights
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(8), UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(15), DefaultRequestHeaders = { { "User-Agent", "VibeCast/1.0" } },
    };

    public static string Address(RoughPlace at, int miles) => string.Create(CultureInfo.InvariantCulture, $"https://api.adsb.lol/v2/point/{at.Latitude:0.#}/{at.Longitude:0.#}/{miles}");

    /// <summary>
    /// How long to leave the service alone after an answer. All VibeCasts of a house share its 500 a day, so with less left they ask less often,
    /// and what is left always lasts for some hours.
    /// </summary>
    public static TimeSpan Pause(int? left) => TimeSpan.FromSeconds(left switch { null or >= 200 => 60, >= 80 => 120, >= 25 => 300, _ => 900 });

    /// <param name="miles">Nautical miles, up to 250.</param>
    /// <returns>The planes, and how many answers are left today when the service says so.</returns>
    public static async Task<(List<Plane> All, int? Left)> Around(RoughPlace at, int miles, CancellationToken ct = default)
    {
        using var r = await Http.GetAsync(Address(at, miles), ct).ConfigureAwait(false);
        if (r.StatusCode == HttpStatusCode.TooManyRequests) throw new FlightsBusy(r.Headers.RetryAfter?.Delta is { } d && d > TimeSpan.FromMinutes(5) ? d : TimeSpan.FromMinutes(5));
        r.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        int? left = r.Headers.TryGetValues("x-ratelimit-remaining", out var said) && int.TryParse(said.First(), out var n) ? n : null;
        return (Read(doc.RootElement), left);
    }

    /// <summary>All that are in the air, and known well enough to be drawn.</summary>
    public static List<Plane> Read(JsonElement answer)
    {
        var all = new List<Plane>();
        if (!answer.TryGetProperty("ac", out var list) || list.ValueKind != JsonValueKind.Array) return all;
        foreach (var a in list.EnumerateArray())
        {
            double? Of(string name) => a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
            string? Text(string name) => a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()!.Trim() is { Length: > 0 } s ? s : null;
            // On the ground the height is the word "ground". C and D are cars and masts.
            if (Of("lat") is not { } lat || Of("lon") is not { } lon || Of("alt_baro") is not { } feet || Of("gs") is not { } knots || Text("hex") is not { } hex) continue;
            var category = Text("category") ?? "";
            var type = Text("t");
            if (category.StartsWith('C') || category.StartsWith('D') || Of("seen_pos") is > 60 || type is "TWR" or "GND") continue;
            var kind = category switch
            {
                "A7" => PlaneKind.Helicopter, "B1" or "B4" => PlaneKind.Glider, "A1" => PlaneKind.Small, "A5" => PlaneKind.Large,
                _ => type is null ? feet < 9000 && knots < 180 ? PlaneKind.Small : PlaneKind.Airliner : Smalls.Contains(type) ? PlaneKind.Small : PlaneKind.Airliner,
            };
            all.Add(new(hex, Text("flight"), type, kind, lat, lon, feet, knots, Of("track") ?? Of("true_heading") ?? 0, Of("baro_rate") ?? 0, Of("seen_pos") ?? 0, Of("dbFlags") is { } f && ((int)f & 1) != 0) { Registration = Text("r") });
        }
        return all;
    }

    private static readonly Dictionary<string, FlightRoute?> Known = [];

    /// <summary>Where a flight comes from and goes to, or null when nobody knows. Kept until VibeCast closes.</summary>
    public static async Task<FlightRoute?> Route(string callsign, CancellationToken ct = default)
    {
        if (callsign.Length is < 4 or > 8 || !callsign.All(char.IsAsciiLetterOrDigit) || !char.IsAsciiDigit(callsign[3])) return null;
        lock (Known) if (Known.TryGetValue(callsign, out var known)) return known;
        using var r = await Http.GetAsync($"https://vrs-standing-data.adsb.lol/routes/{callsign[..2]}/{callsign}.json", ct).ConfigureAwait(false);
        FlightRoute? route = null;
        if (r.StatusCode != HttpStatusCode.NotFound)
        {
            r.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            route = ReadRoute(doc.RootElement);
        }
        lock (Known) { if (Known.Count > 500) Known.Clear(); Known[callsign] = route; }
        return route;
    }

    public static FlightRoute? ReadRoute(JsonElement answer)
    {
        // With more than two airports nobody can tell which leg this is.
        if (!answer.TryGetProperty("_airports", out var all) || all.ValueKind != JsonValueKind.Array || all.GetArrayLength() != 2) return null;
        static Airport Of(JsonElement a) => new(a.TryGetProperty("iata", out var i) && i.GetString() is { Length: > 0 } iata ? iata : a.GetProperty("icao").GetString()!,
            a.GetProperty("location").GetString() is { Length: > 0 } city ? city : a.GetProperty("name").GetString()!, a.GetProperty("lat").GetDouble(), a.GetProperty("lon").GetDouble());
        return new(Of(all[0]), Of(all[1]));
    }

    /// <summary>Whether a plane can be on that route. The lists are kept by hand, and some flights change where they go.</summary>
    public static bool Fits(FlightRoute r, Plane p)
    {
        if (r.From.City == r.To.City) return false; // From London to London tells nobody anything.
        var (whole, from, to) = (Km(r.From, r.To), Km(r.From, p), Km(p, r.To));
        if (from + to > whole * 1.25 + 120) return false;
        if (from < 60 || to < 60) return true; // They turn in all directions there.
        var a = Bearing(p.Latitude, p.Longitude, r.To.Latitude, r.To.Longitude);
        return Math.Abs(Math.IEEERemainder(p.Track - a, 360)) < 80;
    }
    private static double Km(Airport a, Airport b) => Km(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
    private static double Km(Airport a, Plane b) => Km(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
    private static double Km(Plane a, Airport b) => Km(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
    private const double Rad = Math.PI / 180;
    public static double Km(double lat1, double lon1, double lat2, double lon2)
    {
        var h = Math.Pow(Math.Sin((lat2 - lat1) * Rad / 2), 2) + Math.Cos(lat1 * Rad) * Math.Cos(lat2 * Rad) * Math.Pow(Math.Sin((lon2 - lon1) * Rad / 2), 2);
        return 12742 * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }
    private static double Bearing(double lat1, double lon1, double lat2, double lon2) =>
        Math.Atan2(Math.Sin((lon2 - lon1) * Rad) * Math.Cos(lat2 * Rad), Math.Cos(lat1 * Rad) * Math.Sin(lat2 * Rad) - Math.Sin(lat1 * Rad) * Math.Cos(lat2 * Rad) * Math.Cos((lon2 - lon1) * Rad)) / Rad;

    private static readonly HashSet<string> Smalls = ["C150", "C152", "C172", "C182", "C206", "C208", "P28A", "PA28", "P28R", "PA32", "PA34", "SR20", "SR22", "S22T", "DA40", "DA42", "DA62", "BE20", "B350", "BE36", "PC12", "TBM9", "TBM8", "RV7", "RV8", "RV10"];

    public static readonly IReadOnlyDictionary<string, string> Airlines = new Dictionary<string, string>
    {
        ["AAL"] = "American Airlines", ["AAR"] = "Asiana Airlines", ["ACA"] = "Air Canada", ["AEA"] = "Air Europa", ["AEE"] = "Aegean Airlines", ["AFR"] = "Air France", ["AIC"] = "Air India", ["AMX"] = "Aeroméxico", ["ANA"] = "All Nippon Airways", ["ANZ"] = "Air New Zealand",
        ["ASA"] = "Alaska Airlines", ["AUA"] = "Austrian Airlines", ["AVA"] = "Avianca", ["AZU"] = "Azul", ["BAW"] = "British Airways", ["BEL"] = "Brussels Airlines", ["CAL"] = "China Airlines", ["CCA"] = "Air China", ["CES"] = "China Eastern", ["CFG"] = "Condor", ["CMP"] = "Copa Airlines",
        ["CPA"] = "Cathay Pacific", ["CSN"] = "China Southern", ["DAL"] = "Delta Air Lines", ["DLH"] = "Lufthansa", ["EIN"] = "Aer Lingus", ["ELY"] = "El Al", ["ENY"] = "Envoy Air", ["ETD"] = "Etihad Airways", ["ETH"] = "Ethiopian Airlines", ["EVA"] = "EVA Air", ["EWG"] = "Eurowings",
        ["EXS"] = "Jet2", ["EZY"] = "easyJet", ["EJU"] = "easyJet Europe", ["EZS"] = "easyJet Switzerland", ["FDX"] = "FedEx", ["FFT"] = "Frontier Airlines", ["FIN"] = "Finnair", ["GLO"] = "GOL", ["GTI"] = "Atlas Air", ["HAL"] = "Hawaiian Airlines", ["IBE"] = "Iberia", ["ICE"] = "Icelandair",
        ["IGO"] = "IndiGo", ["ITY"] = "ITA Airways", ["JAL"] = "Japan Airlines", ["JBU"] = "JetBlue", ["JIA"] = "PSA Airlines", ["JST"] = "Jetstar", ["KAL"] = "Korean Air", ["KLM"] = "KLM", ["LAN"] = "LATAM", ["LOT"] = "LOT Polish Airlines", ["MAS"] = "Malaysia Airlines", ["MSR"] = "EgyptAir",
        ["NAX"] = "Norwegian", ["NKS"] = "Spirit Airlines", ["PAL"] = "Philippine Airlines", ["PGT"] = "Pegasus", ["QFA"] = "Qantas", ["QTR"] = "Qatar Airways", ["RAM"] = "Royal Air Maroc", ["RPA"] = "Republic Airways", ["RYR"] = "Ryanair", ["SAS"] = "SAS", ["SIA"] = "Singapore Airlines",
        ["SKW"] = "SkyWest Airlines", ["SVA"] = "Saudia", ["SWA"] = "Southwest Airlines", ["SWR"] = "Swiss", ["TAM"] = "LATAM Brasil", ["TAP"] = "TAP Air Portugal", ["THA"] = "Thai Airways", ["THY"] = "Turkish Airlines", ["TOM"] = "TUI Airways", ["TRA"] = "Transavia", ["UAE"] = "Emirates",
        ["UAL"] = "United Airlines", ["UPS"] = "UPS", ["VIR"] = "Virgin Atlantic", ["VLG"] = "Vueling", ["VOI"] = "Volaris", ["VOZ"] = "Virgin Australia", ["WJA"] = "WestJet", ["WZZ"] = "Wizz Air", ["WMT"] = "Wizz Air Malta", ["WUK"] = "Wizz Air UK",
        ["AAY"] = "Allegiant Air", ["ARG"] = "Aerolíneas Argentinas", ["ATN"] = "Air Transport International", ["AXM"] = "AirAsia", ["BCS"] = "DHL", ["CFE"] = "BA CityFlyer", ["CHH"] = "Hainan Airlines", ["CKS"] = "Kalitta Air", ["CLH"] = "Lufthansa CityLine", ["CLX"] = "Cargolux",
        ["DHK"] = "DHL Air UK", ["DHX"] = "DHL", ["EDV"] = "Endeavor Air", ["EJA"] = "NetJets", ["EJM"] = "Executive Jet Management", ["GEC"] = "Lufthansa Cargo", ["GFA"] = "Gulf Air", ["GIA"] = "Garuda Indonesia", ["HVN"] = "Vietnam Airlines", ["IBS"] = "Iberia Express", ["JZA"] = "Jazz", ["KAC"] = "Kuwait Airways",
        ["KLC"] = "KLM Cityhopper", ["KQA"] = "Kenya Airways", ["LPE"] = "LATAM Perú", ["LXJ"] = "Flexjet", ["MEA"] = "Middle East Airlines", ["MXY"] = "Breeze Airways", ["NOZ"] = "Norwegian", ["NSZ"] = "Norwegian Air Sweden", ["OMA"] = "Oman Air", ["PAC"] = "Polar Air Cargo", ["PDT"] = "Piedmont Airlines", ["POE"] = "Porter Airlines",
        ["QLK"] = "QantasLink", ["QXE"] = "Horizon Air", ["RJA"] = "Royal Jordanian", ["ROU"] = "Air Canada Rouge", ["RUK"] = "Ryanair UK", ["SAA"] = "South African Airways", ["SCX"] = "Sun Country Airlines", ["SHT"] = "British Airways", ["TGW"] = "Scoot", ["TSC"] = "Air Transat", ["TVS"] = "Smartwings",
        ["TWY"] = "Solairus Aviation", ["VIV"] = "Viva Aerobus", ["VJA"] = "Vista America", ["VJT"] = "VistaJet", ["VXP"] = "Avelo Airlines",
    };

    internal static readonly Dictionary<string, string> Types = new()
    {
        ["A19N"] = "Airbus A319neo", ["A20N"] = "Airbus A320neo", ["A21N"] = "Airbus A321neo", ["A306"] = "Airbus A300", ["A318"] = "Airbus A318", ["A319"] = "Airbus A319", ["A320"] = "Airbus A320", ["A321"] = "Airbus A321", ["A332"] = "Airbus A330", ["A333"] = "Airbus A330", ["A339"] = "Airbus A330neo",
        ["A343"] = "Airbus A340", ["A346"] = "Airbus A340", ["A359"] = "Airbus A350", ["A35K"] = "Airbus A350", ["A388"] = "Airbus A380", ["A400"] = "Airbus A400M", ["AT72"] = "ATR 72", ["AT76"] = "ATR 72", ["B37M"] = "Boeing 737 MAX 7", ["B38M"] = "Boeing 737 MAX 8", ["B39M"] = "Boeing 737 MAX 9",
        ["B712"] = "Boeing 717", ["B737"] = "Boeing 737", ["B738"] = "Boeing 737-800", ["B739"] = "Boeing 737-900", ["B744"] = "Boeing 747", ["B748"] = "Boeing 747-8", ["B752"] = "Boeing 757", ["B753"] = "Boeing 757", ["B762"] = "Boeing 767", ["B763"] = "Boeing 767", ["B764"] = "Boeing 767", ["B772"] = "Boeing 777", ["B77L"] = "Boeing 777", ["B77W"] = "Boeing 777",
        ["B788"] = "Boeing 787 Dreamliner", ["B789"] = "Boeing 787 Dreamliner", ["B78X"] = "Boeing 787 Dreamliner", ["BCS1"] = "Airbus A220", ["BCS3"] = "Airbus A220", ["B350"] = "Beechcraft King Air", ["BE20"] = "Beechcraft King Air", ["BE36"] = "Beechcraft Bonanza", ["C130"] = "C-130 Hercules", ["C30J"] = "C-130 Hercules", ["C17"] = "C-17 Globemaster",
        ["C152"] = "Cessna 152", ["C172"] = "Cessna 172", ["C182"] = "Cessna 182", ["C208"] = "Cessna Caravan", ["C25A"] = "Cessna Citation CJ2", ["C25B"] = "Cessna Citation CJ3", ["C25C"] = "Cessna Citation CJ4", ["C25M"] = "Cessna Citation M2", ["C500"] = "Cessna Citation I", ["C501"] = "Cessna Citation I/SP", ["C510"] = "Cessna Citation Mustang", ["C525"] = "Cessna Citation CJ1", ["C550"] = "Cessna Citation II", ["C551"] = "Cessna Citation II/SP", ["C55B"] = "Cessna Citation Bravo", ["C560"] = "Cessna Citation V", ["C56X"] = "Cessna Citation Excel", ["C650"] = "Cessna Citation III", ["C680"] = "Cessna Citation Sovereign", ["C68A"] = "Cessna Citation Latitude", ["C700"] = "Cessna Citation Longitude", ["C750"] = "Cessna Citation X", ["HDJT"] = "HondaJet", ["LJ31"] = "Learjet 31", ["LJ35"] = "Learjet 35", ["LJ40"] = "Learjet 40", ["LJ45"] = "Learjet 45", ["LJ55"] = "Learjet 55", ["LJ60"] = "Learjet 60", ["LJ70"] = "Learjet 70", ["LJ75"] = "Learjet 75", ["E50P"] = "Embraer Phenom 100", ["E545"] = "Embraer Praetor 500", ["E550"] = "Embraer Praetor 600", ["CL30"] = "Challenger 300", ["CL65"] = "Challenger 650", ["ASTR"] = "Gulfstream G100", ["G150"] = "Gulfstream G150", ["GALX"] = "Gulfstream G200", ["G280"] = "Gulfstream G280", ["GLF2"] = "Gulfstream II", ["GLF3"] = "Gulfstream III", ["GA5C"] = "Gulfstream G500", ["GA6C"] = "Gulfstream G600", ["GA7C"] = "Gulfstream G700", ["GA8C"] = "Gulfstream G800", ["GL6T"] = "Global 6500", ["GL8T"] = "Global 8000", ["F2TH"] = "Dassault Falcon 2000", ["F900"] = "Dassault Falcon 900", ["FA10"] = "Dassault Falcon 10", ["FA20"] = "Dassault Falcon 20", ["FA50"] = "Dassault Falcon 50", ["FA6X"] = "Dassault Falcon 6X", ["FA7X"] = "Dassault Falcon 7X", ["FA8X"] = "Dassault Falcon 8X", ["H25B"] = "Hawker 800", ["H25C"] = "Hawker 1000", ["BE40"] = "Beechjet 400", ["PRM1"] = "Beechcraft Premier", ["WW24"] = "IAI Westwind", ["EA50"] = "Eclipse 500", ["SF50"] = "Cirrus Vision Jet", ["CL35"] = "Challenger 350", ["CL60"] = "Challenger 600", ["CRJ2"] = "Bombardier CRJ200", ["CRJ7"] = "Bombardier CRJ700", ["CRJ9"] = "Bombardier CRJ900",
        ["DA40"] = "Diamond DA40", ["DA42"] = "Diamond DA42", ["DH8D"] = "Dash 8", ["E135"] = "Embraer 135", ["E145"] = "Embraer 145", ["E170"] = "Embraer 170", ["E75L"] = "Embraer 175", ["E75S"] = "Embraer 175", ["E190"] = "Embraer 190", ["E195"] = "Embraer 195", ["E290"] = "Embraer E190-E2", ["E295"] = "Embraer E195-E2", ["E55P"] = "Embraer Phenom 300",
        ["EC35"] = "Airbus H135", ["EC45"] = "Airbus H145", ["AS50"] = "Airbus H125", ["A139"] = "Leonardo AW139", ["B407"] = "Bell 407", ["B429"] = "Bell 429", ["B06"] = "Bell 206", ["R44"] = "Robinson R44", ["R22"] = "Robinson R22", ["R66"] = "Robinson R66", ["H60"] = "Black Hawk", ["S76"] = "Sikorsky S-76",
        ["GL5T"] = "Global 5000", ["GL7T"] = "Global 7500", ["GLEX"] = "Global Express", ["GLF4"] = "Gulfstream IV", ["GLF5"] = "Gulfstream V", ["GLF6"] = "Gulfstream G650", ["MD11"] = "MD-11", ["P28A"] = "Piper PA-28", ["PC12"] = "Pilatus PC-12", ["PC24"] = "Pilatus PC-24", ["SR20"] = "Cirrus SR20", ["SR22"] = "Cirrus SR22", ["S22T"] = "Cirrus SR22T", ["K35R"] = "KC-135 Stratotanker",
    };
}
