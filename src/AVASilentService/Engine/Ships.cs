using AVASilentService.Models;

namespace AVASilentService.Engine;

public enum ShipClass { Freighter, Tanker, Transport, Coaster, Destroyer, Corvette }

/// <summary>
/// What a kind of ship is: its tonnage, size (yards), top speed, how much it takes to sink, and whether it hunts
/// submarines. The silhouette is a list of blocks along the hull, drawn side-on in the periscope.
/// </summary>
public sealed record ShipKind(
    ShipClass Class, string Name, int Tons, double Length, double Beam, double MaxKnots, double TurnDegrees,
    double Health, bool Escort)
{
    public static readonly ShipKind Freighter = new(ShipClass.Freighter, "FREIGHTER", 6200, 140, 18, 10, 1.4, 100, false);
    public static readonly ShipKind Tanker = new(ShipClass.Tanker, "TANKER", 9800, 165, 22, 11, 1.2, 125, false);
    public static readonly ShipKind Transport = new(ShipClass.Transport, "TRANSPORT", 11500, 170, 22, 13, 1.3, 140, false);
    public static readonly ShipKind Coaster = new(ShipClass.Coaster, "COASTER", 2400, 85, 13, 9, 2.0, 60, false);
    public static readonly ShipKind Destroyer = new(ShipClass.Destroyer, "DESTROYER", 1700, 115, 11, 34, 4.0, 70, true);
    public static readonly ShipKind Corvette = new(ShipClass.Corvette, "CORVETTE", 950, 75, 10, 18, 4.5, 45, true);

    public static readonly IReadOnlyList<ShipKind> Merchants = [Freighter, Tanker, Transport, Coaster];

    /// <summary>
    /// The side view: blocks as (from, to) along the hull (−1 stern to 1 bow) and their height in yards above the deck,
    /// then masts as (place, height). The hull itself is drawn from the length, with a raised bow.
    /// </summary>
    public (double From, double To, double Height)[] Blocks => Class switch
    {
        ShipClass.Freighter => [(-0.62, -0.42, 6), (-0.05, 0.18, 9), (0.0, 0.08, 15)],
        ShipClass.Tanker => [(-0.85, -0.55, 8), (-0.78, -0.7, 15), (0.18, 0.34, 7)],
        ShipClass.Transport => [(-0.55, 0.45, 7), (-0.4, 0.3, 12), (-0.18, -0.06, 19), (0.08, 0.2, 19)],
        ShipClass.Coaster => [(-0.75, -0.35, 7), (-0.62, -0.52, 12)],
        ShipClass.Destroyer => [(0.18, 0.42, 7), (-0.12, 0.0, 10), (0.04, 0.14, 10), (-0.6, -0.45, 3), (0.55, 0.7, 3)],
        _ => [(0.05, 0.4, 6), (0.12, 0.24, 10), (-0.5, -0.35, 2.5)],
    };

    public (double At, double Height)[] Masts => Class switch
    {
        ShipClass.Freighter => [(-0.55, 22), (0.45, 22)],
        ShipClass.Tanker => [(0.25, 18), (-0.3, 14)],
        ShipClass.Transport => [(-0.7, 24), (0.6, 24)],
        ShipClass.Coaster => [(0.3, 15)],
        ShipClass.Destroyer => [(0.24, 18)],
        _ => [(0.2, 15)],
    };

    /// <summary>How high the deck stands above the water, in yards.</summary>
    public double Freeboard => Escort ? 3.5 : Class == ShipClass.Coaster ? 3.5 : 5;
}

public enum EscortState { Screen, Search, Attack, Return }

/// <summary>A ship on the surface: a merchant in the convoy, or an escort hunting the submarine.</summary>
public sealed class Ship
{
    public required ShipKind Kind { get; init; }
    public required string Name { get; init; }
    public required int Tons { get; init; }
    public int Id { get; init; }

    public Vec Pos { get; set; }
    public double Heading { get; set; }
    /// <summary>Speed through the water, knots.</summary>
    public double Speed { get; set; }
    public double OrderedSpeed { get; set; }
    public double OrderedHeading { get; set; }

    /// <summary>Where it sits in the convoy, in the convoy's frame: +Y ahead, +X to starboard (yards).</summary>
    public Vec Station { get; set; }

    public double Health { get; set; }
    public int Hits { get; set; }
    /// <summary>Seconds since it began to go down; the ship is gone after <see cref="SinkSeconds"/>.</summary>
    public double SinkTime { get; set; }
    public bool Sinking { get; set; }
    public bool Gone { get; set; }
    public const double SinkSeconds = 45;
    /// <summary>Burning (a tanker always does when hit): seen from far off, even at night.</summary>
    public bool Burning { get; set; }
    /// <summary>Stopped in the water: too badly hurt to keep up.</summary>
    public bool Crippled => Health < 30 && !Kind.Escort;
    public bool Alive => !Sinking && !Gone;
    /// <summary>Sailing alone on its own course, not keeping station in the convoy (ships placed by the tests).</summary>
    public bool Independent { get; set; }

    // ----- what the submarine knows of it -----
    /// <summary>Plotted at all: seen, or heard on the hydrophones.</summary>
    public bool Known { get; set; }
    /// <summary>Where the plot shows it; exact when seen, rougher when only heard.</summary>
    public Vec Plotted { get; set; }
    public bool SeenNow { get; set; }
    /// <summary>The course and speed it was last seen or heard making: the plot runs it on from there.</summary>
    public double PlotCourse { get; set; }
    public double PlotKnots { get; set; }
    public bool HeardNow { get; set; }
    public double LastSeen { get; set; } = -1;
    /// <summary>The TDC's estimate of its course and speed: off by these amounts, shrinking the longer it's watched.</summary>
    public double CourseError { get; set; }
    public double SpeedError { get; set; }

    // ----- an escort's hunt -----
    public EscortState State { get; set; }
    /// <summary>Where it believes the submarine is, and how deep (feet).</summary>
    public Vec Contact { get; set; }
    public double ContactDepth { get; set; }
    public double ContactAge { get; set; }
    public double RunCooldown { get; set; }
    public double GunCooldown { get; set; }
    public double PingTimer { get; set; }
    /// <summary>Running past the contact after a pattern, before turning back.</summary>
    public Vec OpenTo { get; set; }
    public bool Opening { get; set; }
    public double SearchAngle { get; set; }

    public Vec Velocity => Vec.FromBearing(Heading) * (Speed * Field.Knot);
    public Vec Forward => Vec.FromBearing(Heading);

    /// <summary>Whether a point lies inside the hull (an ellipse a little fuller than the ship's length and beam).</summary>
    public bool Contains(Vec p, double margin = 0)
    {
        var d = p - Pos;
        double along = d.Dot(Forward), across = d.Dot(Forward.Right);
        double a = Kind.Length / 2 + margin, b = Kind.Beam / 2 + margin;
        return along * along / (a * a) + across * across / (b * b) <= 1;
    }

    /// <summary>Where along the hull a point is: −1 the stern, 0 amidships, 1 the bow.</summary>
    public double AlongHull(Vec p) => Math.Clamp((p - Pos).Dot(Forward) / (Kind.Length / 2), -1, 1);
}

/// <summary>The convoy: a centre that steams along a zig-zag, with the merchants and escorts keeping station on it.</summary>
public sealed class Convoy
{
    public Vec Center { get; set; }
    /// <summary>The course it means to make good; the zig-zag swings either side of it.</summary>
    public double BaseCourse { get; set; }
    public double Course { get; set; }
    public double Knots { get; set; }
    public double LegTime { get; set; }
    public int Leg { get; set; }
    public bool Alerted { get; set; }
    public List<Ship> Ships { get; } = [];

    public static readonly double[] Zig = [0, 30, 0, -30];
    public static readonly double[] ZigAlert = [40, -10, -45, 10];
    public double LegSeconds => Alerted ? 150 : 360;
}

/// <summary>Invented names for the convoy's ships: none is a real vessel.</summary>
public static class ShipNames
{
    private static readonly string[] First =
    [
        "GREY", "IRON", "NORTH", "SILVER", "AMBER", "COPPER", "WINTER", "STORM", "QUIET", "SALT", "HARBOUR", "EVENING",
        "RED", "STONE", "WILD", "MORNING", "OLD", "BRASS", "DEEP", "SOUTH",
    ];
    private static readonly string[] Second =
    [
        "HERON", "STAR", "BEND", "DUCHESS", "CORMORANT", "LANTERN", "TIDE", "MERIDIAN", "HARVEST", "ANCHOR", "SPARROW",
        "VALLEY", "CROWN", "WAKE", "GULL", "ORCHARD", "TRADER", "BEACON", "COVE", "FALCON",
    ];
    private static readonly string[] Escorts =
    [
        "VIGILANT", "LANCE", "HARRIER", "SWIFT", "RAPIER", "WARDEN", "TALON", "SENTRY", "KESTREL", "ARROW", "GAUNTLET",
        "HALBERD",
    ];

    public static string Merchant(Random rng, HashSet<string> used)
    {
        for (int i = 0; ; i++)
        {
            string n = $"{First[rng.Next(First.Length)]} {Second[rng.Next(Second.Length)]}";
            if (used.Add(n) || i > 50) return n;
        }
    }

    public static string Escort(Random rng, HashSet<string> used)
    {
        for (int i = 0; ; i++)
        {
            string n = Escorts[rng.Next(Escorts.Length)];
            if (used.Add(n) || i > 50) return n;
        }
    }
}
