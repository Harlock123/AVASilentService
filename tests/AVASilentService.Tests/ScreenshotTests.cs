using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using AVASilentService.Engine;
using AVASilentService.Models;
using AVASilentService.Views;

namespace AVASilentService.Tests;

/// <summary>
/// Draws the game in a real (headless) window at the moments worth showing. Set SUB_SHOTS to a folder to save them as
/// PNGs: the README's screenshots come from here.
/// </summary>
public sealed class ScreenshotTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sub-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private (Window W, GameCanvas Canvas, GameEngine G) Open(int seed = 11)
    {
        var g = new GameEngine(seed, RecordTable.Load(_dir)) { Silent = true };
        var canvas = new GameCanvas(g, new SoundManager(silent: true), startTimer: false);
        var w = new Window { Width = 1024, Height = 768, Content = canvas };
        w.Show();
        Pump();
        return (w, canvas, g);
    }

    private static void Pump()
    {
        for (int i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();
    }

    private static void Shot(Window w, GameCanvas c, string name, double clock = 0.2)
    {
        c.SetClock(clock);
        c.InvalidateVisual();
        Pump();
        var dir = Environment.GetEnvironmentVariable("SUB_SHOTS");
        var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        frame.Save(Path.Combine(dir, $"AVASilentService-{name}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    private static void Start(GameEngine g, int scenario, int level = 1)
    {
        g.SetChoices(scenario, level);
        g.StartPatrol();
    }

    /// <summary>The computer captain plays until the condition holds.</summary>
    private static void PlayUntil(GameEngine g, Func<bool> done, double hours = 4)
    {
        var pilot = new AttractPilot(3);
        for (int i = 0; i < 60 * 3600 * hours && !done(); i++)
        {
            pilot.Act(g, Field.Step);
            g.Step();
        }
        Assert.True(done());
    }

    /// <summary>Puts the boat a set range off the biggest merchant's bow, and trains the scope on it.</summary>
    private static Ship CloseOn(GameEngine g, double range, double bearingOff = 70)
    {
        var t = g.Merchants.OrderBy(s => s.Tons).Last();
        var from = t.Pos + Vec.FromBearing(t.Heading + Angles.Deg(bearingOff)) * range;
        g.Boat.Pos = from;
        g.Boat.Heading = g.Boat.OrderedHeading = Angles.Norm((t.Pos - from).Bearing - Angles.Deg(40));
        g.Run(1);
        g.SelectTarget(t);
        g.Run(0.6);
        return t;
    }

    [AvaloniaFact]
    public void The_title_screen()
    {
        var (w, c, g) = Open();
        g.Idle(30);
        Shot(w, c, "title");
        w.Close();
    }

    [AvaloniaFact]
    public void A_briefing()
    {
        var (w, c, g) = Open();
        Start(g, 1);
        Assert.Equal(GameState.Briefing, g.State);
        Shot(w, c, "briefing");
        w.Close();
    }

    [AvaloniaFact]
    public void The_convoy_through_the_periscope()
    {
        var (w, c, g) = Open(seed: 4);
        Start(g, 1);
        g.SkipBriefing();
        g.SetDepth(Boat.PeriscopeDepth);
        g.Run(25);
        CloseOn(g, 1800);
        Assert.Equal("PERISCOPE", g.ScopeMode);
        Shot(w, c, "periscope");
        w.Close();
    }

    [AvaloniaFact]
    public void A_torpedo_hit_from_the_bridge()
    {
        var (w, c, g) = Open(seed: 5);
        Start(g, 0, level: 0);
        g.SkipBriefing();
        var t = CloseOn(g, 1500, 80);
        g.SetCourse(g.TorpedoHeading());
        g.Run(15);
        Assert.True(g.FireTorpedo());
        g.Run(1.2);
        Assert.True(g.FireTorpedo(Angles.Deg(1.5)));
        for (int i = 0; i < 60 * 90 && t.Hits == 0; i++) g.Step();
        Assert.True(t.Hits > 0);
        g.Run(0.6);
        g.SelectTarget(t);
        g.Run(0.1);
        Shot(w, c, "bridge");
        w.Close();
    }

    [AvaloniaFact]
    public void A_burning_ship_at_night()
    {
        var (w, c, g) = Open(seed: 8);
        Start(g, 2, level: 0);
        g.SkipBriefing();
        var t = CloseOn(g, 1600, 100);
        t.Hits = 1;
        t.Burning = true;
        t.Health = 40;
        g.SetDepth(Boat.PeriscopeDepth);
        g.Run(22);
        g.SelectTarget(t);
        g.HighPower = false;
        g.Run(1);
        Shot(w, c, "night");
        w.Close();
    }

    [AvaloniaFact]
    public void The_chart_during_an_attack()
    {
        var (w, c, g) = Open(seed: 6);
        Start(g, 1);
        PlayUntil(g, () => g.State == GameState.Action && g.Torpedoes.Count >= 2 && g.Torpedoes.Max(t => t.Run) > 900);
        g.View = View.Chart;
        c.ChartZoom = 1;
        Shot(w, c, "chart");
        w.Close();
    }

    [AvaloniaFact]
    public void Depth_charges_on_the_sonar()
    {
        var (w, c, g) = Open(seed: 6);
        Start(g, 1);
        PlayUntil(g, () => g.State == GameState.Action && g.Charges.Count > 2 && g.Boat.Depth > 100);
        g.View = View.Scope;
        Shot(w, c, "sonar");
        w.Close();
    }

    [AvaloniaFact]
    public void An_action_report_and_the_patrol()
    {
        var (w, c, g) = Open(seed: 3);
        Start(g, 3);
        PlayUntil(g, () => g.State == GameState.Report && g.SunkThisContact.Any(), hours: 20);
        Shot(w, c, "report");
        g.Continue();
        if (g.State == GameState.Patrol) Shot(w, c, "patrol");
        w.Close();
    }

    [AvaloniaFact]
    public void The_summary_initials_and_the_records()
    {
        var (w, c, g) = Open(seed: 2);
        Start(g, 1, level: 0);
        PlayUntil(g, () => g.State == GameState.Summary, hours: 6);
        Shot(w, c, "summary");
        g.Continue();
        if (g.State == GameState.EnterInitials)
        {
            g.Initials!.Type('A');
            g.Initials.Type('V');
            Shot(w, c, "initials");
            g.Initials.Type('A');
            g.Idle(3);
        }
        Assert.Equal(GameState.HighScores, g.State);
        g.Idle(20);
        Shot(w, c, "records");
        w.Close();
    }

    [AvaloniaFact]
    public void Clicks_work_the_title_the_buttons_and_the_chart()
    {
        var (w, c, g) = Open();
        c.Click(GameCanvas.MenuRect(0).Center);
        Assert.Equal(2, g.ScenarioIndex);
        c.Click(GameCanvas.MenuRect(2).Center);
        Assert.Equal(GameState.Briefing, g.State);
        c.Click(new Avalonia.Point(500, 300));
        Assert.Equal(GameState.Action, g.State);
        c.Click(GameCanvas.ButtonRect(4).Center);
        Assert.Equal(Boat.PeriscopeDepth, g.Boat.OrderedDepth);
        c.Click(GameCanvas.ButtonRect(3).Center);
        Assert.Equal(View.Chart, g.View);
        // A click east of the boat on the chart steers east.
        c.Click(new Avalonia.Point(GameCanvas.ViewRect.Center.X + 200, GameCanvas.ViewRect.Center.Y));
        Assert.Equal(90, Angles.Compass(g.Boat.OrderedHeading));
        w.Close();
    }
}
