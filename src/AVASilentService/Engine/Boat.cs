using AVASilentService.Models;

namespace AVASilentService.Engine;

public enum Telegraph { AllStop, OneThird, TwoThirds, Full, Flank }

public enum Part { Periscope, Diesels, Motors, Tubes, Hydrophones }

/// <summary>
/// The submarine: where she is and how she's moving, the depth she's at and ordered to, her battery, her torpedoes and
/// gun, and the damage she has taken.
/// </summary>
public sealed class Boat
{
    public const double PeriscopeDepth = 60;
    /// <summary>The deepest she can fire a torpedo from.</summary>
    public const double FiringDepth = 80;
    public const double TestDepth = 300;
    public const double MaxOrderedDepth = 400;
    /// <summary>Feet a second going down, and coming up.</summary>
    public const double DiveRate = 3.0, RiseRate = 2.2;
    public const int BowTubes = 6, SternTubes = 4;
    /// <summary>Seconds to reload a tube.</summary>
    public const double ReloadSeconds = 75;
    public const double TubeArc = 100 * Math.PI / 180;

    public static readonly double[] SurfaceKnots = [0, 5, 10, 15, 20];
    public static readonly double[] SubmergedKnots = [0, 2.5, 4.5, 6.5, 8.75];
    public static readonly int[] Depths = [0, 60, 100, 150, 200, 250, 300, 350, 400];

    public Vec Pos { get; set; }
    public double Heading { get; set; }
    public double OrderedHeading { get; set; }
    public double Speed { get; set; }
    public Telegraph Telegraph { get; set; } = Telegraph.TwoThirds;
    public double Depth { get; set; }
    public double OrderedDepth { get; set; }

    /// <summary>Battery charge, 0 to 100.</summary>
    public double Battery { get; set; } = 100;
    /// <summary>Hull damage, 0 to 100: at 100 she's lost.</summary>
    public double Hull { get; set; }
    /// <summary>Seconds until each damaged system is back in order (0: working).</summary>
    public Dictionary<Part, double> Broken { get; } = [];

    /// <summary>Each tube: loaded, or the seconds left to reload it (bow tubes first, then the stern).</summary>
    public double[] Tubes { get; } = new double[BowTubes + SternTubes];
    public int BowReloads { get; set; }
    public int SternReloads { get; set; }
    public int Shells { get; set; }
    public double GunCooldown { get; set; }

    public bool Surfaced => Depth < 1;
    public bool AtPeriscopeDepth => Depth <= PeriscopeDepth + 2 && !Surfaced;
    public bool Works(Part s) => !Broken.ContainsKey(s);

    public double MaxKnots
    {
        get
        {
            double k = Surfaced ? SurfaceKnots[^1] : SubmergedKnots[^1];
            if (Surfaced && !Works(Part.Diesels)) k = 6;
            if (!Surfaced && !Works(Part.Motors)) k = 3;
            if (!Surfaced && Battery <= 0) k = 0;
            return k;
        }
    }

    public double TelegraphKnots => Math.Min(MaxKnots, (Surfaced ? SurfaceKnots : SubmergedKnots)[(int)Telegraph]);

    public int LoadedBow => Enumerable.Range(0, BowTubes).Count(i => Tubes[i] <= 0);
    public int LoadedStern => Enumerable.Range(BowTubes, SternTubes).Count(i => Tubes[i] <= 0);
    public int TorpedoesLeft => LoadedBow + LoadedStern + BowReloads + SternReloads
        + Tubes.Count(t => t > 0 && t < ReloadSeconds + 1);

    public void Arm(int bowReloads, int sternReloads, int shells)
    {
        Array.Clear(Tubes);
        BowReloads = bowReloads;
        SternReloads = sternReloads;
        Shells = shells;
    }

    /// <summary>
    /// The tube for a torpedo to run on a heading: a loaded bow tube if the heading is within the bow's arc, else a
    /// stern tube within the stern's; −1 if none.
    /// </summary>
    public int TubeFor(double heading)
    {
        double off = Math.Abs(Angles.Diff(heading, Heading));
        if (off <= TubeArc)
            for (int i = 0; i < BowTubes; i++) if (Tubes[i] <= 0) return i;
        if (off >= Math.PI - TubeArc)
            for (int i = BowTubes; i < Tubes.Length; i++) if (Tubes[i] <= 0) return i;
        return -1;
    }

    /// <summary>Marks a tube fired; it starts reloading if there's a torpedo left for it.</summary>
    public void Fire(int tube)
    {
        bool bow = tube < BowTubes;
        if (bow ? BowReloads > 0 : SternReloads > 0)
        {
            if (bow) BowReloads--; else SternReloads--;
            Tubes[tube] = ReloadSeconds;
        }
        else Tubes[tube] = double.PositiveInfinity;
    }

    public static string TelegraphName(Telegraph t) => t switch
    {
        Telegraph.AllStop => "ALL STOP",
        Telegraph.OneThird => "AHEAD 1/3",
        Telegraph.TwoThirds => "AHEAD 2/3",
        Telegraph.Full => "AHEAD FULL",
        _ => "AHEAD FLANK",
    };

    public static string PartName(Part s) => s switch
    {
        Part.Periscope => "PERISCOPE",
        Part.Diesels => "DIESELS",
        Part.Motors => "MOTORS",
        Part.Tubes => "TUBES",
        _ => "HYDROPHONES",
    };
}

/// <summary>A torpedo in the water: it runs straight at 46 knots for 4,500 yards.</summary>
public sealed class Torpedo
{
    public const double Knots = 46;
    public const double Range = 4500;
    /// <summary>It must run this far before its warhead arms.</summary>
    public const double ArmingRun = 250;

    public Vec Pos { get; set; }
    public double Heading { get; init; }
    public double Run { get; set; }
    public bool Dud { get; init; }
    public bool Done { get; set; }
    /// <summary>The track behind it, for the plot and the wake in the periscope.</summary>
    public Vec Start { get; init; }
}

/// <summary>A depth charge sinking toward the depth it's set for.</summary>
public sealed class DepthCharge
{
    /// <summary>Feet a second as it sinks.</summary>
    public const double SinkRate = 10;
    /// <summary>Within this many yards it does harm, most of it close in.</summary>
    public const double Reach = 55;

    public Vec Pos { get; init; }
    public double Depth { get; set; }
    public double SetDepth { get; init; }
    public bool Done { get; set; }
}

public enum EffectKind { Column, Flash, Splash, Charge, Smoke }

/// <summary>Something brief to see: a torpedo's column of water, a shell's splash, a depth charge going off.</summary>
public sealed class Effect
{
    public EffectKind Kind { get; init; }
    public Vec Pos { get; init; }
    public double Age { get; set; }
    public double Life { get; init; } = 2;
    public double Size { get; init; } = 1;
}
