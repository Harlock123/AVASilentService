using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using AVASilentService.Engine;
using AVASilentService.Models;

namespace AVASilentService.Views;

public sealed partial class GameCanvas
{
    private static readonly Dictionary<uint, IBrush> BrushCache = [];
    private static readonly Dictionary<(uint, double), IPen> PenCache = [];
    private static readonly Typeface Retro = new(new FontFamily("avares://AVASilentService/Assets/Fonts#VT323"));

    private static IBrush Brush(uint argb)
    {
        if (!BrushCache.TryGetValue(argb, out var b))
            BrushCache[argb] = b = new ImmutableSolidColorBrush(Color.FromUInt32(argb));
        return b;
    }

    private static IPen Pen(uint argb, double width)
    {
        width = Math.Round(width * 4) / 4;
        if (!PenCache.TryGetValue((argb, width), out var p))
            PenCache[(argb, width)] = p = new ImmutablePen((IImmutableBrush)Brush(argb), width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        return p;
    }

    private static uint Alpha(uint argb, double a) => ((uint)Math.Clamp(a * 255, 0, 255) << 24) | (argb & 0xFFFFFF);

    private static uint Mix(uint a, uint b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        uint C(int shift) => (uint)Math.Round(((a >> shift) & 0xFF) * (1 - t) + ((b >> shift) & 0xFF) * t) << shift;
        return C(24) | C(16) | C(8) | C(0);
    }

    private static readonly IBrush White = Brush(0xFFF2F2F2);
    private static readonly IBrush Gold = Brush(0xFFFFD84A);
    private static readonly IBrush Red = Brush(0xFFFF5A4A);
    private static readonly IBrush Green = Brush(0xFF6CF07A);
    private static readonly IBrush Cyan = Brush(0xFF5CE1FF);
    private static readonly IBrush Dim = Brush(0xFF8A9AA4);
    private static readonly IBrush Amber = Brush(0xFFFFB040);

    public static readonly Rect ViewRect = new(0, 0, 1024, 480);
    private const double PanelY = 480;

    public static Rect ButtonRect(int i) => new(404 + i * 102, 730, 96, 30);

    private void DrawScreen(DrawingContext dc)
    {
        var g = Engine;
        dc.FillRectangle(Brush(0xFF0A0E12), new Rect(0, 0, ScreenWidth, ScreenHeight));
        switch (g.State)
        {
            case GameState.Title:
                DrawTitle(dc);
                return;
            case GameState.HighScores:
                DrawTitleBackdrop(dc);
                DrawRecords(dc);
                return;
            case GameState.Briefing:
                DrawBriefing(dc);
                return;
            case GameState.Report:
                DrawReport(dc);
                return;
            case GameState.Patrol:
                DrawPatrol(dc);
                return;
            case GameState.Summary or GameState.EnterInitials:
                DrawSummary(dc);
                if (g.State == GameState.EnterInitials) DrawInitials(dc);
                return;
        }
        using (dc.PushClip(ViewRect))
        {
            if (g.View == View.Chart) DrawChart(dc);
            else DrawScope(dc);
            DrawMessage(dc);
            if (g.State == GameState.Lost) DrawLost(dc);
        }
        DrawPanel(dc);
        if (g.State == GameState.Paused) Overlay(dc, "PAUSED", "ANY KEY TO CARRY ON   ESC FOR THE TITLE");
        if (g.Demo) DrawDemoCaption(dc);
    }

    // ----- the panel -----------------------------------------------------------------------------

    private void DrawPanel(DrawingContext dc)
    {
        var g = Engine;
        var b = g.Boat;
        dc.FillRectangle(Brush(0xFF1A2026), new Rect(0, PanelY, ScreenWidth, ScreenHeight - PanelY));
        dc.FillRectangle(Brush(0xFF39424A), new Rect(0, PanelY, ScreenWidth, 3));

        DrawDepthGauge(dc, new Point(100, 596), 78);
        string status = b.Surfaced ? "SURFACED" : b.AtPeriscopeDepth ? "PERISCOPE DEPTH" : b.Depth > g.Layer ? "BELOW THE LAYER" : "SUBMERGED";
        Text(dc, $"ORDERED {(b.OrderedDepth < 1 ? "SURFACE" : $"{b.OrderedDepth:0} FT")}", new Point(100, 694), 22, Cyan, center: true);
        Text(dc, status, new Point(100, 718), 22, b.Depth > Boat.TestDepth ? Red : White, center: true);
        Text(dc, $"LAYER {g.Layer:0} FT", new Point(100, 742), 20, Dim, center: true);

        DrawCompass(dc, new Point(292, 596), 78);
        Text(dc, $"COURSE {Angles.Compass(b.Heading):000}", new Point(292, 694), 22, White, center: true);
        Text(dc, $"{b.Speed:0.0} KTS  {Boat.TelegraphName(b.Telegraph)}", new Point(292, 718), 22, Gold, center: true);
        Text(dc, $"SCOPE {Angles.Compass(g.ScopeBearing):000}{(g.ScopeLocked ? " LOCKED" : "")}", new Point(292, 742), 20, Green, center: true);

        // Battery, hull, tubes.
        double x = 400;
        Bar(dc, new Rect(x, 496, 110, 16), b.Battery / 100, b.Battery < 20 ? 0xFFFF5A4A : 0xFF6CF07A, $"BATTERY {b.Battery:0}%");
        Bar(dc, new Rect(x, 532, 110, 16), b.Hull / 100, b.Hull > 60 ? 0xFFFF5A4A : 0xFFFFB040, $"DAMAGE {b.Hull:0}%");
        Text(dc, "BOW", new Point(x, 576), 20, Dim);
        for (int i = 0; i < Boat.BowTubes; i++) Tube(dc, new Rect(x + 44 + i * 24, 568, 20, 16), b.Tubes[i]);
        Text(dc, $"+{b.BowReloads}", new Point(x + 194, 576), 20, White);
        Text(dc, "STERN", new Point(x, 600), 20, Dim);
        for (int i = 0; i < Boat.SternTubes; i++) Tube(dc, new Rect(x + 44 + i * 24, 592, 20, 16), b.Tubes[Boat.BowTubes + i]);
        Text(dc, $"+{b.SternReloads}", new Point(x + 146, 600), 20, White);
        Text(dc, $"GUN {b.Shells} ROUNDS", new Point(x, 626), 20, b.Surfaced ? White : Dim);
        string broken = b.Broken.Count == 0 ? "ALL SYSTEMS WORKING" : "OUT: " + string.Join(", ", b.Broken.Keys.Select(Boat.PartName));
        Text(dc, broken, new Point(x, 652), 20, b.Broken.Count == 0 ? Dim : Red);
        Text(dc, g.Scenario.Kind == ScenarioKind.Patrol ? $"CONVOY {g.ContactNumber} OF {GameEngine.MaxContacts}" : g.Scenario.Name, new Point(x, 678), 20, Dim);
        Text(dc, $"{g.Level.Name}{(g.Level.Tdc ? "  TDC ON" : "  AIM BY EYE")}", new Point(x, 702), 20, Dim);

        DrawTargetBox(dc, new Rect(640, 490, 376, 128));
        int hh = (int)g.Hour, mm = (int)((g.Hour - hh) * 60);
        Text(dc, $"{hh:00}{mm:00} HRS  {(g.Night ? "NIGHT" : "DAY")}  {g.Weather}", new Point(644, 634), 22, White);
        Text(dc, g.TimeScale > 1 ? $"TIME x{g.TimeScale}" : "TIME x1", new Point(1012, 634), 22, g.TimeScale > 1 ? Amber : Dim, right: true);
        Text(dc, $"SUNK {g.Sunk.Count}  ·  {g.Tonnage:N0} TONS", new Point(644, 660), 24, Gold);
        for (int i = 0; i < 2 && i < g.Log.Count; i++)
            Text(dc, g.Log[g.Log.Count - 1 - i], new Point(644, 686 + i * 20), 18, i == 0 ? White : Dim);

        for (int i = 0; i < Buttons.Length; i++)
        {
            var r = ButtonRect(i);
            dc.FillRectangle(Brush(0xFF2A333C), r);
            dc.DrawRectangle(null, Pen(0xFF4A5864, 1), r);
            Text(dc, Buttons[i], r.Center, 22, i == 0 ? Gold : White, center: true);
        }
    }

    private static void Bar(DrawingContext dc, Rect r, double value, uint color, string label)
    {
        dc.FillRectangle(Brush(0xFF0C1014), r);
        dc.FillRectangle(Brush(color), new Rect(r.X, r.Y, r.Width * Math.Clamp(value, 0, 1), r.Height));
        dc.DrawRectangle(null, Pen(0xFF4A5864, 1), r);
        Text(dc, label, new Point(r.Right + 8, r.Center.Y), 20, White);
    }

    private static void Tube(DrawingContext dc, Rect r, double reload)
    {
        if (reload <= 0) dc.FillRectangle(Brush(0xFF6CF07A), r);
        else if (double.IsInfinity(reload)) dc.FillRectangle(Brush(0xFF101418), r);
        else
        {
            dc.FillRectangle(Brush(0xFF101418), r);
            dc.FillRectangle(Brush(0xFFFFB040), new Rect(r.X, r.Y, r.Width * (1 - reload / Boat.ReloadSeconds), r.Height));
        }
        dc.DrawRectangle(null, Pen(0xFF4A5864, 1), r);
    }

    private void DrawDepthGauge(DrawingContext dc, Point c, double r)
    {
        var b = Engine.Boat;
        dc.DrawEllipse(Brush(0xFFE8E2CC), Pen(0xFF5A646C, 4), c, r, r);
        // 0 to 400 feet round 300 degrees of the dial, from lower left.
        Point At(double feet, double rr)
        {
            double a = Angles.Deg(-150 + 300 * feet / 400);
            return c + new Point(Math.Sin(a) * rr, -Math.Cos(a) * rr);
        }
        var red = new StreamGeometry();
        using (var ctx = red.Open())
        {
            ctx.BeginFigure(At(300, r - 4), false);
            for (int f = 305; f <= 400; f += 5) ctx.LineTo(At(f, r - 4));
            ctx.EndFigure(false);
        }
        dc.DrawGeometry(null, Pen(0xFFD03020, 6), red);
        for (int f = 0; f <= 400; f += 25)
        {
            bool major = f % 100 == 0;
            dc.DrawLine(Pen(0xFF20262A, major ? 2 : 1), At(f, r - (major ? 16 : 10)), At(f, r - 4));
            if (major) Text(dc, f.ToString(), At(f, r - 28), 18, Brush(0xFF20262A), center: true);
        }
        Text(dc, "DEPTH", c + new Point(0, -28), 18, Brush(0xFF20262A), center: true);
        Text(dc, $"{b.Depth:0}", c + new Point(0, 24), 26, Brush(0xFF101418), center: true);
        dc.DrawLine(Pen(0xFF2080C0, 2), c, At(b.OrderedDepth, r - 18));
        dc.DrawLine(Pen(0xFF101418, 3), c, At(b.Depth, r - 10));
        dc.DrawEllipse(Brush(0xFF101418), null, c, 5, 5);
    }

    private void DrawCompass(DrawingContext dc, Point c, double r)
    {
        var g = Engine;
        var b = g.Boat;
        dc.DrawEllipse(Brush(0xFF0E1418), Pen(0xFF5A646C, 4), c, r, r);
        Point At(double bearing, double rr) => c + new Point(Math.Sin(bearing) * rr, -Math.Cos(bearing) * rr);
        for (int d = 0; d < 360; d += 10)
        {
            bool major = d % 90 == 0;
            dc.DrawLine(Pen(0xFF8A9AA4, major ? 2 : 1), At(Angles.Deg(d), r - (major ? 12 : 7)), At(Angles.Deg(d), r - 3));
        }
        string[] n = ["N", "E", "S", "W"];
        for (int i = 0; i < 4; i++) Text(dc, n[i], At(Angles.Deg(i * 90), r - 24), 22, i == 0 ? Red : White, center: true);
        dc.DrawLine(Pen(0xFF6CF07A, 1.5), c, At(g.ScopeBearing, r - 6));
        dc.DrawLine(Pen(0xFF5CE1FF, 2), At(b.OrderedHeading, r - 22), At(b.OrderedHeading, r - 2));
        // The boat, pointing her heading.
        var hull = new StreamGeometry();
        using (var ctx = hull.Open())
        {
            var f = Vec.FromBearing(b.Heading);
            Point P(double along, double across)
            {
                var v = f * along + f.Right * across;
                return c + new Point(v.X, -v.Y);
            }
            ctx.BeginFigure(P(44, 0), true);
            ctx.LineTo(P(10, 8));
            ctx.LineTo(P(-36, 6));
            ctx.LineTo(P(-36, -6));
            ctx.LineTo(P(10, -8));
            ctx.EndFigure(true);
        }
        dc.DrawGeometry(Brush(0xFFFFD84A), null, hull);
    }

    private void DrawTargetBox(DrawingContext dc, Rect r)
    {
        var g = Engine;
        dc.FillRectangle(Brush(0xFF10161A), r);
        dc.DrawRectangle(null, Pen(0xFF4A5864, 1), r);
        if (g.Target is not { } t)
        {
            Text(dc, "NO TARGET", new Point(r.X + 12, r.Y + 22), 28, Dim);
            Text(dc, "T PICKS ONE, OR CLICK A SHIP", new Point(r.X + 12, r.Y + 52), 20, Dim);
            return;
        }
        var b = g.Boat;
        double range = Vec.Distance(t.Plotted, b.Pos);
        double bearing = (t.Plotted - b.Pos).Bearing;
        // Angle on the bow: how the target is turned from the line of sight, port or starboard.
        double aob = Angles.Diff((b.Pos - t.Plotted).Bearing, t.Heading);
        double err = g.Level.Tdc ? g.Level.TdcError : 1;
        double knots = Math.Max(0, t.Speed + t.SpeedError * err);
        Text(dc, t.Name, new Point(r.X + 12, r.Y + 18), 28, t.Kind.Escort ? Red : Gold);
        Text(dc, $"{t.Kind.Name}  {t.Tons:N0} TONS", new Point(r.X + 12, r.Y + 44), 22, White);
        Text(dc, $"RANGE {range:N0} YDS   BEARING {Angles.Compass(bearing):000}", new Point(r.X + 12, r.Y + 68), 22, White);
        Text(dc, $"ANGLE ON BOW {Math.Abs(Angles.ToDeg(aob)):0} {(aob >= 0 ? "STBD" : "PORT")}   SPEED ~{knots:0} KTS", new Point(r.X + 12, r.Y + 92), 22, White);
        string seen = t.SeenNow ? "IN SIGHT" : t.HeardNow ? "SOUND BEARING ONLY" : "NOT IN CONTACT";
        bool inRange = range < Torpedo.Range;
        Text(dc, $"{seen}{(inRange ? "   IN TORPEDO RANGE" : "")}", new Point(r.X + 12, r.Y + 114), 20, inRange ? Green : Dim);
    }

    // ----- messages and overlays -----------------------------------------------------------------

    private void DrawMessage(DrawingContext dc)
    {
        var g = Engine;
        if (string.IsNullOrEmpty(g.Message) || g.MessageTime > 4 || g.State != GameState.Action) return;
        double a = Math.Clamp(4 - g.MessageTime, 0, 1);
        var r = new Rect(ViewRect.Center.X - 380, ViewRect.Bottom - 72, 760, 40);
        dc.FillRectangle(Brush(Alpha(0xFF000000, 0.6 * a)), r);
        Text(dc, g.Message, r.Center, 32, Brush(Alpha(g.MessageColor, a)), center: true);
    }

    private void DrawLost(DrawingContext dc)
    {
        double t = Engine.StateTime;
        dc.FillRectangle(Brush(Alpha(0xFF000000, Math.Min(0.9, t / 4))), ViewRect);
        if (t > 1.5) Text(dc, "THE BOAT IS LOST", new Point(ViewRect.Center.X, ViewRect.Center.Y), 72, Red, center: true);
    }

    private static void Text(DrawingContext dc, string text, Point at, double size, IBrush brush, bool center = false, bool right = false)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Retro, size, brush);
        double x = center ? at.X - ft.Width / 2 : right ? at.X - ft.Width : at.X;
        dc.DrawText(ft, new Point(x, at.Y - ft.Height / 2));
    }

    private static void Overlay(DrawingContext dc, string big, string small)
    {
        dc.FillRectangle(Brush(0xAA000000), ViewRect);
        Text(dc, big, new Point(ViewRect.Center.X, ViewRect.Center.Y - 20), 72, White, center: true);
        Text(dc, small, new Point(ViewRect.Center.X, ViewRect.Center.Y + 34), 28, Dim, center: true);
    }

    private void DrawDemoCaption(DrawingContext dc)
    {
        var r = new Rect(0, 8, ScreenWidth, 40);
        dc.FillRectangle(Brush(0xAA000000), r);
        if (_clock % 1 < 0.65)
            Text(dc, "DEMONSTRATION  -  PRESS ENTER OR CLICK TO PLAY", r.Center, 30, Gold, center: true);
    }
}
