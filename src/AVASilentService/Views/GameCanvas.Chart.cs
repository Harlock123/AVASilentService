using Avalonia;
using Avalonia.Media;
using AVASilentService.Engine;
using AVASilentService.Models;

namespace AVASilentService.Views;

/// <summary>The plot: the boat at the centre, north up, with every contact as last seen or heard.</summary>
public sealed partial class GameCanvas
{
    private double ChartScale => (ViewRect.Height / 2 - 12) / ChartRanges[ChartZoom];

    /// <summary>The point of the sea at the plot's centre (null: the boat), and where that centre is on the screen.</summary>
    private Vec? _plotOn;
    private Point _plotAt = ViewRect.Center;

    private Vec PlotCenter => _plotOn ?? Engine.Boat.Pos;

    private Point ToChart(Vec w)
    {
        var d = w - PlotCenter;
        return new Point(_plotAt.X + d.X * ChartScale, _plotAt.Y - d.Y * ChartScale);
    }

    private Vec FromChart(Point p) =>
        PlotCenter + new Vec((p.X - _plotAt.X) / ChartScale, -(p.Y - _plotAt.Y) / ChartScale);

    private void DrawChart(DrawingContext dc) => DrawPlot(dc, Engine.Night ? 0xFF060E18 : 0xFF0C1C2C, interactive: true);

    private void DrawPlot(DrawingContext dc, uint background, bool interactive)
    {
        var g = Engine;
        var b = g.Boat;
        dc.FillRectangle(Brush(background), ViewRect);
        double range = ChartRanges[ChartZoom];
        double grid = range <= 2500 ? 500 : range <= 5000 ? 1000 : range <= 10000 ? 2000 : 5000;
        var gridPen = Pen(0xFF16304A, 1);
        var o = PlotCenter;
        double x0 = Math.Floor((o.X - range * 2.4) / grid) * grid, y0 = Math.Floor((o.Y - range * 1.3) / grid) * grid;
        for (double x = x0; x < o.X + range * 2.4; x += grid)
        {
            var p = ToChart(new Vec(x, 0));
            dc.DrawLine(gridPen, new Point(p.X, 0), new Point(p.X, ViewRect.Bottom));
        }
        for (double y = y0; y < o.Y + range * 1.3; y += grid)
        {
            var p = ToChart(new Vec(0, y));
            dc.DrawLine(gridPen, new Point(0, p.Y), new Point(ScreenWidth, p.Y));
        }

        var me = ToChart(b.Pos);
        dc.DrawEllipse(null, Pen(0x40FF5A4A, 1), me, Torpedo.Range * ChartScale, Torpedo.Range * ChartScale);
        if (g.SightRange > 0) dc.DrawEllipse(null, Pen(0x305CE1FF, 1), me, g.SightRange * ChartScale, g.SightRange * ChartScale);

        foreach (var w in g.Track) dc.FillRectangle(Brush(0x80FFD84A), new Rect(ToChart(w).X - 1, ToChart(w).Y - 1, 2, 2));

        foreach (var c in g.Charges)
            dc.DrawEllipse(Brush(0xFFFFB040), null, ToChart(c.Pos), 2.5, 2.5);
        foreach (var e in g.Effects.Where(e => e.Kind == EffectKind.Charge))
        {
            double rr = (10 + e.Age * 30) * ChartScale + 3;
            dc.DrawEllipse(null, Pen(Alpha(0xFFFFB040, 1 - e.Age / e.Life), 1.5), ToChart(e.Pos), rr, rr);
        }

        foreach (var s in g.Ships)
        {
            if (!s.Known || s.Gone) continue;
            DrawPlotted(dc, s);
        }

        foreach (var t in g.Torpedoes)
        {
            dc.DrawLine(Pen(0x90FFFFFF, 1), ToChart(t.Start), ToChart(t.Pos));
            dc.DrawEllipse(White, null, ToChart(t.Pos), 2.5, 2.5);
        }

        // The boat, her ordered course and the scope's bearing.
        var fwd = Vec.FromBearing(b.Heading);
        dc.DrawLine(Pen(0xFF5CE1FF, 1), me, ToChart(b.Pos + Vec.FromBearing(b.OrderedHeading) * range * 0.35));
        dc.DrawLine(Pen(0x806CF07A, 1), me, ToChart(b.Pos + Vec.FromBearing(g.ScopeBearing) * range * 2));
        var hull = new StreamGeometry();
        using (var ctx = hull.Open())
        {
            Point P(double along, double across)
            {
                var v = fwd * along + fwd.Right * across;
                return me + new Point(v.X, -v.Y);
            }
            ctx.BeginFigure(P(11, 0), true);
            ctx.LineTo(P(-8, 5));
            ctx.LineTo(P(-8, -5));
            ctx.EndFigure(true);
        }
        dc.DrawGeometry(b.Surfaced ? Gold : Brush(0xFFB09030), Pen(0xFF000000, 1), hull);

        if (!interactive) return;
        Text(dc, $"CHART  {range * 2:N0} YARDS ACROSS", new Point(16, 22), 26, White);
        Text(dc, "N", new Point(ScreenWidth - 30, 22), 26, Red, center: true);
        dc.DrawLine(Pen(0xFFFF5A4A, 2), new Point(ScreenWidth - 30, 36), new Point(ScreenWidth - 30, 60));
        Text(dc, "CLICK TO STEER   Z/X ZOOM   TAB: THE SCOPE", new Point(16, 456), 20, Dim);
        Text(dc, "RED RING: TORPEDO RANGE   BLUE: HOW FAR WE SEE", new Point(ScreenWidth - 16, 456), 20, Dim, right: true);
    }

    private void DrawPlotted(DrawingContext dc, Ship s)
    {
        var g = Engine;
        var p = ToChart(s.Plotted);
        bool live = s.SeenNow || s.HeardNow;
        uint color = s.Sinking ? 0xFFFF8A20 : s.Kind.Escort ? 0xFFFF5A4A : 0xFFD8DEE4;
        if (!live) color = Alpha(color, 0.45);
        var f = Vec.FromBearing(s.Heading);
        double len = Math.Max(7, s.Kind.Length * ChartScale / 2), wid = Math.Max(2.5, s.Kind.Beam * ChartScale / 2);
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            Point P(double along, double across)
            {
                var v = f * along + f.Right * across;
                return p + new Point(v.X, -v.Y);
            }
            ctx.BeginFigure(P(len, 0), true);
            ctx.LineTo(P(len * 0.4, wid));
            ctx.LineTo(P(-len, wid));
            ctx.LineTo(P(-len, -wid));
            ctx.LineTo(P(len * 0.4, -wid));
            ctx.EndFigure(true);
        }
        if (s.SeenNow) dc.DrawGeometry(Brush(color), null, geo);
        else dc.DrawGeometry(null, Pen(color, 1.5), geo);
        if (s.SeenNow && s.Alive) dc.DrawLine(Pen(Alpha(color, 0.5), 1), p, p + new Point(f.X, -f.Y) * (s.Speed * Field.Knot * 60 * ChartScale));
        if (s == g.Target)
        {
            dc.DrawRectangle(null, Pen(0xFFFFD84A, 1.5), new Rect(p.X - len - 5, p.Y - len - 5, 2 * len + 10, 2 * len + 10));
            Text(dc, s.Name, p + new Point(len + 10, -len - 6), 18, Gold);
        }
        if (s.Kind.Escort && s.State == EscortState.Attack && live)
            Text(dc, "!", p + new Point(len + 6, 0), 22, Red);
    }
}
