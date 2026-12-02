namespace AVASilentService.Models;

/// <summary>
/// The engine's clock and units. Distances on the sea are in yards, depths in feet, speeds in knots, time in seconds.
/// </summary>
public static class Field
{
    /// <summary>The fixed step the game runs at: 60 updates a second of game time.</summary>
    public const double Step = 1.0 / 60;
    /// <summary>One knot in yards a second (a nautical mile is 2,025 yards).</summary>
    public const double Knot = 2025.4 / 3600;
}

/// <summary>A point or direction on the sea, in yards. +Y is north; bearings are 0 north and grow clockwise.</summary>
public readonly record struct Vec(double X, double Y)
{
    public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec operator *(Vec a, double k) => new(a.X * k, a.Y * k);
    public double Length => Math.Sqrt(X * X + Y * Y);
    public Vec Normalized => Length < 1e-9 ? new Vec(0, 0) : this * (1 / Length);
    /// <summary>A unit vector at a bearing: 0 points north (+Y), and bearings grow clockwise (toward +X, east).</summary>
    public static Vec FromBearing(double radians) => new(Math.Sin(radians), Math.Cos(radians));
    public double Bearing => Math.Atan2(X, Y);
    /// <summary>The direction a quarter turn clockwise: to the right of this one.</summary>
    public Vec Right => new(Y, -X);
    public double Dot(Vec o) => X * o.X + Y * o.Y;
    public static double Distance(Vec a, Vec b) => (a - b).Length;
    public static Vec Lerp(Vec a, Vec b, double t) => a + (b - a) * t;
    /// <summary>This vector (X to the right, Y ahead) turned into a frame heading along <paramref name="bearing"/>.</summary>
    public Vec Rotated(double bearing)
    {
        var f = FromBearing(bearing);
        return f * Y + f.Right * X;
    }
    public override string ToString() => $"({X:0.#}, {Y:0.#})";
}

public static class Angles
{
    /// <summary>The signed difference a − b, from −π to π.</summary>
    public static double Diff(double a, double b) => Math.IEEERemainder(a - b, 2 * Math.PI);
    public static double Deg(double degrees) => degrees * Math.PI / 180;
    public static double ToDeg(double radians) => radians * 180 / Math.PI;
    /// <summary>A bearing in whole degrees, 0 to 359, as a compass shows it.</summary>
    public static int Compass(double radians) => ((int)Math.Round(ToDeg(radians)) % 360 + 360) % 360;
    public static double Norm(double radians) => (radians % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI);

    /// <summary>Turns <paramref name="from"/> toward <paramref name="to"/> by at most <paramref name="step"/>.</summary>
    public static double TurnToward(double from, double to, double step)
    {
        double d = Diff(to, from);
        return Norm(Math.Abs(d) <= step ? to : from + Math.Sign(d) * step);
    }

    /// <summary>
    /// The heading to run at <paramref name="speed"/> from <paramref name="from"/> to meet something at
    /// <paramref name="at"/> moving with <paramref name="velocity"/>; null if it can't be caught.
    /// </summary>
    public static (double Heading, double Time)? Intercept(Vec from, Vec at, Vec velocity, double speed)
    {
        var d = at - from;
        double a = velocity.Dot(velocity) - speed * speed;
        double b = 2 * d.Dot(velocity);
        double c = d.Dot(d);
        double t;
        if (Math.Abs(a) < 1e-9) t = b < 0 ? -c / b : -1;
        else
        {
            double disc = b * b - 4 * a * c;
            if (disc < 0) return null;
            double s = Math.Sqrt(disc);
            double t1 = (-b - s) / (2 * a), t2 = (-b + s) / (2 * a);
            t = Math.Min(t1, t2) > 0 ? Math.Min(t1, t2) : Math.Max(t1, t2);
        }
        if (t <= 0) return null;
        return ((d + velocity * t).Bearing, t);
    }
}
