using Avalonia;
using Avalonia.Media;
using AVASilentService.Engine;
using AVASilentService.Models;

namespace AVASilentService.Views;

public sealed partial class GameCanvas
{
    /// <summary>The title's lines: scenario, level, start (the mouse and the drawing share these).</summary>
    public static Rect MenuRect(int i) => new(ScreenWidth / 2 - 340, 380 + i * 72, 680, 62);

    public static Rect PatrolRect(int i) => new(ScreenWidth / 2 - 260, 470 + i * 74, 520, 60);

    /// <summary>A dusk sea with a convoy's silhouettes on the horizon, behind the title and the tables.</summary>
    private void DrawTitleBackdrop(DrawingContext dc)
    {
        var sky = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromUInt32(0xFF0A1424), 0), new GradientStop(Color.FromUInt32(0xFF3A2A44), 0.6),
                new GradientStop(Color.FromUInt32(0xFFC0683A), 1),
            },
        };
        dc.FillRectangle(sky, new Rect(0, 0, ScreenWidth, 300));
        dc.DrawEllipse(Brush(0xFFFFB060), null, new Point(930, 304), 40, 40);
        dc.FillRectangle(Brush(0xFF0A1218), new Rect(0, 300, ScreenWidth, ScreenHeight - 300));
        for (int row = 0; row < 20; row++)
        {
            double y = 304 + row * row * 1.3;
            for (int i = 0; i < 12; i++)
            {
                double x = (i * 97 + row * 53 + _clock * (4 + row)) % (ScreenWidth + 80) - 40;
                dc.DrawLine(Pen(Alpha(0xFFC0683A, 0.35 - row * 0.015), 1 + row * 0.1), new Point(x, y), new Point(x + 12 + row * 2, y));
            }
        }
        // Ships hull down on the horizon.
        (ShipKind Kind, double X, double Scale, int Dir)[] ships =
        [
            (ShipKind.Freighter, 180, 0.9, 1), (ShipKind.Tanker, 420, 0.7, 1), (ShipKind.Destroyer, 610, 0.8, -1),
            (ShipKind.Transport, 880, 0.6, 1),
        ];
        foreach (var (kind, x, scale, dir) in ships)
        {
            double k = scale;
            double half = kind.Length / 2 * k, fb = kind.Freeboard * k, y = 300;
            double X(double u) => x + u * half * dir;
            var hull = new StreamGeometry();
            using (var ctx = hull.Open())
            {
                ctx.BeginFigure(new Point(X(-0.97), y + 1), true);
                ctx.LineTo(new Point(X(-1), y - fb));
                ctx.LineTo(new Point(X(0.7), y - fb));
                ctx.LineTo(new Point(X(1.04), y - fb * 1.35));
                ctx.LineTo(new Point(X(0.9), y + 1));
                ctx.EndFigure(true);
            }
            var ink = Brush(0xFF07090E);
            dc.DrawGeometry(ink, null, hull);
            foreach (var (from, to, h) in kind.Blocks)
                dc.FillRectangle(ink, new Rect(Math.Min(X(from), X(to)), y - fb - h * k, Math.Abs(X(to) - X(from)), h * k));
            foreach (var (at, h) in kind.Masts)
                dc.DrawLine(Pen(0xFF07090E, 1.2), new Point(X(at), y - fb), new Point(X(at), y - fb - h * k));
        }
    }

    private void DrawTitle(DrawingContext dc)
    {
        var g = Engine;
        DrawTitleBackdrop(dc);
        double cx = ScreenWidth / 2;
        Text(dc, "AVA", new Point(cx, 48), 48, Dim, center: true);
        Text(dc, "SILENT SERVICE", new Point(cx, 112), 104, Brush(0xFFFFE0A0), center: true);
        Text(dc, "A SUBMARINE AGAINST THE CONVOYS", new Point(cx, 176), 32, White, center: true);
        Text(dc, "GET AHEAD UNSEEN, DIVE, CLOSE AT PERISCOPE DEPTH AND FIRE.", new Point(cx, 330), 26, White, center: true);
        Text(dc, "THEN GO DEEP UNDER THE LAYER, RUN SILENT, AND LIVE TO DO IT AGAIN.", new Point(cx, 356), 26, Dim, center: true);

        string[] labels = ["MISSION", "LEVEL", ""];
        string[] values = [g.Scenario.Name, g.Level.Name, "TAKE HER OUT"];
        string[] notes = [g.Scenario.Blurb, g.Level.Blurb, ""];
        for (int i = 0; i < GameEngine.MenuItems; i++)
        {
            var r = MenuRect(i);
            bool on = i == g.MenuIndex;
            dc.FillRectangle(Brush(on ? 0xCC1E3A50 : 0x99101820), r);
            if (on) dc.DrawRectangle(null, Pen(0xFFFFD84A, 2), r);
            if (i < 2)
            {
                Text(dc, labels[i], new Point(r.X + 20, r.Y + 20), 26, Dim);
                Text(dc, $"<  {values[i]}  >", new Point(r.X + 160, r.Y + 20), 34, on ? Gold : White);
                Text(dc, notes[i], new Point(r.X + 160, r.Y + 46), 18, Dim);
            }
            else Text(dc, values[i], r.Center, 42, on && _clock % 1 < 0.65 ? Gold : White, center: true);
        }
        Text(dc, "UP/DOWN CHOOSE   LEFT/RIGHT CHANGE   ENTER SAILS   MOUSE, KEYBOARD OR GAMEPAD", new Point(cx, 618), 22, Dim, center: true);
        Text(dc, "HELM: LEFT/RIGHT   SPEED: UP/DOWN   DEPTH: W/S   SCOPE: A/D   FIRE: SPACE   TARGET: T   CHART: TAB   TIME: 1-5", new Point(cx, 646), 20, Dim, center: true);
        var best = g.Records.Entries.FirstOrDefault();
        if (best is not null) Text(dc, $"BEST PATROL {best.Tons:N0} TONS  {best.Initials}", new Point(cx, 690), 28, Cyan, center: true);
        Text(dc, "© 2026 LONNIE WATSON", new Point(cx, 738), 20, Dim, center: true);
    }

    private void DrawBriefing(DrawingContext dc)
    {
        var g = Engine;
        int keep = ChartZoom;
        ChartZoom = 2;
        _plotOn = Vec.Lerp(g.Boat.Pos, g.Convoy.Center, 0.5);
        _plotAt = new Point(747, ViewRect.Center.Y);
        DrawPlot(dc, 0xFF0C1C2C, interactive: false);
        _plotOn = null;
        _plotAt = ViewRect.Center;
        ChartZoom = keep;
        dc.FillRectangle(Brush(0xD8081018), new Rect(0, 0, 470, ViewRect.Height));
        bool practice = g.Scenario.Kind == ScenarioKind.Practice;
        Text(dc, g.Scenario.Kind == ScenarioKind.Patrol ? $"PATROL DAY {g.PatrolDay}" : g.Scenario.Name, new Point(30, 44), 44, Gold);
        var merchants = g.Merchants.ToList();
        int escorts = g.Escorts.Count();
        var near = merchants.OrderBy(s => Vec.Distance(s.Pos, g.Boat.Pos)).First();
        double range = Vec.Distance(g.Convoy.Center, g.Boat.Pos);
        Text(dc, practice ? "A LONE MERCHANT SIGHTED" : "CONVOY SIGHTED", new Point(30, 100), 34, White);
        Text(dc, $"BEARING {Angles.Compass((near.Pos - g.Boat.Pos).Bearing):000}   RANGE {range:N0} YDS", new Point(30, 140), 26, White);
        Text(dc, $"COURSE {Angles.Compass(g.Convoy.BaseCourse):000}   SPEED {g.Convoy.Knots:0} KNOTS", new Point(30, 170), 26, White);
        Text(dc, $"{merchants.Count} MERCHANT{(merchants.Count == 1 ? "" : "S")}, {(escorts == 0 ? "NO ESCORT" : $"{escorts} ESCORT{(escorts == 1 ? "" : "S")}")}", new Point(30, 214), 28, escorts > 0 ? Amber : Green);
        Text(dc, $"{(g.Night ? "NIGHT" : "DAYLIGHT")}, {g.Weather}", new Point(30, 250), 26, Cyan);
        Text(dc, $"THERMAL LAYER AT {g.Layer:0} FEET", new Point(30, 280), 26, Cyan);
        Text(dc, $"TORPEDOES {g.Boat.TorpedoesLeft}   HULL DAMAGE {g.Boat.Hull:0}%", new Point(30, 324), 26, White);
        if (g.Tonnage > 0) Text(dc, $"SUNK SO FAR {g.Tonnage:N0} TONS", new Point(30, 354), 26, Gold);
        if (_clock % 1 < 0.65) Text(dc, "PRESS SPACE TO TAKE THE CONN", new Point(30, 440), 26, Dim);
        DrawPanel(dc);
    }

    private void DrawReport(DrawingContext dc)
    {
        var g = Engine;
        DrawTitleBackdrop(dc);
        var box = new Rect(112, 40, 800, 640);
        dc.FillRectangle(Brush(0xF00C141C), box);
        dc.DrawRectangle(null, Pen(0xFFFFD84A, 3), box);
        Text(dc, "ACTION REPORT", new Point(box.Center.X, box.Y + 50), 64, Gold, center: true);
        Text(dc, g.Outcome, new Point(box.Center.X, box.Y + 104), 34, White, center: true);
        var list = g.SunkThisContact.ToList();
        double y = box.Y + 160;
        if (list.Count == 0) Text(dc, "NOTHING SUNK", new Point(box.Center.X, y + 20), 32, Dim, center: true);
        foreach (var s in list.Take(9))
        {
            Text(dc, s.Name, new Point(box.X + 70, y), 32, White);
            Text(dc, s.Kind, new Point(box.X + 430, y), 28, Dim);
            Text(dc, $"{s.Tons:N0} TONS", new Point(box.Right - 70, y), 32, Gold, right: true);
            y += 40;
        }
        double bottom = box.Bottom - 150;
        Text(dc, $"THIS ACTION {list.Sum(s => s.Tons):N0} TONS", new Point(box.Center.X, bottom), 34, Gold, center: true);
        Text(dc, $"TORPEDOES LEFT {g.Boat.TorpedoesLeft}   DAMAGE {g.Boat.Hull:0}%", new Point(box.Center.X, bottom + 44), 28, White, center: true);
        if (g.Scenario.Kind == ScenarioKind.Patrol) Text(dc, $"PATROL TOTAL {g.Tonnage:N0} TONS", new Point(box.Center.X, bottom + 80), 28, Cyan, center: true);
        if (_clock % 1 < 0.65) Text(dc, "PRESS SPACE", new Point(box.Center.X, box.Bottom - 26), 26, Dim, center: true);
    }

    private void DrawPatrol(DrawingContext dc)
    {
        var g = Engine;
        DrawTitleBackdrop(dc);
        var box = new Rect(162, 60, 700, 600);
        dc.FillRectangle(Brush(0xF00C141C), box);
        dc.DrawRectangle(null, Pen(0xFF5CE1FF, 3), box);
        Text(dc, "ON PATROL", new Point(box.Center.X, box.Y + 54), 64, Cyan, center: true);
        Text(dc, $"CONVOYS ATTACKED {g.ContactNumber} OF {GameEngine.MaxContacts}", new Point(box.Center.X, box.Y + 120), 30, White, center: true);
        Text(dc, $"SUNK {g.Sunk.Count} SHIPS, {g.Tonnage:N0} TONS", new Point(box.Center.X, box.Y + 160), 34, Gold, center: true);
        Text(dc, $"TORPEDOES {g.Boat.TorpedoesLeft}   SHELLS {g.Boat.Shells}", new Point(box.Center.X, box.Y + 206), 28, White, center: true);
        Text(dc, $"HULL DAMAGE {g.Boat.Hull:0}%  (THE CREW CAN PATCH A LITTLE)", new Point(box.Center.X, box.Y + 240), 26, g.Boat.Hull > 50 ? Red : White, center: true);
        Text(dc, "A NEW CONVOY MEANS MORE ESCORTS. BRING HER HOME TO KEEP WHAT YOU'VE SUNK.", new Point(box.Center.X, box.Y + 290), 20, Dim, center: true);
        string[] choices = ["HUNT THE NEXT CONVOY", "RETURN TO BASE"];
        for (int i = 0; i < 2; i++)
        {
            var r = PatrolRect(i);
            bool on = i == g.PatrolChoice;
            dc.FillRectangle(Brush(on ? 0xCC1E3A50 : 0x99101820), r);
            if (on) dc.DrawRectangle(null, Pen(0xFFFFD84A, 2), r);
            Text(dc, choices[i], r.Center, 36, on ? Gold : White, center: true);
        }
    }

    private void DrawSummary(DrawingContext dc)
    {
        var g = Engine;
        DrawTitleBackdrop(dc);
        var box = new Rect(112, 40, 800, 640);
        dc.FillRectangle(Brush(0xF00C141C), box);
        dc.DrawRectangle(null, Pen(g.BoatLost ? 0xFFFF5A4A : 0xFFFFD84A, 3), box);
        Text(dc, g.BoatLost ? "ON ETERNAL PATROL" : "PATROL REPORT", new Point(box.Center.X, box.Y + 52), 60, g.BoatLost ? Red : Gold, center: true);
        Text(dc, g.Outcome, new Point(box.Center.X, box.Y + 106), 32, White, center: true);
        Text(dc, $"{g.Scenario.Name}  ·  {g.Level.Name}", new Point(box.Center.X, box.Y + 142), 26, Dim, center: true);
        double y = box.Y + 190;
        var byKind = g.Sunk.GroupBy(s => s.Kind).OrderByDescending(k => k.Sum(s => s.Tons));
        foreach (var k in byKind)
        {
            Text(dc, $"{k.Count()} {k.Key}{(k.Count() == 1 ? "" : "S")}", new Point(box.X + 120, y), 32, White);
            Text(dc, $"{k.Sum(s => s.Tons):N0} TONS", new Point(box.Right - 120, y), 32, White, right: true);
            y += 40;
        }
        if (!g.Sunk.Any()) Text(dc, "NO SHIPS SUNK", new Point(box.Center.X, y + 10), 32, Dim, center: true);
        Text(dc, $"{g.Sunk.Count} SHIPS   {g.Tonnage:N0} TONS", new Point(box.Center.X, box.Bottom - 120), 48, Gold, center: true);
        string rank = g.Tonnage switch
        {
            >= 60000 => "A LEGEND OF THE SERVICE",
            >= 35000 => "A DECORATED CAPTAIN",
            >= 15000 => "A STEADY HAND",
            > 0 => "BLOODED",
            _ => "BETTER LUCK NEXT TIME",
        };
        Text(dc, rank, new Point(box.Center.X, box.Bottom - 70), 30, Cyan, center: true);
        if (g.State == GameState.Summary && _clock % 1 < 0.65) Text(dc, "PRESS SPACE", new Point(box.Center.X, box.Bottom - 26), 26, Dim, center: true);
    }

    private void DrawRecords(DrawingContext dc)
    {
        dc.FillRectangle(Brush(0xC8000000), new Rect(0, 0, ScreenWidth, ScreenHeight));
        Text(dc, "THE BEST PATROLS", new Point(ScreenWidth / 2, 90), 64, Gold, center: true);
        double y = 170;
        Text(dc, "PLACE", new Point(90, y), 28, Dim);
        Text(dc, "TONS", new Point(360, y), 28, Dim, right: true);
        Text(dc, "SHIPS", new Point(460, y), 28, Dim, right: true);
        Text(dc, "NAME", new Point(500, y), 28, Dim);
        Text(dc, "MISSION", new Point(590, y), 28, Dim);
        Text(dc, "LEVEL", new Point(940, y), 28, Dim, right: true);
        var table = Engine.Records.Entries;
        for (int i = 0; i < table.Count; i++)
        {
            var e = table[i];
            bool fresh = i == Engine.NewEntryIndex;
            if (fresh && _clock % 0.5 > 0.35) continue;
            var brush = fresh ? Gold : i == 0 ? Cyan : White;
            string place = i switch { 0 => "1ST", 1 => "2ND", 2 => "3RD", _ => $"{i + 1}TH" };
            y = 214 + i * 42;
            Text(dc, place, new Point(90, y), 36, brush);
            Text(dc, e.Tons.ToString("N0"), new Point(360, y), 36, brush, right: true);
            Text(dc, e.Ships.ToString(), new Point(460, y), 36, brush, right: true);
            Text(dc, e.Initials, new Point(500, y), 36, brush);
            Text(dc, Scenario.All[Math.Clamp(e.Scenario, 0, Scenario.All.Count - 1)].Name + (e.Lost ? " (LOST)" : ""), new Point(590, y), 28, e.Lost ? Red : brush);
            Text(dc, Level.All[Math.Clamp(e.Level, 0, Level.All.Count - 1)].Name, new Point(940, y), 28, brush, right: true);
        }
        if (_clock % 1 < 0.65)
            Text(dc, "PRESS ENTER OR CLICK", new Point(ScreenWidth / 2, 690), 36, White, center: true);
    }

    private void DrawInitials(DrawingContext dc)
    {
        var entry = Engine.Initials;
        if (entry is null) return;
        var box = new Rect(ScreenWidth / 2 - 300, 230, 600, 220);
        dc.FillRectangle(Brush(0xF0101C26), box);
        dc.DrawRectangle(null, Pen(0xFFFFD84A, 2), box);
        Text(dc, "ONE OF THE BEST PATROLS!", new Point(box.Center.X, box.Y + 34), 44, Gold, center: true);
        Text(dc, $"{Engine.Tonnage:N0} TONS", new Point(box.Center.X, box.Y + 74), 30, White, center: true);
        for (int i = 0; i < RecordTable.InitialsLength; i++)
        {
            var at = new Point(box.Center.X - 60 + i * 60, box.Y + 130);
            bool cursor = i == entry.Cursor;
            Text(dc, entry.Initials[i].ToString(), at, 72, cursor ? Gold : White, center: true);
            if (cursor && _clock % 0.6 < 0.4) dc.FillRectangle(Gold, new Rect(at.X - 18, at.Y + 32, 36, 4));
        }
        Text(dc, "TYPE, OR UP/DOWN AND SPACE.  ENTER WHEN DONE", new Point(box.Center.X, box.Bottom - 22), 22, Dim, center: true);
    }
}
