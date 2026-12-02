using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using AVASilentService.Engine;
using AVASilentService.Models;

namespace AVASilentService.Views;

/// <summary>
/// The screen: a fixed 1024×768 picture scaled to fit the window. The top holds the bridge, periscope or sonar view, or
/// the chart; the panel below holds the gauges, the tubes, the target and the log. Runs the engine from a 60 Hz timer
/// and turns the keys, mouse and gamepad into orders.
/// </summary>
public sealed partial class GameCanvas : Control
{
    public const double ScreenWidth = 1024;
    public const double ScreenHeight = 768;
    /// <summary>Degrees a second the helm swings the ordered course, and the scope trains, with a key held.</summary>
    public const double HelmSpeed = 20, ScopeSpeed = 30;
    public static readonly double[] ChartRanges = [2500, 5000, 10000, 20000];

    private readonly DispatcherTimer? _timer;
    private DateTime _last = DateTime.Now;
    private double _clock;
    private readonly HashSet<Key> _held = [];
    private readonly Dictionary<string, bool> _padPrev = [];

    public GameEngine Engine { get; }
    public SoundManager Sound { get; }
    public InputHandler Input { get; } = new();
    /// <summary>How much sea the chart shows: half its width, in yards.</summary>
    public int ChartZoom { get; set; } = 2;

    public GameCanvas(bool silent = false) : this(new GameEngine(Environment.TickCount), new SoundManager(silent), startTimer: true) { }

    public GameCanvas(GameEngine engine, SoundManager sound, bool startTimer)
    {
        Engine = engine;
        Sound = sound;
        Engine.Sound += Sound.Play;
        Focusable = true;
        ClipToBounds = true;
        if (startTimer)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _timer.Tick += (_, _) => Tick();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _timer?.Start();
        Focus();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer?.Stop();
        Sound.Dispose();
        Input.Dispose();
    }

    public void Tick()
    {
        var now = DateTime.Now;
        double dt = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;
        _clock += dt;
        Input.Update();
        HandlePad();
        if (Engine.InAction) HoldKeys(dt);
        Engine.Update(dt);
        InvalidateVisual();
    }

    /// <summary>Held keys (and the stick) swing the helm and train the scope smoothly.</summary>
    private void HoldKeys(double dt)
    {
        var g = Engine;
        bool fast = _held.Contains(Key.LeftShift) || _held.Contains(Key.RightShift);
        double helm = (_held.Contains(Key.Right) ? 1 : 0) - (_held.Contains(Key.Left) ? 1 : 0) + Input.Helm;
        if (helm != 0) g.Steer(Angles.Deg(Math.Clamp(helm, -1, 1) * HelmSpeed * (fast ? 3 : 1) * dt));
        double scope = (_held.Contains(Key.D) || Input.PadRight ? 1 : 0) - (_held.Contains(Key.A) || Input.PadLeft ? 1 : 0);
        if (scope != 0) g.TrainScope(Angles.Deg(scope * ScopeSpeed * (fast ? 3 : 1) * (g.HighPower ? 0.3 : 1) * dt));
    }

    public void SetClock(double seconds) => _clock = seconds;

    // ----- the gamepad -------------------------------------------------------------------------

    private bool Edge(string name, bool now)
    {
        _padPrev.TryGetValue(name, out bool prev);
        _padPrev[name] = now;
        return now && !prev;
    }

    private void HandlePad()
    {
        var g = Engine;
        var i = Input;
        bool up = Edge("up", i.PadUp), down = Edge("down", i.PadDown), left = Edge("left", i.PadLeft), right = Edge("right", i.PadRight);
        bool sUp = Edge("sup", i.StickUp), sDown = Edge("sdown", i.StickDown);
        bool fire = Edge("fire", i.Fire), gun = Edge("gun", i.Gun), next = Edge("next", i.NextTarget), chart = Edge("chart", i.Chart);
        bool slower = Edge("slower", i.Slower), faster = Edge("faster", i.Faster), start = Edge("start", i.Start), back = Edge("back", i.Back);
        switch (g.State)
        {
            case GameState.Title:
                if (up || sUp) g.MenuMove(-1);
                if (down || sDown) g.MenuMove(1);
                if (left) g.MenuChange(-1);
                if (right) g.MenuChange(1);
                if (fire || start) g.PressStart();
                return;
            case GameState.Paused:
                if (start) g.Resume();
                if (back) g.ReturnToTitle();
                return;
            case GameState.EnterInitials when g.Initials is { } entry:
                if (up) entry.Cycle(1);
                if (down) entry.Cycle(-1);
                if (left) entry.Back();
                if (right) entry.Move(1);
                if (fire || gun) entry.Advance();
                if (start) entry.Finish();
                return;
            case GameState.Patrol when !g.Demo:
                if (up || down || sUp || sDown) g.PatrolMove(1);
                if (fire || start) g.Continue();
                return;
        }
        if (g.Demo || g.State != GameState.Action)
        {
            if (fire || start) g.PressStart();
            return;
        }
        if (start) { g.Pause(); return; }
        if (sUp) g.ChangeSpeed(1);
        if (sDown) g.ChangeSpeed(-1);
        if (up) g.ChangeDepth(-1);
        if (down) g.ChangeDepth(1);
        if (fire) g.FireTorpedo();
        if (gun) g.FireGun();
        if (next) g.NextTarget();
        if (chart) g.ToggleView();
        if (slower) g.FasterTime(-1);
        if (faster) g.FasterTime(1);
        if (back) g.BreakOff();
    }

    // ----- the keyboard --------------------------------------------------------------------------

    protected override void OnKeyUp(KeyEventArgs e) => _held.Remove(e.Key);

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _held.Clear();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        var g = Engine;
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (e.Key == Key.S && ctrl)
        {
            SaveScreenshot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), $"AVASilentService_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png"));
            return;
        }
        if (g.State == GameState.EnterInitials && g.Initials is { } entry)
        {
            InitialsKey(entry, e.Key);
            return;
        }
        if (e.Key == Key.M) { Sound.IsMuted = !Sound.IsMuted; return; }
        _held.Add(e.Key);
        switch (g.State)
        {
            case GameState.Title:
                switch (e.Key)
                {
                    case Key.Up or Key.W: g.MenuMove(-1); break;
                    case Key.Down or Key.S: g.MenuMove(1); break;
                    case Key.Left or Key.A: g.MenuChange(-1); break;
                    case Key.Right or Key.D: g.MenuChange(1); break;
                    case Key.Enter or Key.Space: g.PressStart(); break;
                    case Key.Escape: (TopLevel.GetTopLevel(this) as Window)?.Close(); break;
                }
                return;
            case GameState.HighScores:
                if (e.Key is Key.Enter or Key.Space) g.PressStart();
                else if (e.Key == Key.Escape) g.ReturnToTitle();
                return;
            case GameState.Paused:
                if (e.Key == Key.Escape) g.ReturnToTitle();
                else g.Resume();
                return;
        }
        if (g.Demo)
        {
            if (e.Key is Key.Enter or Key.Space or Key.Escape) g.PressStart();
            return;
        }
        if (g.State == GameState.Patrol)
        {
            if (e.Key is Key.Up or Key.Down or Key.W or Key.S) g.PatrolMove(1);
            else if (e.Key is Key.Enter or Key.Space) g.Continue();
            return;
        }
        if (g.State != GameState.Action)
        {
            if (e.Key is Key.Enter or Key.Space) g.Continue();
            else if (e.Key == Key.Escape && g.State != GameState.Lost) g.Pause();
            return;
        }
        switch (e.Key)
        {
            case Key.Up: g.ChangeSpeed(1); break;
            case Key.Down: g.ChangeSpeed(-1); break;
            case Key.W or Key.PageUp: g.ChangeDepth(-1); break;
            case Key.S or Key.PageDown: g.ChangeDepth(1); break;
            case Key.C: g.CrashDive(); break;
            case Key.Q: g.HighPower = !g.HighPower; break;
            case Key.Space or Key.F: g.FireTorpedo(); break;
            case Key.G: g.FireGun(); break;
            case Key.T: g.NextTarget(1); break;
            case Key.R: g.NextTarget(-1); break;
            case Key.Tab or Key.V: g.ToggleView(); break;
            case Key.Z: ChartZoom = Math.Max(0, ChartZoom - 1); break;
            case Key.X: ChartZoom = Math.Min(ChartRanges.Length - 1, ChartZoom + 1); break;
            case Key.B: g.BreakOff(); break;
            case >= Key.D1 and <= Key.D5: g.SetTimeScale(GameEngine.TimeScales[e.Key - Key.D1]); break;
            case Key.OemPlus or Key.Add or Key.OemCloseBrackets: g.FasterTime(1); break;
            case Key.OemMinus or Key.Subtract or Key.OemOpenBrackets: g.FasterTime(-1); break;
            case Key.P or Key.Escape: g.Pause(); break;
        }
    }

    private static void InitialsKey(InitialsEntry entry, Key key)
    {
        switch (key)
        {
            case Key.Up: entry.Cycle(1); break;
            case Key.Down: entry.Cycle(-1); break;
            case Key.Left or Key.Back: entry.Back(); break;
            case Key.Right: entry.Move(1); break;
            case Key.Space: entry.Advance(); break;
            case Key.Enter: entry.Finish(); break;
            case Key.OemPeriod or Key.Decimal: entry.Type('.'); break;
            case >= Key.A and <= Key.Z: entry.Type((char)('A' + (key - Key.A))); break;
            case >= Key.D0 and <= Key.D9: entry.Type((char)('0' + (key - Key.D0))); break;
            case >= Key.NumPad0 and <= Key.NumPad9: entry.Type((char)('0' + (key - Key.NumPad0))); break;
        }
    }

    // ----- the mouse -----------------------------------------------------------------------------

    private Point ToScreen(Point p)
    {
        var (s, ox, oy) = Fit();
        return s <= 0 ? default : new Point((p.X - ox) / s, (p.Y - oy) / s);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (!Engine.InAction) return;
        if (Engine.View == View.Chart) ChartZoom = Math.Clamp(ChartZoom + (e.Delta.Y > 0 ? -1 : 1), 0, ChartRanges.Length - 1);
        else Engine.HighPower = e.Delta.Y > 0;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus();
        Click(ToScreen(e.GetPosition(this)));
    }

    /// <summary>
    /// A click: on the title, a choice; on the chart, a new course toward that spot; on the scope, the ship there as the
    /// target; on the panel's buttons, what they say.
    /// </summary>
    public void Click(Point p)
    {
        var g = Engine;
        switch (g.State)
        {
            case GameState.Title:
                for (int i = 0; i < GameEngine.MenuItems; i++)
                    if (MenuRect(i).Contains(p))
                    {
                        while (g.MenuIndex != i) g.MenuMove(1);
                        g.MenuChange(1);
                        return;
                    }
                return;
            case GameState.Paused:
                g.Resume();
                return;
            case GameState.EnterInitials:
                return;
            case GameState.Patrol when !g.Demo:
                for (int i = 0; i < 2; i++)
                    if (PatrolRect(i).Contains(p))
                    {
                        if (g.PatrolChoice != i) g.PatrolMove(1);
                        g.Continue();
                    }
                return;
        }
        if (g.Demo || g.State != GameState.Action)
        {
            if (g.Demo) g.PressStart();
            else g.Continue();
            return;
        }
        for (int i = 0; i < Buttons.Length; i++)
            if (ButtonRect(i).Contains(p)) { PressButton(i); return; }
        if (!ViewRect.Contains(p)) return;
        if (g.View == View.Chart)
        {
            var at = FromChart(p);
            g.SetCourse((at - g.Boat.Pos).Bearing);
        }
        else if (g.ScopeMode != "SONAR")
        {
            double bearing = g.ScopeBearing + Math.Atan((p.X - ViewRect.Center.X) / Focal());
            var s = g.ShipAtBearing(bearing, Angles.Deg(g.HighPower ? 2 : 5));
            if (s is not null) g.SelectTarget(s);
        }
    }

    public static readonly string[] Buttons = ["FIRE", "GUN", "TARGET", "VIEW", "DIVE", "UP"];

    private void PressButton(int i)
    {
        var g = Engine;
        switch (i)
        {
            case 0: g.FireTorpedo(); break;
            case 1: g.FireGun(); break;
            case 2: g.NextTarget(); break;
            case 3: g.ToggleView(); break;
            case 4: g.ChangeDepth(1); break;
            case 5: g.ChangeDepth(-1); break;
        }
    }

    // ----- screenshots and fitting ---------------------------------------------------------------

    public void SaveScreenshot(string path)
    {
        var size = new PixelSize((int)Math.Max(1, Bounds.Width), (int)Math.Max(1, Bounds.Height));
        using var bitmap = new RenderTargetBitmap(size);
        bitmap.Render(this);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }

    private (double Scale, double X, double Y) Fit()
    {
        double s = Math.Min(Bounds.Width / ScreenWidth, Bounds.Height / ScreenHeight);
        return (s, (Bounds.Width - ScreenWidth * s) / 2, (Bounds.Height - ScreenHeight * s) / 2);
    }

    public override void Render(DrawingContext dc)
    {
        dc.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        var (s, ox, oy) = Fit();
        if (s <= 0) return;
        using (dc.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation(ox, oy)))
        using (dc.PushClip(new Rect(0, 0, ScreenWidth, ScreenHeight)))
            DrawScreen(dc);
    }
}
