using AVASilentService.Models;

namespace AVASilentService.Engine;

public enum GameState { Title, Briefing, Action, Lost, Report, Patrol, Summary, Paused, EnterInitials, HighScores }

public enum View { Scope, Chart }

public enum Sfx
{
    Select, Bell, Dive, Surface, Launch, Hit, Dud, Gun, Splash, Ping, Charge, Damage, Breakup, Alarm, Reload,
    Victory, Lost,
}

public enum ScenarioKind { Practice, Convoy, Night, Patrol }

public sealed record Scenario(ScenarioKind Kind, string Name, string Blurb)
{
    public static readonly IReadOnlyList<Scenario> All =
    [
        new(ScenarioKind.Practice, "TARGET PRACTICE", "ONE MERCHANT, NO ESCORT: LEARN THE BOAT AND THE TORPEDOES"),
        new(ScenarioKind.Convoy, "CONVOY ACTION", "A DAYLIGHT CONVOY WITH ITS ESCORTS"),
        new(ScenarioKind.Night, "NIGHT ACTION", "A CONVOY AFTER DARK: HARD TO SEE, AND HARD TO BE SEEN"),
        new(ScenarioKind.Patrol, "WAR PATROL", "UP TO SIX CONVOYS ON ONE LOAD OF TORPEDOES. COME HOME TO COUNT THEM"),
    ];
}

/// <summary>
/// How hard the war is. The TDC (torpedo data computer) aims for you on the first two levels: exactly as a Cadet,
/// from a rough estimate of the target's course and speed as an Officer. A Captain aims down the periscope by eye.
/// </summary>
public sealed record Level(
    string Name, string Blurb, bool Tdc, double TdcError, double DudChance, double EscortSkill, double DepthGuess,
    int Pattern, double GunSkill)
{
    public static readonly IReadOnlyList<Level> All =
    [
        new("CADET", "THE TDC AIMS EXACTLY. SLEEPY ESCORTS, NO DUDS", true, 0, 0, 0.55, 70, 5, 0.5),
        new("OFFICER", "THE TDC AIMS FROM ESTIMATES. ONE TORPEDO IN TEN IS A DUD", true, 1, 0.1, 0.8, 45, 7, 0.75),
        new("CAPTAIN", "NO TDC: LEAD THE TARGET BY EYE. SHARP ESCORTS, MORE DUDS", false, 1, 0.18, 1.0, 30, 9, 1.0),
    ];
}

public sealed record Sinking(string Name, string Kind, int Tons, int Contact);

/// <summary>
/// The game: the title and its choices, briefings, the action itself (in GameEngine.Action.cs), reports, the patrol
/// between convoys, and the records. Everything runs in fixed 1/60 s steps from one seeded random source, so a seed
/// always plays the same patrol.
/// </summary>
public sealed partial class GameEngine
{
    public const double TitleIdleSeconds = 20;
    public const double AttractSeconds = 150;
    public const double HighScoreSeconds = 9;
    public const double BriefingSeconds = 8;
    public const int MaxContacts = 6;
    /// <summary>Game seconds before an engagement ends on its own: the convoy has got away.</summary>
    public const double ActionLimit = 100 * 60;
    public static readonly int[] TimeScales = [1, 2, 4, 8, 16];

    private Random _rng;
    private double _accumulator;
    private GameState _beforePause;

    public GameEngine(int seed = 2026, RecordTable? table = null)
    {
        _rng = new Random(seed);
        Records = table ?? RecordTable.Load();
    }

    public event Action<Sfx>? Sound;
    public bool Silent { get; set; }

    public GameState State { get; private set; } = GameState.Title;
    public double StateTime { get; private set; }
    public RecordTable Records { get; }
    public InitialsEntry? Initials { get; private set; }
    public int NewEntryIndex { get; private set; } = -1;

    public bool Demo { get; private set; }
    public AttractPilot? Pilot { get; private set; }
    private double _demoTime;

    // ----- the title's choices -----
    public int ScenarioIndex { get; private set; } = 1;
    public int LevelIndex { get; private set; } = 1;
    public int MenuIndex { get; private set; }
    public const int MenuItems = 3;
    public Scenario Scenario => Scenario.All[ScenarioIndex];
    public Level Level => Level.All[LevelIndex];

    // ----- the patrol -----
    public Boat Boat { get; private set; } = new();
    /// <summary>Which convoy of the patrol this is, from 1.</summary>
    public int ContactNumber { get; private set; }
    public List<Sinking> Sunk { get; } = [];
    public int Tonnage => Sunk.Sum(s => s.Tons);
    public bool BoatLost { get; private set; }
    /// <summary>How the last engagement ended, for its report.</summary>
    public string Outcome { get; private set; } = "";
    public int PatrolChoice { get; private set; }

    // ----- the engagement -----
    public Convoy Convoy { get; private set; } = new();
    public IEnumerable<Ship> Ships => Convoy.Ships;
    public List<Torpedo> Torpedoes { get; } = [];
    public List<DepthCharge> Charges { get; } = [];
    public List<Effect> Effects { get; } = [];
    public bool Night { get; private set; }
    /// <summary>How far one can see, as a share of a clear day's.</summary>
    public double Visibility { get; private set; } = 1;
    public string Weather { get; private set; } = "CLEAR";
    /// <summary>The thermal layer: below it, the escorts' sonar hears half as far.</summary>
    public double Layer { get; private set; } = 180;
    public double GameTime { get; private set; }
    /// <summary>The hour the engagement began, for the clock.</summary>
    public double StartHour { get; private set; }
    public int TimeScale { get; private set; } = 1;

    public View View { get; set; } = View.Scope;
    /// <summary>The periscope's (or binoculars') bearing, true.</summary>
    public double ScopeBearing { get; set; }
    public bool HighPower { get; set; }
    public Ship? Target { get; private set; }
    /// <summary>The scope follows the target until it's trained by hand.</summary>
    public bool ScopeLocked { get; private set; }
    public List<Vec> Track { get; } = [];

    public string Message { get; private set; } = "";
    public uint MessageColor { get; private set; } = 0xFFF2F2F2;
    public double MessageTime { get; private set; }
    public List<string> Log { get; } = [];

    private void Play(Sfx s)
    {
        if (!Silent && !Demo) Sound?.Invoke(s);
    }

    private void Say(string text, uint color = 0xFFF2F2F2)
    {
        Message = text;
        MessageColor = color;
        MessageTime = 0;
        Log.Add(text);
        if (Log.Count > 6) Log.RemoveAt(0);
    }

    // ----- time ----------------------------------------------------------------------------------

    public void Update(double dt)
    {
        int scale = State == GameState.Action ? TimeScale : 1;
        _accumulator += Math.Min(dt, 0.1) * scale;
        while (_accumulator >= Field.Step)
        {
            _accumulator -= Field.Step;
            Step();
            if (State != GameState.Action && scale > 1) { _accumulator = 0; break; }
        }
    }

    public void Step()
    {
        double dt = Field.Step;
        StateTime += dt;
        MessageTime += dt;
        if (Demo && Pilot is not null && State is not (GameState.HighScores or GameState.Title)) Pilot.Act(this, dt);
        if (Demo && _demoTime > AttractSeconds * Math.Max(1, TimeScale) && State != GameState.HighScores)
        {
            ShowHighScores(-1);
            return;
        }
        _demoTime += dt;
        switch (State)
        {
            case GameState.Title:
                if (StateTime > TitleIdleSeconds) StartDemo();
                break;
            case GameState.Briefing:
                if (StateTime > BriefingSeconds) BeginAction();
                break;
            case GameState.Action:
                Simulate(dt);
                break;
            case GameState.Lost:
                foreach (var e in Effects) e.Age += dt;
                if (StateTime > 6) EndPatrol();
                break;
            case GameState.Report:
                if (Demo && StateTime > 5) Continue();
                break;
            case GameState.Patrol:
                if (Demo && StateTime > 4) Continue();
                break;
            case GameState.Summary:
                if (StateTime > 10) FinishSummary();
                break;
            case GameState.EnterInitials:
                if (Initials is { IsDone: true } done)
                {
                    int place = Records.Insert(done.Initials, Tonnage, Sunk.Count, ScenarioIndex, LevelIndex, BoatLost);
                    Records.Save();
                    ShowHighScores(place);
                }
                break;
            case GameState.HighScores:
                if (StateTime > HighScoreSeconds) ReturnToTitle();
                break;
        }
    }

    private void SetState(GameState s)
    {
        State = s;
        StateTime = 0;
    }

    public void SetTimeScale(int scale)
    {
        int i = Array.IndexOf(TimeScales, scale);
        TimeScale = i < 0 ? 1 : scale;
    }

    public void FasterTime(int delta)
    {
        int i = Math.Clamp(Array.IndexOf(TimeScales, TimeScale) + delta, 0, TimeScales.Length - 1);
        TimeScale = TimeScales[i];
    }

    /// <summary>Back to normal time: something needs the captain's attention.</summary>
    private void Attention()
    {
        if (!Demo) TimeScale = 1;
    }

    // ----- the title -----------------------------------------------------------------------------

    public void MenuMove(int delta)
    {
        if (State != GameState.Title) return;
        MenuIndex = (MenuIndex + delta + MenuItems) % MenuItems;
        StateTime = 0;
        Play(Sfx.Select);
    }

    public void MenuChange(int delta)
    {
        if (State != GameState.Title) return;
        switch (MenuIndex)
        {
            case 0: ScenarioIndex = (ScenarioIndex + delta + Scenario.All.Count) % Scenario.All.Count; break;
            case 1: LevelIndex = (LevelIndex + delta + Level.All.Count) % Level.All.Count; break;
            case 2: if (delta > 0) StartPatrol(); return;
        }
        StateTime = 0;
        Play(Sfx.Select);
    }

    public void SetChoices(int scenario, int level)
    {
        ScenarioIndex = scenario;
        LevelIndex = level;
    }

    /// <summary>"Press start": from the title or the tables a new game; from a report, carry on.</summary>
    public void PressStart()
    {
        switch (State)
        {
            case GameState.Title:
                StartPatrol();
                break;
            case GameState.HighScores:
                ReturnToTitle();
                break;
            case GameState.Paused:
                Resume();
                break;
            default:
                if (Demo) ReturnToTitle();
                else Continue();
                break;
        }
    }

    /// <summary>Space on a screen between the action: on to the next thing.</summary>
    public void Continue()
    {
        switch (State)
        {
            case GameState.Briefing:
                BeginAction();
                break;
            case GameState.Report:
                if (BoatLost || Scenario.Kind != ScenarioKind.Patrol) EndPatrol();
                else if (ContactNumber >= MaxContacts || Boat.TorpedoesLeft == 0)
                {
                    Outcome = ContactNumber >= MaxContacts ? "THE PATROL IS OVER" : "OUT OF TORPEDOES: HOMEWARD BOUND";
                    EndPatrol();
                }
                else
                {
                    PatrolChoice = Demo && Pilot is not null && !Pilot.WantsAnother(this) ? 1 : 0;
                    SetState(GameState.Patrol);
                }
                break;
            case GameState.Patrol:
                if (PatrolChoice == 0) NextContact();
                else
                {
                    Outcome = "RETURNED TO BASE";
                    EndPatrol();
                }
                break;
            case GameState.Summary:
                FinishSummary();
                break;
        }
    }

    public void PatrolMove(int delta)
    {
        if (State != GameState.Patrol) return;
        PatrolChoice = (PatrolChoice + delta + 2) % 2;
        Play(Sfx.Select);
    }

    public void StartPatrol()
    {
        Demo = false;
        Pilot = null;
        BeginPatrol();
    }

    private void StartDemo()
    {
        Demo = true;
        Pilot = new AttractPilot(_rng.Next());
        ScenarioIndex = 1 + _rng.Next(2);
        LevelIndex = 1;
        _demoTime = 0;
        BeginPatrol();
        TimeScale = 4;
    }

    private void BeginPatrol()
    {
        Boat = new Boat();
        bool practice = Scenario.Kind == ScenarioKind.Practice;
        Boat.Arm(practice ? 4 : 14, practice ? 0 : 4, 60);
        Sunk.Clear();
        BoatLost = false;
        NewEntryIndex = -1;
        ContactNumber = 0;
        Log.Clear();
        NextContact();
    }

    public void ReturnToTitle()
    {
        Demo = false;
        Pilot = null;
        TimeScale = 1;
        SetState(GameState.Title);
    }

    private void ShowHighScores(int place)
    {
        Demo = false;
        Pilot = null;
        TimeScale = 1;
        NewEntryIndex = place;
        SetState(GameState.HighScores);
    }

    public void Pause()
    {
        if (State is GameState.Paused or GameState.Title or GameState.HighScores or GameState.EnterInitials || Demo) return;
        _beforePause = State;
        State = GameState.Paused;
    }

    public void Resume()
    {
        if (State == GameState.Paused) State = _beforePause;
    }

    // ----- the patrol between convoys --------------------------------------------------------------

    private void NextContact()
    {
        ContactNumber++;
        if (ContactNumber > 1)
        {
            // Days pass between convoys: the crew patches what it can, the battery is charged and the tubes loaded.
            Boat.Hull = Math.Max(0, Boat.Hull - 15);
            Boat.Broken.Clear();
            for (int i = 0; i < Boat.Tubes.Length; i++)
                if (Boat.Tubes[i] > 0 && !double.IsInfinity(Boat.Tubes[i])) Boat.Tubes[i] = 0;
        }
        Boat.Battery = 100;
        SetUpContact();
        SetState(GameState.Briefing);
    }

    /// <summary>The day of the patrol: convoys come a few days apart.</summary>
    public int PatrolDay => 3 + (ContactNumber - 1) * 4;

    private void EndPatrol()
    {
        TimeScale = 1;
        if (string.IsNullOrEmpty(Outcome)) Outcome = "THE PATROL IS OVER";
        if (BoatLost) Outcome = "LOST WITH ALL HANDS";
        SetState(GameState.Summary);
        Play(BoatLost ? Sfx.Lost : Sfx.Victory);
    }

    private void FinishSummary()
    {
        if (Demo) { ShowHighScores(-1); return; }
        if (Tonnage > 0 && Records.Qualifies(Tonnage))
        {
            Initials = new InitialsEntry(Records.LastInitials);
            SetState(GameState.EnterInitials);
            return;
        }
        ShowHighScores(-1);
    }

    // ----- setting up a convoy -------------------------------------------------------------------

    private void SetUpContact()
    {
        Convoy = new Convoy();
        Torpedoes.Clear();
        Charges.Clear();
        Effects.Clear();
        Track.Clear();
        Target = null;
        ScopeLocked = false;
        GameTime = 0;
        Outcome = "";
        _sensorTimer = 0;
        _trackTimer = 0;
        _pingTimer = 0;
        _endTimer = 0;

        var kind = Scenario.Kind;
        int n = ContactNumber;
        Night = kind == ScenarioKind.Night || (kind == ScenarioKind.Patrol && _rng.NextDouble() < 0.35);
        (Weather, Visibility) = _rng.Next(4) switch
        {
            0 => ("HAZE", 0.7),
            1 => ("SQUALLS", 0.55),
            _ => ("CLEAR", 1.0),
        };
        if (kind == ScenarioKind.Practice) (Weather, Visibility) = ("CLEAR", 1.0);
        Layer = 140 + _rng.Next(6) * 20;
        StartHour = Night ? 0.5 + _rng.NextDouble() * 2.5 : 8 + _rng.NextDouble() * 5;

        // The boat: surfaced, heading north, at the centre of the plot.
        Boat.Pos = new Vec(0, 0);
        Boat.Heading = Boat.OrderedHeading = 0;
        Boat.Depth = Boat.OrderedDepth = 0;
        Boat.Telegraph = Telegraph.TwoThirds;
        Boat.Speed = Boat.TelegraphKnots;
        ScopeBearing = 0;
        View = View.Scope;

        int merchants, escorts;
        switch (kind)
        {
            case ScenarioKind.Practice: merchants = 1; escorts = 0; break;
            case ScenarioKind.Patrol:
                merchants = 3 + _rng.Next(4);
                escorts = Math.Min(4, 1 + n / 2 + _rng.Next(2));
                break;
            default: merchants = 4 + _rng.Next(3); escorts = 2 + _rng.Next(2); break;
        }

        // The convoy starts 11 to 14 thousand yards off and steams across ahead of the boat.
        double start = kind == ScenarioKind.Practice ? 7000 : 11000 + _rng.NextDouble() * 3000;
        double bearing = Angles.Deg(-60 + _rng.NextDouble() * 120);
        var center = Vec.FromBearing(bearing) * start;
        var aimAt = new Vec((_rng.NextDouble() - 0.5) * 8000, 3000 + _rng.NextDouble() * 4000);
        Convoy.Center = center;
        Convoy.BaseCourse = Convoy.Course = Angles.Norm((aimAt - center).Bearing);
        Convoy.Knots = kind == ScenarioKind.Practice ? 7 : 7.5 + _rng.NextDouble() * 2;
        Convoy.LegTime = _rng.NextDouble() * Convoy.LegSeconds;
        Convoy.Leg = kind == ScenarioKind.Practice ? 0 : _rng.Next(Convoy.Zig.Length);

        var used = new HashSet<string>();
        int id = 0;
        int columns = merchants <= 3 ? merchants : merchants <= 6 ? 3 : 4;
        for (int i = 0; i < merchants; i++)
        {
            var k = kind == ScenarioKind.Practice ? ShipKind.Freighter : PickMerchant();
            int col = i % columns, row = i / columns;
            var station = new Vec((col - (columns - 1) / 2.0) * 650, -row * 550);
            AddShip(k, ShipNames.Merchant(_rng, used), id++, station);
        }
        Vec[] stations = [new(0, 1600), new(-1500, 200), new(1500, 200), new(0, -1700)];
        for (int i = 0; i < escorts; i++)
        {
            var k = i == 0 || _rng.NextDouble() < 0.5 ? ShipKind.Destroyer : ShipKind.Corvette;
            var s = AddShip(k, ShipNames.Escort(_rng, used), id++, stations[i] + new Vec(0, -(merchants - 1) / 3 * 275.0));
            s.State = EscortState.Screen;
        }
        // The sighting report plots the whole convoy.
        foreach (var s in Convoy.Ships)
        {
            s.Known = true;
            s.Plotted = s.Pos;
            s.PlotCourse = s.Heading;
            s.PlotKnots = s.Speed;
        }
        Say(kind == ScenarioKind.Practice ? "TARGET SIGHTED" : "CONVOY SIGHTED", 0xFFFFD84A);
        Log.Clear();
    }

    private ShipKind PickMerchant() => _rng.Next(10) switch
    {
        < 4 => ShipKind.Freighter,
        < 6 => ShipKind.Tanker,
        < 8 => ShipKind.Coaster,
        _ => ShipKind.Transport,
    };

    private Ship AddShip(ShipKind kind, string name, int id, Vec station)
    {
        double tons = kind.Tons * (0.85 + _rng.NextDouble() * 0.3);
        var ship = new Ship
        {
            Kind = kind,
            Name = name,
            Tons = kind.Escort ? (int)(Math.Round(tons / 10) * 10) : (int)(Math.Round(tons / 50) * 50),
            Id = id,
            Station = station,
            Health = kind.Health,
            Heading = Convoy.Course,
            OrderedHeading = Convoy.Course,
            Speed = Convoy.Knots,
            OrderedSpeed = Convoy.Knots,
            CourseError = Angles.Deg((_rng.NextDouble() - 0.5) * 24),
            SpeedError = (_rng.NextDouble() - 0.5) * 4,
        };
        ship.Pos = Convoy.Center + station.Rotated(Convoy.Course);
        Convoy.Ships.Add(ship);
        return ship;
    }

    private void BeginAction()
    {
        SetState(GameState.Action);
        if (!Demo) TimeScale = 1;
        // The scope starts on the convoy.
        var first = Convoy.Ships.Where(s => !s.Kind.Escort).OrderBy(s => Vec.Distance(s.Pos, Boat.Pos)).FirstOrDefault();
        if (first is not null) ScopeBearing = (first.Pos - Boat.Pos).Bearing;
        Play(Sfx.Bell);
    }

    // ----- the end of an engagement --------------------------------------------------------------

    private void EndAction(string outcome)
    {
        Outcome = outcome;
        TimeScale = 1;
        SetState(GameState.Report);
        Attention();
    }

    /// <summary>The ships sunk in the engagement just fought.</summary>
    public IEnumerable<Sinking> SunkThisContact => Sunk.Where(s => s.Contact == ContactNumber);

    // ----- for the tests -------------------------------------------------------------------------

    public void Idle(int steps)
    {
        for (int i = 0; i < steps; i++) Step();
    }

    /// <summary>Runs game seconds of the action (stopping early if the action ends).</summary>
    public void Run(double seconds)
    {
        int steps = (int)(seconds / Field.Step);
        for (int i = 0; i < steps && State == GameState.Action; i++) Step();
    }

    /// <summary>Straight into the action, past the briefing.</summary>
    public void SkipBriefing()
    {
        if (State == GameState.Briefing) BeginAction();
    }

    public void SetMessage(string text) => Say(text);

    /// <summary>Clears the sea, for a test to place ships of its own.</summary>
    public void ClearSea()
    {
        Convoy.Ships.Clear();
        Torpedoes.Clear();
        Charges.Clear();
        Effects.Clear();
        Target = null;
    }

    public Ship PlaceShip(ShipKind kind, Vec at, double heading, double knots, string name = "TEST SHIP")
    {
        var s = AddShip(kind, name, Convoy.Ships.Count + 100, new Vec(0, 0));
        s.Pos = at;
        s.Heading = s.OrderedHeading = heading;
        s.Speed = s.OrderedSpeed = knots;
        s.CourseError = s.SpeedError = 0;
        s.Independent = true;
        return s;
    }

    public void SetNight(bool night, double visibility = 1)
    {
        Night = night;
        Visibility = visibility;
    }

    public void SetLayer(double feet) => Layer = feet;
}
