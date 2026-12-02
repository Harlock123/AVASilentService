using AVASilentService.Models;

namespace AVASilentService.Engine;

/// <summary>
/// The computer captain, for the demonstration, the tests and the balance probe. It gets ahead of the convoy (on the
/// surface while no escort can see it), dives and closes at periscope depth, fires a spread at the biggest ship in
/// reach, then goes deep below the layer and creeps away from the escorts until they lose it. It uses the same orders
/// as a player; <see cref="Spread"/> is how far off its aim and its estimates are, in degrees.
/// </summary>
public sealed class AttractPilot(int seed)
{
    private readonly Random _rng = new(seed);
    private double _think;
    private int _salvo;
    private double _salvoGap;
    private Ship? _mark;
    private double _deepUntil;
    private readonly Dictionary<int, double> _waitFor = [];

    public double Spread { get; set; } = 1;
    public string Phase { get; private set; } = "";

    /// <summary>After a convoy: hunt another while she's fit and armed.</summary>
    public bool WantsAnother(GameEngine g) => g.Boat.Hull < 60 && g.Boat.TorpedoesLeft >= 4;

    public void Act(GameEngine g, double dt)
    {
        switch (g.State)
        {
            case GameState.Briefing:
                if (g.StateTime > 1.5) g.Continue();
                return;
            case GameState.Report or GameState.Summary:
                if (!g.Demo && g.StateTime > 1) g.Continue();
                return;
            case GameState.Patrol:
                if (!WantsAnother(g) && g.PatrolChoice == 0) g.PatrolMove(1);
                if (!g.Demo && g.StateTime > 1) g.Continue();
                return;
            case GameState.EnterInitials:
                g.Initials?.Finish();
                return;
            case GameState.Action:
                Fight(g, dt);
                return;
        }
    }

    private void Fight(GameEngine g, double dt)
    {
        var b = g.Boat;
        if (_salvo > 0)
        {
            _salvoGap -= dt;
            if (_salvoGap <= 0) FireNext(g);
            return;
        }
        _think -= dt;
        if (_think > 0) return;
        _think = 0.5;

        var escorts = g.Escorts.ToList();
        double nearest = escorts.Select(e => Vec.Distance(e.Pos, b.Pos)).DefaultIfEmpty(1e9).Min();
        var hunter = escorts.Where(e => e.State is EscortState.Attack or EscortState.Search && Vec.Distance(e.Pos, b.Pos) < 3500)
            .OrderBy(e => Vec.Distance(e.Pos, b.Pos)).FirstOrDefault();

        if (hunter is not null || g.GameTime < _deepUntil)
        {
            Evade(g, hunter);
            return;
        }

        if (b.Battery < 20 && nearest > 6000 && b.Telegraph != Telegraph.Flank || b.Surfaced && b.Battery < 45 && nearest > 7000 && Phase == "RECHARGE")
        {
            Phase = "RECHARGE";
            g.SetDepth(0);
            g.SetTelegraph(Telegraph.TwoThirds);
            g.SetCourse((b.Pos - g.Convoy.Center).Bearing);
            return;
        }

        var targets = g.Merchants.Where(s => s.Known && s.Alive).ToList();
        if (b.TorpedoesLeft == 0 && !(b.Shells > 0 && escorts.Count == 0))
        {
            Phase = "BREAK OFF";
            if (g.Merchants.Any(s => s.Alive) && b.TorpedoesLeft > 0) return;
            if (!g.BreakOff())
            {
                g.SetDepth(Math.Max(g.Layer + 40, 150));
                g.SetTelegraph(Telegraph.OneThird);
            }
            return;
        }
        if (targets.Count == 0)
        {
            Phase = "SEARCH";
            g.SetCourse((g.Convoy.Center - b.Pos).Bearing);
            g.SetDepth(nearest > 9000 ? 0 : 60);
            g.SetTelegraph(Telegraph.Full);
            return;
        }

        var t = targets.OrderByDescending(s => s.Tons * (s.Crippled ? 1.6 : 1) / (1 + Vec.Distance(s.Plotted, b.Pos) / 2500)
            * (_waitFor.TryGetValue(s.Id, out double w) && w > g.GameTime ? 0.1 : 1)).First();
        double r = Vec.Distance(t.Plotted, b.Pos);
        bool hidden = nearest > (g.Night ? 3000 : 9500) * g.Visibility;

        // The deck gun finishes off a cripple when no escort is about.
        if (b.Surfaced && escorts.Count == 0 && b.Shells > 0 && (t.Crippled || b.TorpedoesLeft == 0) && r < 3500)
        {
            Phase = "GUN";
            g.SelectTarget(t);
            g.SetTelegraph(Telegraph.OneThird);
            g.SetCourse((t.Pos - b.Pos).Bearing + Math.PI / 2);
            g.FireGun();
            return;
        }

        var spot = FiringSpot(g, t);
        bool inPosition = r < 3000 && (Vec.Distance(spot, b.Pos) < 600 || r < 2000);
        double heading = Lead(g, t);
        bool stern = b.LoadedBow == 0 && b.LoadedStern > 0;
        if (!inPosition)
        {
            Phase = "APPROACH";
            g.SetCourse((spot - b.Pos).Bearing);
            if (hidden) { g.SetDepth(0); g.SetTelegraph(Telegraph.Flank); }
            else
            {
                g.SetDepth(60);
                // Quieter the nearer the escorts are.
                g.SetTelegraph(nearest < 2000 ? Telegraph.OneThird : nearest < 3200 || b.Battery < 40 ? Telegraph.TwoThirds : Telegraph.Full);
            }
        }
        else
        {
            Phase = "ATTACK";
            if (!hidden || !b.Surfaced) g.SetDepth(60);
            // Slow, with the bow (or the stern, if only it is loaded) down the torpedo's track.
            g.SetTelegraph(b.Surfaced || nearest < 2500 ? Telegraph.OneThird : Telegraph.TwoThirds);
            g.SetCourse(stern ? heading + Math.PI : heading);
        }

        bool ready = b.Depth <= Boat.FiringDepth && (b.Surfaced ? !g.Escorts.Any() || hidden : b.AtPeriscopeDepth);
        bool waiting = _waitFor.TryGetValue(t.Id, out double until) && until > g.GameTime;
        double off = Math.Min(Math.Abs(Angles.Diff(b.Heading, heading)), b.LoadedStern > 0 ? Math.Abs(Angles.Diff(b.Heading + Math.PI, heading)) : 9);
        if (ready && t.SeenNow && !waiting && off < Angles.Deg(30) && r < 3200 && r > 450)
        {
            g.SelectTarget(t);
            _mark = t;
            _salvo = t.Tons > 7000 || t.Kind.Escort ? 3 : 2;
            if (t.Crippled || t.Hits > 0 && t.Health < 40) _salvo = 1;
            _salvoGap = 0;
            double run = r / (Torpedo.Knots * Field.Knot);
            _waitFor[t.Id] = g.GameTime + run + 25;
            Phase = "FIRE";
        }
    }

    /// <summary>A spot ahead of the target and off its track, that the boat can reach before the target does.</summary>
    private static Vec FiringSpot(GameEngine g, Ship t)
    {
        var b = g.Boat;
        var v = t.Velocity;
        double side = Math.Sign(t.Forward.Right.Dot(b.Pos - t.Plotted));
        if (side == 0) side = 1;
        double speed = (b.Surfaced ? 18 : 6.5) * Field.Knot;
        for (double T = 60; T < 3600; T += 60)
        {
            var p = t.Plotted + v * T + t.Forward.Right * (side * 2200);
            if (Vec.Distance(p, b.Pos) / speed <= T) return p;
        }
        return t.Plotted + t.Forward.Right * (side * 2200);
    }

    /// <summary>The pilot's own firing solution, with its estimates off by up to the spread.</summary>
    private double Lead(GameEngine g, Ship t)
    {
        double err = Angles.Deg(Spread);
        double course = t.Heading + (_rng.NextDouble() - 0.5) * err * 4;
        double knots = Math.Max(0, t.Speed * (1 + (_rng.NextDouble() - 0.5) * Spread * 0.06));
        var hit = Angles.Intercept(g.Boat.Pos, t.Plotted, Vec.FromBearing(course) * (knots * Field.Knot), Torpedo.Knots * Field.Knot);
        return (hit?.Heading ?? (t.Plotted - g.Boat.Pos).Bearing) + (_rng.NextDouble() - 0.5) * err;
    }

    private void FireNext(GameEngine g)
    {
        var t = _mark;
        if (t is null || !t.Alive) { _salvo = 0; return; }
        int n = _salvo;
        double r = Math.Max(300, Vec.Distance(t.Plotted, g.Boat.Pos));
        double width = t.Kind.Length * 0.32 / r;
        double offset = n switch { 3 => -width, 2 => width, _ => 0 };
        if (g.Level.Tdc) g.SelectTarget(t);
        else g.TrainScope(Angles.Diff(Lead(g, t), g.ScopeBearing));
        g.FireTorpedo(g.Level.Tdc ? offset : offset * 0.5);
        _salvo--;
        _salvoGap = 1.3;
        if (_salvo == 0 && g.Escorts.Any(e => Vec.Distance(e.Pos, g.Boat.Pos) < 4500))
            _deepUntil = g.GameTime + 90;
    }

    private void Evade(GameEngine g, Ship? hunter)
    {
        var b = g.Boat;
        Phase = "EVADE";
        g.SetDepth(Math.Min(280, Math.Max(g.Layer + 60, 200)));
        if (hunter is null)
        {
            g.SetTelegraph(Telegraph.OneThird);
            g.SetCourse((b.Pos - g.Convoy.Center).Bearing);
            return;
        }
        double d = Vec.Distance(hunter.Pos, b.Pos);
        // Turn across the hunter's run, and sprint when it's about to pass over.
        double across = hunter.Heading + Math.PI / 2;
        if (Math.Abs(Angles.Diff(across, b.Heading)) > Math.PI / 2) across += Math.PI;
        g.SetCourse(d < 1200 ? across : (b.Pos - hunter.Pos).Bearing);
        // A sprint only while it's right overhead and deaf from its own run.
        bool deaf = hunter.State == EscortState.Attack && d < 300;
        g.SetTelegraph(deaf && b.Battery > 10 ? Telegraph.Full : Telegraph.OneThird);
        if (b.Depth > g.Layer && d > 1500) _deepUntil = Math.Max(_deepUntil, g.GameTime + 30);
    }
}
