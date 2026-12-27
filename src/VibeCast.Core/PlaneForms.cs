namespace VibeCast.Core;

/// <summary>The kinds of aircraft that can be drawn. The numbers are those of the forms in planes.hlsl.</summary>
public enum PlaneForm { Narrow, Jumbo, Small, Helicopter, Glider, Wide, A380, Regional, Turboprop, Business, Airlifter, Hercules, FourEngines, LowWing }

/// <summary>What an aircraft looks like and how long it is, from the short name of its type.</summary>
public static class PlaneForms
{
    private static readonly Dictionary<string, (PlaneForm Form, double Length)> Types = Read(
        (PlaneForm.Narrow, "A318 31,A319 34,A19N 34,A320 38,A20N 38,A321 45,A21N 45,B732 31,B733 33,B734 36,B735 31,B736 31,B737 34,B738 40,B739 42,B37M 36,B38M 40,B39M 42,B3XM 44,B752 47,B753 54,BCS1 35,BCS3 39,E170 30,E75L 32,E75S 32,E190 36,E195 39,E290 36,E295 42,C919 39,P8 40,E737 34,SU95 30"),
        (PlaneForm.Wide, "A306 54,A30B 54,A310 47,A332 59,A333 64,A338 59,A339 64,A359 67,A35K 74,B762 49,B763 55,B764 61,B772 64,B773 74,B77L 64,B77W 74,B778 71,B779 77,B788 57,B789 63,B78X 68,MD11 61,DC10 55,A3ST 56,A337 63,IL96 55"),
        (PlaneForm.Jumbo, "B741 71,B742 71,B743 71,B744 71,B748 76,B74S 56,BLCF 72"),
        (PlaneForm.A380, "A388 73"),
        (PlaneForm.FourEngines, "A342 59,A343 64,A345 68,A346 75,K35R 42,K35E 42,B703 47,E3TF 47,E3CF 47,R135 42,B461 26,B462 29,B463 31,RJ85 29,RJ1H 31,DC8 57"),
        (PlaneForm.Regional, "CRJ1 27,CRJ2 27,CRJ7 32,CRJ9 36,CRJX 39,E135 26,E145 30,E45X 30,B712 38,MD81 45,MD82 45,MD83 45,MD87 40,MD88 45,MD90 46,F70 31,F100 36,DC91 32,DC93 36,DC95 41"),
        (PlaneForm.Turboprop, "AT43 23,AT45 23,AT46 23,AT72 27,AT75 27,AT76 27,DH8A 22,DH8B 22,DH8C 26,DH8D 33,SF34 20,F50 25,D328 21,SW4 18,JS41 19,E120 20,C27J 23,CN35 21,C295 24"),
        (PlaneForm.Business, "C25A 14,C25B 16,C25C 16,C25M 13,C500 13,C501 13,C510 12,C525 13,C550 14,C551 14,C55B 14,C560 15,C56X 16,C650 17,C680 19,C68A 19,C700 22,C750 22,CL30 21,CL35 21,CL60 21,CL65 21,E50P 13,E55P 16,E545 20,E550 21,E35L 26,F2TH 20,F900 20,FA10 14,FA20 17,FA50 19,FA6X 26,FA7X 23,FA8X 25,G150 17,G280 20,GA5C 28,GA6C 29,GA7C 33,GA8C 30,GALX 19,GL5T 29,GL6T 30,GL7T 34,GL8T 34,GLEX 30,GLF2 24,GLF3 25,GLF4 27,GLF5 29,GLF6 30,H25B 16,H25C 16,HDJT 13,LJ31 15,LJ35 15,LJ40 17,LJ45 18,LJ55 17,LJ60 18,LJ70 17,LJ75 18,PC24 17,PRM1 14,BE40 15,EA50 10,SF50 9,ASTR 17,WW24 16"),
        (PlaneForm.Airlifter, "C17 53,C5 75,C5M 75,A124 69,A225 84,IL76 47,C141 51,A400 45,KC39 35"),
        (PlaneForm.Hercules, "C130 30,C30J 34,L100 30,P3 36"),
        (PlaneForm.Small, "C150 7,C152 7,C170 8,C172 8,C72R 8,C177 8,C180 8,C182 9,C82R 9,C185 8,C206 9,C207 10,C208 12,C210 9,C337 9,DHC2 9,DHC6 16,DH3T 13,M20P 8,P06T 9,BL8 7,PA18 7,CH7A 7,HUSK 7,KODI 10,AA5 7"),
        (PlaneForm.LowWing, "P28A 7,PA28 7,P28R 8,P28B 7,PA24 8,PA32 9,P32R 9,PA34 9,PA44 8,PA46 9,P46T 9,PA31 10,SR20 8,SR22 8,S22T 8,DA20 7,DA40 8,DA42 9,DA62 9,BE20 13,B350 14,BE33 8,BE35 8,BE36 8,BE55 9,BE58 9,BE76 9,BE9L 11,BE9T 11,B190 18,PC12 14,TBM7 11,TBM8 11,TBM9 11,RV4 6,RV6 6,RV7 6,RV8 6,RV10 7,RV14 6,TEX2 10,T6 9,C310 9,C340 10,C414 11,C421 11,C425 11,C441 12,P180 14,E121 12,E110 15,M600 9"));

    private static Dictionary<string, (PlaneForm, double)> Read(params (PlaneForm Form, string All)[] lists) =>
        lists.SelectMany(l => l.All.Split(',').Select(t => t.Split(' ')).Select(t => (t[0], l.Form, Length: double.Parse(t[1], System.Globalization.CultureInfo.InvariantCulture))))
            .ToDictionary(t => t.Item1, t => (t.Form, t.Length));

    /// <summary>How long they usually are, in the order of <see cref="PlaneForm"/>.</summary>
    private static readonly double[] Usual = [38, 71, 8, 12, 8, 64, 73, 32, 27, 19, 52, 31, 60, 8];

    public static (PlaneForm Form, double Length) Of(Plane p)
    {
        // What it says of itself goes first when it is a helicopter or a glider: their types are countless.
        if (Airframe.Known(p.Type) is { } a && (p.Kind != PlaneKind.Helicopter || a.Form == PlaneForm.Helicopter)) return (a.Form, a.Overall);
        if (p.Kind == PlaneKind.Helicopter) return (PlaneForm.Helicopter, 12);
        if (p.Kind == PlaneKind.Glider) return (PlaneForm.Glider, 8);
        if (p.Type is { } t && Types.TryGetValue(t, out var known)) return known;
        var form = p.Kind switch
        {
            PlaneKind.Large => PlaneForm.Wide, PlaneKind.Small => PlaneForm.Small,
            // Without an airline, something with a jet is mostly a business jet.
            _ => p.Airline is null && !p.Military && p.Type is not null ? PlaneForm.Business : PlaneForm.Narrow,
        };
        return (form, Usual[(int)form]);
    }
}
