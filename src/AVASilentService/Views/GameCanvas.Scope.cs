using Avalonia;
using Avalonia.Media;
using AVASilentService.Engine;
using AVASilentService.Models;
using Effect = AVASilentService.Engine.Effect;

namespace AVASilentService.Views;

/// <summary>
/// The view from the boat: binoculars on the bridge when surfaced, the periscope at periscope depth, and the sonar
/// operator's dial when deeper. Ships are drawn side-on, turned to their real angle and scaled by range.
/// </summary>
public sealed partial class GameCanvas
{
    private const double Horizon = 230;
    private static readonly Point ScopeCenter = new(512, 240);
    private const double ScopeRadius = 232;

    /// <summary>The view's width in degrees.</summary>
    private double FieldOfView() => Engine.HighPower ? 10 : Engine.Boat.Surfaced ? 40 : 32;

    /// <summary>Pixels per unit of tangent across the view.</summary>
    public double Focal() => ScreenWidth / 2 / Math.Tan(Angles.Deg(FieldOfView()) / 2);

    private const double Tall = 2;

    private double EyeHeight => Engine.Boat.Surfaced ? 8 : 4;

    private (uint SkyTop, uint SkyLow, uint SeaNear, uint SeaFar, uint Hull, uint Upper) Palette()
    {
        var g = Engine;
        if (g.Night) return (0xFF03060E, 0xFF22324C, 0xFF010306, 0xFF0C1624, 0xFF030507, 0xFF070A0E);
        uint skyLow = Mix(0xFFC4D8E4, 0xFFB4BCC4, 1 - g.Visibility);
        return (Mix(0xFF4A86C0, 0xFF8A98A6, 1 - g.Visibility), skyLow, 0xFF0E3048, Mix(0xFF2A6488, 0xFF6A8090, 1 - g.Visibility), 0xFF3A4249, 0xFF5C646C);
    }

    private void DrawScope(DrawingContext dc)
    {
        var g = Engine;
        string mode = g.ScopeMode;
        if (mode == "SONAR") { DrawSonar(dc); return; }
        DrawSeaScene(dc);
        if (mode == "PERISCOPE") DrawReticle(dc);
        else DrawBridgeFrame(dc);
    }

    private void DrawSeaScene(DrawingContext dc)
    {
        var g = Engine;
        var pal = Palette();
        var sky = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromUInt32(pal.SkyTop), 0), new GradientStop(Color.FromUInt32(pal.SkyLow), 1) },
        };
        dc.FillRectangle(sky, new Rect(0, 0, ScreenWidth, Horizon));
        var sea = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromUInt32(pal.SeaFar), 0), new GradientStop(Color.FromUInt32(pal.SeaNear), 1) },
        };
        dc.FillRectangle(sea, new Rect(0, Horizon, ScreenWidth, ViewRect.Height - Horizon));
        double focal = Focal();
        if (g.Night) DrawStars(dc, focal);

        // Wave crests: fixed on the sea, so they slide past as the view turns.
        uint crest = g.Night ? 0x30A0B0C0u : 0x50D8E8F0u;
        for (int row = 0; row < 26; row++)
        {
            double dist = 40 * Math.Pow(1.28, row);
            double y = Horizon + EyeHeight * focal / dist;
            if (y > ViewRect.Bottom) continue;
            double spacing = Angles.Deg(3.0 + (row * 7) % 5);
            double width = Math.Clamp(1600 / dist, 3, 40);
            double phase = (row * 0.37 + g.GameTime * 0.002) % 1;
            double first = Math.Floor((g.ScopeBearing - Angles.Deg(FieldOfView())) / spacing);
            for (double k = first; k < first + 2 * Angles.Deg(FieldOfView()) / spacing + 2; k++)
            {
                double a = (k + phase) * spacing;
                double rel = Angles.Diff(a, g.ScopeBearing);
                if (Math.Abs(rel) > Angles.Deg(FieldOfView()) * 0.6) continue;
                double x = ScreenWidth / 2 + Math.Tan(rel) * focal;
                dc.DrawLine(Pen(crest, Math.Clamp(60 / dist, 1, 3)), new Point(x - width / 2, y), new Point(x + width / 2, y));
            }
        }

        // Everything on the sea, far to near.
        var eye = g.Boat.Pos;
        var things = new List<(double Dist, Action Draw)>();
        foreach (var s in g.Ships)
        {
            if (s.Gone || !s.SeenNow) continue;
            double d = Vec.Distance(s.Pos, eye);
            things.Add((d, () => DrawShip(dc, s, focal, pal.Hull, pal.Upper)));
        }
        foreach (var e in g.Effects)
            things.Add((Vec.Distance(e.Pos, eye), () => DrawEffect(dc, e, focal)));
        things.Sort((a, b) => b.Dist.CompareTo(a.Dist));
        foreach (var t in things) t.Draw();
        foreach (var t in g.Torpedoes) DrawWake(dc, t, focal);
    }

    private void DrawStars(DrawingContext dc, double focal)
    {
        var rng = new Random(7);
        for (int i = 0; i < 160; i++)
        {
            double a = rng.NextDouble() * Math.PI * 2;
            double up = rng.NextDouble() * 0.5;
            double rel = Angles.Diff(a, Engine.ScopeBearing);
            if (Math.Abs(rel) > Angles.Deg(FieldOfView())) continue;
            double x = ScreenWidth / 2 + Math.Tan(rel) * focal;
            double y = Horizon - Math.Tan(up) * focal;
            if (y < 0) continue;
            dc.FillRectangle(Brush(0x90D0D8E8), new Rect(x, y, 2, 2));
        }
    }

    /// <summary>Where a point on the sea lands in the view, and how many pixels a yard is there; null if it's behind.</summary>
    private (double X, double Y, double Scale)? Project(Vec at, double focal)
    {
        var d = at - Engine.Boat.Pos;
        double dist = Math.Max(20, d.Length);
        double rel = Angles.Diff(d.Bearing, Engine.ScopeBearing);
        if (Math.Abs(rel) > Angles.Deg(80)) return null;
        double x = ScreenWidth / 2 + Math.Tan(rel) * focal;
        double scale = focal / (dist * Math.Max(0.2, Math.Cos(rel)));
        return (x, Horizon + EyeHeight * scale, scale);
    }

    private void DrawShip(DrawingContext dc, Ship s, double focal, uint hullColor, uint upperColor)
    {
        if (Project(s.Pos, focal) is not { } p) return;
        if (p.X < -400 || p.X > ScreenWidth + 400) return;
        var los = (s.Pos - Engine.Boat.Pos).Normalized;
        double side = s.Forward.Dot(los.Right);
        double k = p.Scale;
        double half = Math.Max(Math.Abs(side) * s.Kind.Length, s.Kind.Beam) / 2 * k;
        double dir = side >= 0 ? 1 : -1;
        uint hull = s.Kind.Escort ? Mix(hullColor, 0xFF283848, 0.4) : hullColor;
        uint upper = s.Kind.Escort ? Mix(upperColor, 0xFF4A5A6A, 0.4) : upperColor;
        if (s.Sinking)
        {
            hull = Mix(hull, 0xFF201810, 0.5);
            upper = Mix(upper, 0xFF302418, 0.5);
        }
        double sink = s.Sinking ? s.SinkTime / Ship.SinkSeconds : 0;
        // Heights are drawn twice true, as the old games did, so a ship reads at a glance.
        double v = k * Tall;
        double fb = s.Kind.Freeboard * v;
        double X(double u) => p.X + u * half * dir;

        using (dc.PushClip(new Rect(-500, -500, ScreenWidth + 1000, p.Y + 500 + 1)))
        using (dc.PushTransform(Matrix.CreateTranslation(-p.X, -p.Y) * Matrix.CreateRotation(sink * 0.35 * dir * (s.Id % 2 == 0 ? 1 : -1))
                   * Matrix.CreateTranslation(p.X, p.Y + sink * (s.Kind.Freeboard + 26) * v)))
        {
            var hullGeo = new StreamGeometry();
            using (var ctx = hullGeo.Open())
            {
                ctx.BeginFigure(new Point(X(-0.97), p.Y + 1), true);
                ctx.LineTo(new Point(X(-1), p.Y - fb));
                ctx.LineTo(new Point(X(0.7), p.Y - fb));
                ctx.LineTo(new Point(X(1.04), p.Y - fb * 1.35));
                ctx.LineTo(new Point(X(0.9), p.Y + 1));
                ctx.EndFigure(true);
            }
            dc.DrawGeometry(Brush(hull), null, hullGeo);
            foreach (var (from, to, h) in s.Kind.Blocks)
            {
                double x0 = X(from), x1 = X(to);
                dc.FillRectangle(Brush(upper), new Rect(Math.Min(x0, x1), p.Y - fb - h * v, Math.Max(1, Math.Abs(x1 - x0)), h * v));
            }
            foreach (var (at, h) in s.Kind.Masts)
                dc.DrawLine(Pen(upper, Math.Max(1, 0.8 * k)), new Point(X(at), p.Y - fb), new Point(X(at), p.Y - fb - h * v));
        }

        if (s.Burning)
        {
            double flick = 0.7 + 0.3 * Math.Sin(_clock * 13 + s.Id);
            var c = new Point(X(0.1), p.Y - fb - 3 * k * (1 - sink));
            dc.DrawEllipse(Brush(Alpha(0xFFFF8A20, 0.85 * flick)), null, c, Math.Max(3, 14 * k), Math.Max(3, 9 * k * flick));
            dc.DrawEllipse(Brush(Alpha(0xFFFFE060, 0.8)), null, c, Math.Max(2, 6 * k), Math.Max(2, 5 * k));
            for (int i = 0; i < 5; i++)
            {
                double rise = (i + (_clock * 0.4 % 1)) * 14 * k;
                dc.DrawEllipse(Brush(Alpha(Engine.Night ? 0xFF201410 : 0xFF2A2A2A, 0.45 - i * 0.07)), null,
                    c + new Point(i * 6 * k, -rise - 8 * k), Math.Max(3, (10 + i * 5) * k), Math.Max(2, (6 + i * 3) * k));
            }
        }
        if (s == Engine.Target)
        {
            double top = p.Y - fb - 24 * v - 10;
            var pen = Pen(0xFFFFD84A, 2);
            dc.DrawLine(pen, new Point(p.X - half - 6, top), new Point(p.X - half - 6, top + 8));
            dc.DrawLine(pen, new Point(p.X - half - 6, top), new Point(p.X - half + 2, top));
            dc.DrawLine(pen, new Point(p.X + half + 6, top), new Point(p.X + half + 6, top + 8));
            dc.DrawLine(pen, new Point(p.X + half + 6, top), new Point(p.X + half - 2, top));
        }
    }

    private void DrawEffect(DrawingContext dc, Effect e, double focal)
    {
        if (Project(e.Pos, focal) is not { } p) return;
        double t = e.Age / e.Life;
        double k = p.Scale;
        switch (e.Kind)
        {
            case EffectKind.Column or EffectKind.Charge or EffectKind.Splash:
            {
                double tall = (e.Kind == EffectKind.Column ? 45 : e.Kind == EffectKind.Charge ? 28 : 10) * e.Size * Math.Sin(Math.PI * Math.Min(1, t * 1.3));
                double wide = (e.Kind == EffectKind.Splash ? 4 : 10) * e.Size * (1 + t);
                uint white = Engine.Night ? 0xFF8090A0 : 0xFFF4F8FA;
                dc.DrawEllipse(Brush(Alpha(white, 0.85 * (1 - t * 0.6))), null, new Point(p.X, p.Y - tall * k / 2), Math.Max(1.5, wide * k), Math.Max(1.5, tall * k / 2));
                break;
            }
            case EffectKind.Flash:
                dc.DrawEllipse(Brush(Alpha(0xFFFFC040, 1 - t)), null, new Point(p.X, p.Y - 6 * k), Math.Max(3, 22 * e.Size * k * (1 - t * 0.5)), Math.Max(3, 14 * e.Size * k));
                break;
        }
    }

    private void DrawWake(DrawingContext dc, Torpedo t, double focal)
    {
        var dir = Vec.FromBearing(t.Heading);
        for (int i = 0; i < 14; i++)
        {
            double back = i * 22;
            if (back > t.Run) break;
            if (Project(t.Pos - dir * back, focal) is not { } p) continue;
            double w = Math.Max(1, 5 * p.Scale);
            dc.DrawLine(Pen(Alpha(Engine.Night ? 0xFF90A8B8 : 0xFFFFFFFF, 0.75 - i * 0.05), Math.Max(1, p.Scale * 1.5)),
                new Point(p.X - w, p.Y), new Point(p.X + w, p.Y));
        }
    }

    /// <summary>The periscope: a round field with a graticule, black around it, and the bearings across the top.</summary>
    private void DrawReticle(DrawingContext dc)
    {
        var g = Engine;
        var circle = new EllipseGeometry(new Rect(ScopeCenter.X - ScopeRadius, ScopeCenter.Y - ScopeRadius, ScopeRadius * 2, ScopeRadius * 2));
        var combined = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(ViewRect), circle);
        dc.DrawGeometry(Brush(0xFF050708), null, combined);
        dc.DrawEllipse(null, Pen(0xFF20262A, 6), ScopeCenter, ScopeRadius, ScopeRadius);
        uint ink = g.Night ? 0xFF60C070 : 0xFF101418;
        var pen = Pen(ink, 1.5);
        dc.DrawLine(pen, new Point(ScopeCenter.X - ScopeRadius, Horizon), new Point(ScopeCenter.X + ScopeRadius, Horizon));
        dc.DrawLine(pen, new Point(ScopeCenter.X, ScopeCenter.Y - ScopeRadius), new Point(ScopeCenter.X, ScopeCenter.Y + ScopeRadius));
        double focal = Focal();
        double step = g.HighPower ? 1 : 5;
        for (double d = -30; d <= 30; d += step)
        {
            if (d == 0) continue;
            double x = ScopeCenter.X + Math.Tan(Angles.Deg(d)) * focal;
            if (Math.Abs(x - ScopeCenter.X) > ScopeRadius - 10) continue;
            double h = (int)d % (g.HighPower ? 5 : 10) == 0 ? 10 : 5;
            dc.DrawLine(pen, new Point(x, Horizon - h), new Point(x, Horizon + h));
        }
        // The bearing scale above the field.
        for (int d = -40; d <= 40; d++)
        {
            double bearing = g.ScopeBearing + Angles.Deg(d);
            int deg = Angles.Compass(bearing);
            double x = ScopeCenter.X + Math.Tan(Angles.Deg(d)) * focal;
            if (x < 20 || x > ScreenWidth - 20) continue;
            if (deg % 5 != 0) continue;
            bool major = deg % 10 == 0;
            dc.DrawLine(Pen(0xFF8A9AA4, 1), new Point(x, 4), new Point(x, major ? 14 : 9));
            if (major && (!g.HighPower || deg % 10 == 0) && (g.HighPower || deg % 20 == 0)) Text(dc, $"{deg:000}", new Point(x, 24), 18, Dim, center: true);
        }
        Text(dc, $"PERISCOPE  {(g.HighPower ? "HIGH" : "LOW")} POWER", new Point(20, 456), 22, Dim);
        Text(dc, $"BEARING {Angles.Compass(g.ScopeBearing):000}", new Point(ScreenWidth - 20, 456), 26, Green, right: true);
        DrawAimMark(dc, focal);
    }

    /// <summary>A mark where the torpedo will run: the TDC's lead on the target.</summary>
    private void DrawAimMark(DrawingContext dc, double focal)
    {
        var g = Engine;
        if (!g.Level.Tdc || g.Target is not { Alive: true }) return;
        double rel = Angles.Diff(g.TorpedoHeading(), g.ScopeBearing);
        if (Math.Abs(rel) > Angles.Deg(FieldOfView()) / 2) return;
        double x = ScreenWidth / 2 + Math.Tan(rel) * focal;
        var pen = Pen(0xFFFF5A4A, 2);
        dc.DrawLine(pen, new Point(x, Horizon + 8), new Point(x - 7, Horizon + 20));
        dc.DrawLine(pen, new Point(x, Horizon + 8), new Point(x + 7, Horizon + 20));
        Text(dc, "TDC", new Point(x, Horizon + 32), 16, Red, center: true);
    }

    /// <summary>The binoculars on the bridge: a bearing tape across the top and the rail below.</summary>
    private void DrawBridgeFrame(DrawingContext dc)
    {
        var g = Engine;
        double focal = Focal();
        dc.FillRectangle(Brush(0xB0101418), new Rect(0, 0, ScreenWidth, 34));
        for (int d = -40; d <= 40; d++)
        {
            double bearing = g.ScopeBearing + Angles.Deg(d);
            int deg = Angles.Compass(bearing);
            double x = ScreenWidth / 2 + Math.Tan(Angles.Deg(d)) * focal;
            if (x < 10 || x > ScreenWidth - 10 || deg % 5 != 0) continue;
            dc.DrawLine(Pen(0xFF8A9AA4, 1), new Point(x, 2), new Point(x, deg % 10 == 0 ? 12 : 7));
            if (deg % 10 == 0 && (g.HighPower || deg % 20 == 0 || Math.Abs(d) < 3)) Text(dc, $"{deg:000}", new Point(x, 23), 18, Dim, center: true);
        }
        dc.DrawLine(Pen(0xFF6CF07A, 2), new Point(ScreenWidth / 2, 0), new Point(ScreenWidth / 2, 34));
        // The rail and the bridge's front, dark against the sea.
        uint rail = g.Night ? 0xFF030405 : 0xFF1C2024;
        dc.FillRectangle(Brush(rail), new Rect(0, 438, ScreenWidth, 42));
        dc.DrawLine(Pen(rail, 4), new Point(0, 410), new Point(ScreenWidth, 410));
        for (int x = 40; x < ScreenWidth; x += 120) dc.DrawLine(Pen(rail, 5), new Point(x, 410), new Point(x, 440));
        double rel = Angles.Diff(g.Boat.Heading, g.ScopeBearing);
        string where = Math.Abs(rel) < Angles.Deg(20) ? "OVER THE BOW" : Math.Abs(rel) > Angles.Deg(160) ? "OVER THE STERN" : rel > 0 ? "TO PORT" : "TO STARBOARD";
        Text(dc, $"BRIDGE  {(g.HighPower ? "BINOCULARS" : "NAKED EYE")}  -  LOOKING {where}", new Point(20, 459), 22, Dim);
        Text(dc, $"BEARING {Angles.Compass(g.ScopeBearing):000}", new Point(ScreenWidth - 20, 459), 26, Green, right: true);
        DrawAimMark(dc, focal);
    }

    /// <summary>Deep, there's only the sonar: the propellers heard round the dial, and pinging when they're hunting.</summary>
    private void DrawSonar(DrawingContext dc)
    {
        var g = Engine;
        dc.FillRectangle(Brush(0xFF040A08), ViewRect);
        var c = new Point(512, 232);
        double r = 200;
        dc.DrawEllipse(Brush(0xFF07140E), Pen(0xFF1E5A36, 3), c, r, r);
        for (int i = 1; i < 4; i++) dc.DrawEllipse(null, Pen(0xFF123A22, 1), c, r * i / 4, r * i / 4);
        for (int d = 0; d < 360; d += 30)
        {
            var a = Angles.Deg(d);
            var o = new Point(Math.Sin(a), -Math.Cos(a));
            dc.DrawLine(Pen(0xFF123A22, 1), c, c + o * r);
            Text(dc, $"{d:000}", c + o * (r + 18), 18, Brush(0xFF3A9A5A), center: true);
        }
        double sweep = _clock * 1.4 % (Math.PI * 2);
        dc.DrawLine(Pen(0x806CF07A, 2), c, c + new Point(Math.Sin(sweep), -Math.Cos(sweep)) * r);
        foreach (var s in g.Ships)
        {
            if (!s.HeardNow || !s.Alive) continue;
            var d = s.Plotted - g.Boat.Pos;
            double rr = Math.Min(1, d.Length / GameEngine.HearFastRange) * r;
            var at = c + new Point(Math.Sin(d.Bearing), -Math.Cos(d.Bearing)) * rr;
            bool hunting = s.Kind.Escort && s.State == EscortState.Attack;
            double pulse = hunting ? 4 + 3 * Math.Abs(Math.Sin(_clock * 4)) : 4;
            dc.DrawEllipse(Brush(hunting ? 0xFFFF5A4A : s.Kind.Escort ? 0xFFFFB040 : 0xFF6CF07A), null, at, pulse, pulse);
            if (s == g.Target) dc.DrawEllipse(null, Pen(0xFFFFD84A, 1.5), at, 9, 9);
        }
        dc.DrawEllipse(Brush(0xFFFFD84A), null, c, 4, 4);
        var b = g.Boat;
        Text(dc, "SONAR", new Point(40, 40), 40, Green);
        Text(dc, $"{b.Depth:0} FT  {(b.Depth > g.Layer ? "UNDER THE LAYER" : "ABOVE THE LAYER")}", new Point(40, 76), 24, White);
        Text(dc, "GREEN: MERCHANT SCREWS", new Point(40, 380), 20, Green);
        Text(dc, "AMBER: ESCORT  RED: PINGING", new Point(40, 402), 20, Amber);
        Text(dc, b.Works(Part.Periscope) ? "W: UP TO PERISCOPE DEPTH TO LOOK" : "THE PERISCOPE IS OUT", new Point(20, 456), 22, Dim);
        int pinging = g.Escorts.Count(e => e.State == EscortState.Attack && Vec.Distance(e.Pos, b.Pos) < 4000);
        if (pinging > 0 && _clock % 1 < 0.7) Text(dc, pinging > 1 ? $"PINGING: {pinging} ESCORTS" : "PINGING", new Point(984, 40), 34, Red, right: true);
        if (g.Charges.Count > 0) Text(dc, $"{g.Charges.Count} CHARGES SINKING", new Point(984, 76), 24, Amber, right: true);
    }
}
