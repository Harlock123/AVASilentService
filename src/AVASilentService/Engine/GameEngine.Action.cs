using AVASilentService.Models;

namespace AVASilentService.Engine;

/// <summary>The action: the boat, the convoy, the escorts' hunt, torpedoes, depth charges and the deck gun.</summary>
public sealed partial class GameEngine
{
    /// <summary>How far the boat can see by day from the bridge, and through the periscope (yards).</summary>
    public const double BridgeSight = 12000, ScopeSight = 9000;
    /// <summary>At night one sees this share as far (a burning ship lights up the sea).</summary>
    public const double NightSight = 0.3;
    /// <summary>How far the hydrophones hear a ship (fast escorts are louder).</summary>
    public const double HearRange = 6500, HearFastRange = 9000;
    /// <summary>How far an escort sees a surfaced boat by day, and at night.</summary>
    public const double EscortSightDay = 8000, EscortSightNight = 2200;
    /// <summary>The escorts' sonar range against a boat at 4 knots above the layer is about this.</summary>
    public const double SonarRange = 1500;
    /// <summary>The deck gun's reach.</summary>
    public const double GunRange = 4500;
    public const double EscortGunRange = 5000;
    /// <summary>Beyond this the convoy has got away.</summary>
    public const double EscapeRange = 15000;

    private double _sensorTimer, _trackTimer, _pingTimer, _endTimer;
    private bool _warnedDepth, _warnedBattery;

    public double Hour => (StartHour + GameTime / 3600) % 24;

    public IEnumerable<Ship> Escorts => Convoy.Ships.Where(s => s.Kind.Escort && s.Alive);
    public IEnumerable<Ship> Merchants => Convoy.Ships.Where(s => !s.Kind.Escort);
    /// <summary>Escorts hunting the boat: searching or attacking.</summary>
    public IEnumerable<Ship> Hunters => Escorts.Where(e => e.State is EscortState.Attack or EscortState.Search);

    private void Simulate(double dt)
    {
        GameTime += dt;
        MoveBoat(dt);
        MoveConvoy(dt);
        foreach (var s in Convoy.Ships.ToList())
        {
            if (s.Gone) continue;
            if (s.Kind.Escort && s.Alive) Hunt(s, dt);
            else if (s.Alive && !s.Independent) KeepStation(s);
            else if (s.Crippled) s.OrderedSpeed = 0;
            MoveShip(s, dt);
        }
        MoveTorpedoes(dt);
        SinkCharges(dt);
        for (int i = Effects.Count - 1; i >= 0; i--)
        {
            Effects[i].Age += dt;
            if (Effects[i].Age > Effects[i].Life) Effects.RemoveAt(i);
        }
        _sensorTimer -= dt;
        if (_sensorTimer <= 0)
        {
            _sensorTimer = 0.5;
            Look(0.5);
            Listen();
        }
        if (ScopeLocked && Target is { Known: true } t && !t.Gone) ScopeBearing = Angles.Norm((t.Plotted - Boat.Pos).Bearing);
        if (Target is { Gone: true }) Target = null;
        _trackTimer -= dt;
        if (_trackTimer <= 0)
        {
            _trackTimer = 15;
            Track.Add(Boat.Pos);
            if (Track.Count > 400) Track.RemoveAt(0);
        }
        if (!Boat.Surfaced && Escorts.Any(e => e.State == EscortState.Attack && Vec.Distance(e.Pos, Boat.Pos) < 4000))
        {
            _pingTimer -= dt;
            if (_pingTimer <= 0) { _pingTimer = 2.6; Play(Sfx.Ping); }
        }
        CheckEnd(dt);
    }

    // ----- the boat ------------------------------------------------------------------------------

    private void MoveBoat(double dt)
    {
        var b = Boat;
        double want = b.TelegraphKnots;
        b.Speed += Math.Clamp(want - b.Speed, -0.5 * dt, 0.3 * dt);
        double rate = Angles.Deg(3.5) * Math.Clamp(b.Speed / 5, 0.25, 1);
        b.Heading = Angles.TurnToward(b.Heading, b.OrderedHeading, rate * dt);
        b.Pos += Vec.FromBearing(b.Heading) * (b.Speed * Field.Knot * dt);

        bool wasSurfaced = b.Surfaced;
        if (b.Depth < b.OrderedDepth) b.Depth = Math.Min(b.OrderedDepth, b.Depth + Boat.DiveRate * dt);
        else if (b.Depth > b.OrderedDepth) b.Depth = Math.Max(b.OrderedDepth, b.Depth - Boat.RiseRate * dt);
        if (!wasSurfaced && b.Surfaced)
        {
            Say("SURFACED");
            Play(Sfx.Surface);
            if (View == View.Scope) HighPower = false;
        }

        // The battery runs the motors submerged; on the surface the diesels drive her and charge it.
        if (!b.Surfaced)
        {
            b.Battery = Math.Max(0, b.Battery - (0.004 + 0.0008 * b.Speed * b.Speed) * dt);
            if (b.Battery <= 0 && !_warnedBattery) { _warnedBattery = true; Say("THE BATTERY IS FLAT: SURFACE!", 0xFFFF5A4A); Attention(); }
        }
        else if (b.Works(Part.Diesels))
        {
            double charge = b.Telegraph switch { Telegraph.Flank => 0, Telegraph.Full => 0.025, _ => 0.07 };
            b.Battery = Math.Min(100, b.Battery + charge * dt);
            if (b.Battery > 5) _warnedBattery = false;
        }

        // Below test depth the hull gives; a badly hurt hull leaks when deep.
        if (b.Depth > Boat.TestDepth)
        {
            b.Hull += (b.Depth - Boat.TestDepth) / 100 * dt;
            if (!_warnedDepth) { _warnedDepth = true; Say("BELOW TEST DEPTH: THE HULL IS GROANING", 0xFFFF5A4A); Play(Sfx.Damage); }
        }
        else _warnedDepth = false;
        if (b.Hull > 70 && b.Depth > 100) b.Hull += 0.01 * dt;

        // Repairs, one thing at a time.
        if (b.Broken.Count > 0)
        {
            var part = b.Broken.Keys.First();
            b.Broken[part] -= dt;
            if (b.Broken[part] <= 0)
            {
                b.Broken.Remove(part);
                Say($"{Boat.PartName(part)} REPAIRED", 0xFF6CF07A);
            }
        }

        if (b.Works(Part.Tubes))
            for (int i = 0; i < b.Tubes.Length; i++)
                if (b.Tubes[i] > 0 && !double.IsInfinity(b.Tubes[i]))
                {
                    b.Tubes[i] -= dt;
                    if (b.Tubes[i] <= 0) { b.Tubes[i] = 0; Play(Sfx.Reload); }
                }
        b.GunCooldown -= dt;

        if (b.Hull >= 100) LoseBoat();
    }

    private void LoseBoat()
    {
        Boat.Hull = 100;
        BoatLost = true;
        Say("SHE'S BREAKING UP...", 0xFFFF5A4A);
        Play(Sfx.Breakup);
        TimeScale = 1;
        SetState(GameState.Lost);
    }

    // ----- the captain's orders ------------------------------------------------------------------

    public bool InAction => State == GameState.Action && !Demo;

    /// <summary>Puts the helm over: the ordered course swings by this much.</summary>
    public void Steer(double radians) => Boat.OrderedHeading = Angles.Norm(Boat.OrderedHeading + radians);

    public void SetCourse(double bearing) => Boat.OrderedHeading = Angles.Norm(bearing);

    public void ChangeSpeed(int delta) => SetTelegraph((Telegraph)Math.Clamp((int)Boat.Telegraph + delta, 0, 4));

    public void SetTelegraph(Telegraph t)
    {
        if (t == Boat.Telegraph) return;
        Boat.Telegraph = t;
        Play(Sfx.Bell);
    }

    /// <summary>Orders the next depth up (negative) or down (positive) the list: surface, periscope, 100 feet and on.</summary>
    public void ChangeDepth(int delta)
    {
        int i = Array.FindIndex(Boat.Depths, d => d >= Boat.OrderedDepth - 1);
        if (i < 0) i = Boat.Depths.Length - 1;
        SetDepth(Boat.Depths[Math.Clamp(i + delta, 0, Boat.Depths.Length - 1)]);
    }

    public void SetDepth(double feet)
    {
        feet = Math.Clamp(feet, 0, Boat.MaxOrderedDepth);
        if (Math.Abs(feet - Boat.OrderedDepth) < 0.5) return;
        bool diving = Boat.OrderedDepth < 1 && feet >= 1;
        Boat.OrderedDepth = feet;
        if (diving) { Say("DIVE! DIVE!"); Play(Sfx.Dive); }
        else if (feet < 1) { Say("SURFACE! BLOW ALL BALLAST"); Play(Sfx.Surface); }
        else Say($"MAKE YOUR DEPTH {feet:0} FEET");
    }

    /// <summary>Straight down to 150 feet at full speed.</summary>
    public void CrashDive()
    {
        if (Boat.OrderedDepth < 150) SetDepth(150);
        if (Boat.Telegraph < Telegraph.Full) SetTelegraph(Telegraph.Full);
        Say("CRASH DIVE!", 0xFFFFD84A);
    }

    public void TrainScope(double radians)
    {
        ScopeBearing = Angles.Norm(ScopeBearing + radians);
        ScopeLocked = false;
    }

    public void ToggleView() => View = View == View.Scope ? View.Chart : View.Scope;

    /// <summary>What the scope view shows now.</summary>
    public string ScopeMode => Boat.Surfaced ? "BRIDGE" : Boat.AtPeriscopeDepth && Boat.Works(Part.Periscope) ? "PERISCOPE" : "SONAR";

    /// <summary>The ships one can pick as a target: plotted and still afloat, nearest first.</summary>
    public List<Ship> Targets() => Convoy.Ships.Where(s => s.Known && s.Alive)
        .OrderBy(s => Vec.Distance(s.Plotted, Boat.Pos)).ToList();

    public void NextTarget(int delta = 1)
    {
        var list = Targets();
        if (list.Count == 0) { Say("NO TARGETS"); return; }
        int i = Target is null ? (delta > 0 ? 0 : list.Count - 1) : (list.IndexOf(Target) + delta + list.Count) % list.Count;
        if (Target is not null && list.IndexOf(Target) < 0) i = 0;
        SelectTarget(list[i]);
        Play(Sfx.Select);
    }

    public void SelectTarget(Ship? s)
    {
        Target = s;
        ScopeLocked = s is not null;
        if (s is not null) ScopeBearing = Angles.Norm((s.Plotted - Boat.Pos).Bearing);
    }

    /// <summary>The ship nearest a bearing within a few degrees, as a click on the scope picks it.</summary>
    public Ship? ShipAtBearing(double bearing, double within)
    {
        return Convoy.Ships.Where(s => s.Known && s.Alive && s.SeenNow)
            .Select(s => (s, d: Math.Abs(Angles.Diff((s.Pos - Boat.Pos).Bearing, bearing))))
            .Where(x => x.d < within).OrderBy(x => x.d).Select(x => x.s).FirstOrDefault();
    }

    /// <summary>
    /// The heading a torpedo will run on: with the TDC and a target, aimed to meet it from the estimated course and speed;
    /// without, straight down the scope's bearing.
    /// </summary>
    public double TorpedoHeading(double offset = 0)
    {
        double heading = ScopeBearing;
        if (Level.Tdc && Target is { Known: true, Alive: true } t)
        {
            double err = Level.TdcError;
            double course = t.Heading + t.CourseError * err;
            double knots = Math.Max(0, t.Speed + t.SpeedError * err);
            var at = err == 0 ? t.Pos : t.Plotted;
            var hit = Angles.Intercept(Boat.Pos, at, Vec.FromBearing(course) * (knots * Field.Knot), Torpedo.Knots * Field.Knot);
            heading = hit?.Heading ?? (at - Boat.Pos).Bearing;
        }
        return Angles.Norm(heading + offset);
    }

    /// <summary>Fires a torpedo from the tube that bears; the offset spreads a salvo. False if it can't be fired.</summary>
    public bool FireTorpedo(double offset = 0)
    {
        if (State != GameState.Action) return false;
        var b = Boat;
        if (b.Depth > Boat.FiringDepth) { Say("TOO DEEP TO FIRE"); return false; }
        if (!b.Works(Part.Tubes)) { Say("THE TUBES ARE DAMAGED"); return false; }
        double heading = TorpedoHeading(offset);
        int tube = b.TubeFor(heading);
        if (tube < 0)
        {
            Say(b.TorpedoesLeft == 0 ? "NO TORPEDOES LEFT" : "NO TUBE READY ON THAT BEARING");
            return false;
        }
        b.Fire(tube);
        bool bow = tube < Boat.BowTubes;
        var start = b.Pos + Vec.FromBearing(b.Heading) * (bow ? 35 : -35);
        Torpedoes.Add(new Torpedo { Pos = start, Start = start, Heading = heading, Dud = _rng.NextDouble() < Level.DudChance });
        Play(Sfx.Launch);
        Say($"FIRE {tube + 1}!  {(bow ? "BOW" : "STERN")} TUBE, RUNNING {Angles.Compass(heading):000}");
        return true;
    }

    public bool FireGun()
    {
        if (State != GameState.Action) return false;
        var b = Boat;
        if (!b.Surfaced) { Say("THE GUN CAN ONLY FIRE ON THE SURFACE"); return false; }
        if (b.Shells <= 0) { Say("NO SHELLS LEFT"); return false; }
        if (b.GunCooldown > 0) return false;
        if (Target is not { Alive: true, SeenNow: true } t) { Say("NO TARGET IN SIGHT FOR THE GUN"); return false; }
        double range = Vec.Distance(t.Pos, b.Pos);
        if (range > GunRange) { Say("OUT OF GUN RANGE"); return false; }
        b.Shells--;
        b.GunCooldown = 2.5;
        Play(Sfx.Gun);
        double chance = 0.8 * Math.Pow(1 - range / GunRange, 0.7) * (Night ? 0.6 : 1) * Math.Clamp(t.Kind.Length / 120, 0.6, 1.2);
        if (_rng.NextDouble() < chance)
        {
            var at = t.Pos + t.Forward * ((_rng.NextDouble() - 0.5) * t.Kind.Length * 0.7);
            Effects.Add(new Effect { Kind = EffectKind.Flash, Pos = at, Life = 0.8, Size = 0.6 });
            Damage(t, 4 + _rng.NextDouble() * 4, gun: true);
        }
        else
        {
            var miss = t.Pos + Vec.FromBearing(_rng.NextDouble() * Math.PI * 2) * (40 + _rng.NextDouble() * 120);
            Effects.Add(new Effect { Kind = EffectKind.Splash, Pos = miss, Life = 1.5, Size = 0.6 });
        }
        // Gun flashes give the boat away, exactly.
        Alert(b.Pos, 150);
        return true;
    }

    public bool BreakOff()
    {
        if (State != GameState.Action) return false;
        if (Hunters.Any(e => Vec.Distance(e.Pos, Boat.Pos) < 6000))
        {
            Say("CAN'T BREAK OFF: THE ESCORTS ARE HUNTING US");
            return false;
        }
        EndAction("BROKE OFF THE ATTACK");
        return true;
    }

    // ----- the convoy ----------------------------------------------------------------------------

    private void MoveConvoy(double dt)
    {
        var c = Convoy;
        c.LegTime += dt;
        if (c.LegTime > c.LegSeconds)
        {
            c.LegTime = 0;
            c.Leg = (c.Leg + 1) % Convoy.Zig.Length;
        }
        bool zig = Scenario.Kind != ScenarioKind.Practice || c.Alerted;
        double off = zig ? (c.Alerted ? Convoy.ZigAlert : Convoy.Zig)[c.Leg] : 0;
        c.Course = Angles.Norm(c.BaseCourse + Angles.Deg(off));
        // The convoy goes as fast as its slowest ship still in company.
        double slowest = Merchants.Where(s => s.Alive && !s.Crippled).Select(s => s.Kind.MaxKnots).DefaultIfEmpty(c.Knots + 1).Min();
        double knots = Math.Min(c.Knots, slowest - 0.5);
        c.Center += Vec.FromBearing(c.Course) * (knots * Field.Knot * dt);
    }

    private void KeepStation(Ship s)
    {
        if (s.Crippled) { s.OrderedSpeed = 0; return; }
        var slot = Convoy.Center + s.Station.Rotated(Convoy.Course);
        var dir = Vec.FromBearing(Convoy.Course);
        var aim = slot + dir * 700;
        s.OrderedHeading = (aim - s.Pos).Bearing;
        double behind = (slot - s.Pos).Dot(dir);
        s.OrderedSpeed = Math.Clamp(Convoy.Knots + behind / 120, 0, s.Kind.MaxKnots * (s.Hits > 0 ? 0.6 : 1));
    }

    private void MoveShip(Ship s, double dt)
    {
        if (s.Sinking)
        {
            s.SinkTime += dt;
            s.Speed = Math.Max(0, s.Speed - 0.5 * dt);
            s.Pos += s.Velocity * dt;
            if (s.SinkTime > Ship.SinkSeconds) s.Gone = true;
            return;
        }
        double accel = s.Kind.Escort ? 0.8 : 0.12;
        s.Speed += Math.Clamp(s.OrderedSpeed - s.Speed, -accel * 1.5 * dt, accel * dt);
        double rate = Angles.Deg(s.Kind.TurnDegrees) * Math.Clamp(s.Speed / 6, 0.3, 1);
        s.Heading = Angles.TurnToward(s.Heading, s.OrderedHeading, rate * dt);
        s.Pos += s.Velocity * dt;
        // Torpedo damage lets the sea in: a hit ship settles until it sinks.
        if (s.Hits > 0)
        {
            s.Health -= (s.Kind.Escort ? 0.02 : 0.05) * s.Hits * dt;
            if (s.Health <= 0) StartSinking(s);
        }
    }

    // ----- the escorts ---------------------------------------------------------------------------

    private Vec StationPoint(Ship e)
    {
        var weave = new Vec(Math.Sin(GameTime / 45 + e.Id) * 350, Math.Cos(GameTime / 60 + e.Id * 2) * 200);
        return Convoy.Center + (e.Station + weave).Rotated(Convoy.Course);
    }

    private void Steer(Ship s, Vec to, double knots)
    {
        s.OrderedHeading = (to - s.Pos).Bearing;
        s.OrderedSpeed = Math.Min(knots, s.Kind.MaxKnots);
    }

    private void Hunt(Ship e, double dt)
    {
        e.RunCooldown -= dt;
        e.GunCooldown -= dt;
        e.ContactAge += dt;
        double toBoat = Vec.Distance(e.Pos, Boat.Pos);
        switch (e.State)
        {
            case EscortState.Screen:
            {
                var at = StationPoint(e);
                double gap = Vec.Distance(at, e.Pos);
                Steer(e, at + Vec.FromBearing(Convoy.Course) * 300, Convoy.Knots + Math.Clamp(gap / 120, 0, 12));
                break;
            }
            case EscortState.Search:
            {
                double d = Vec.Distance(e.Pos, e.Contact);
                if (d > 500) Steer(e, e.Contact, 22);
                else
                {
                    // Circling the last contact, slowly enough to listen.
                    e.SearchAngle += dt * 0.06;
                    Steer(e, e.Contact + Vec.FromBearing(e.SearchAngle) * 800, 11);
                }
                if (e.ContactAge > 150 + 60 * Level.EscortSkill) e.State = EscortState.Return;
                break;
            }
            case EscortState.Attack:
            {
                if (e.Opening)
                {
                    Steer(e, e.OpenTo, 22);
                    if (Vec.Distance(e.Pos, e.OpenTo) < 200 || e.RunCooldown < 0) e.Opening = false;
                    break;
                }
                double d = Vec.Distance(e.Pos, e.Contact);
                // Slow to listen while closing, then a fast run over the spot.
                Steer(e, e.Contact, d > 900 ? 15 : 24);
                if (d < 70 && e.RunCooldown <= 0)
                {
                    DropPattern(e);
                    e.RunCooldown = 35;
                    e.Opening = true;
                    e.OpenTo = e.Contact + e.Forward * 1200;
                }
                if (e.ContactAge > 70) e.State = EscortState.Search;
                break;
            }
            case EscortState.Return:
            {
                var at = StationPoint(e);
                Steer(e, at, 22);
                if (Vec.Distance(at, e.Pos) < 600) e.State = EscortState.Screen;
                break;
            }
        }

        // The gun, at a boat on the surface it can see.
        if (Boat.Surfaced && e.ContactAge < 4 && toBoat < EscortGunRange && e.GunCooldown <= 0)
        {
            e.GunCooldown = e.Kind.Class == ShipClass.Destroyer ? 3 : 5;
            if (_rng.NextDouble() < 0.35 * Level.GunSkill * (1 - toBoat / EscortGunRange) * (Night ? 0.6 : 1))
            {
                Effects.Add(new Effect { Kind = EffectKind.Flash, Pos = Boat.Pos, Life = 0.6, Size = 0.4 });
                HurtBoat(3 + _rng.NextDouble() * 4, "SHELL HIT!");
            }
            else
            {
                Effects.Add(new Effect { Kind = EffectKind.Splash, Pos = Boat.Pos + Vec.FromBearing(_rng.NextDouble() * 7) * (30 + _rng.NextDouble() * 150), Life = 1.5, Size = 0.5 });
                Play(Sfx.Splash);
            }
        }

        // Ramming a boat too shallow to pass under.
        if (Boat.Depth < 35 && e.Contains(Boat.Pos, 6) && e.RunCooldown < 30)
        {
            e.RunCooldown = 40;
            HurtBoat(35, "RAMMED!");
            Damage(e, 15, gun: true);
        }
    }

    /// <summary>A pattern of charges over where the escort thinks the boat is, set to the depth it guesses.</summary>
    private void DropPattern(Ship e)
    {
        int n = Level.Pattern;
        for (int i = 0; i < n; i++)
        {
            double along = (i - (n - 1) / 2.0) * 38;
            double across = i % 3 == 0 ? 0 : (i % 3 == 1 ? 1 : -1) * 75;
            var at = e.Pos + e.Forward * along + e.Forward.Right * across;
            double depth = Math.Clamp(e.ContactDepth + (i % 2 == 0 ? 0 : (_rng.NextDouble() - 0.5) * 70), 40, 450);
            Charges.Add(new DepthCharge { Pos = at, SetDepth = depth });
        }
        if (!Boat.Surfaced) { Say("DEPTH CHARGES!", 0xFFFF5A4A); Attention(); }
    }

    private void SinkCharges(double dt)
    {
        foreach (var c in Charges)
        {
            c.Depth += DepthCharge.SinkRate * dt;
            if (c.Depth < c.SetDepth) continue;
            c.Done = true;
            Effects.Add(new Effect { Kind = EffectKind.Charge, Pos = c.Pos, Life = 3, Size = 1 });
            double dz = (Boat.Depth - c.SetDepth) / 3;
            double d = Math.Sqrt(Math.Pow(Vec.Distance(c.Pos, Boat.Pos), 2) + dz * dz);
            Play(Sfx.Charge);
            if (d < DepthCharge.Reach)
                HurtBoat(28 * Math.Pow(1 - d / DepthCharge.Reach, 1.5), d < 25 ? "A CLOSE ONE!" : "DEPTH CHARGE DAMAGE");
        }
        Charges.RemoveAll(c => c.Done);
    }

    private void HurtBoat(double amount, string what)
    {
        if (State != GameState.Action) return;
        Boat.Hull = Math.Min(100, Boat.Hull + amount);
        if (amount > 2) { Play(Sfx.Damage); Attention(); }
        string extra = "";
        if (amount > 3 && _rng.NextDouble() < amount / 25)
        {
            var part = (Part)_rng.Next(Enum.GetValues<Part>().Length);
            if (Boat.Works(part))
            {
                Boat.Broken[part] = 60 + _rng.NextDouble() * 120;
                extra = $"  {Boat.PartName(part)} OUT";
            }
        }
        if (amount > 2) Say(what + extra, 0xFFFF5A4A);
        if (Boat.Hull >= 100) LoseBoat();
    }

    /// <summary>The convoy learns there's a submarine about: it turns away and speeds up, and escorts come looking.</summary>
    private void Alert(Vec near, double error)
    {
        var c = Convoy;
        if (!c.Alerted)
        {
            c.Alerted = true;
            c.LegTime = 0;
            double away = (c.Center - near).Bearing;
            c.BaseCourse = Angles.TurnToward(c.BaseCourse, away, Angles.Deg(50));
            c.Knots = Math.Min(c.Knots + 2, 12);
        }
        var escorts = Escorts.ToList();
        int hunting = escorts.Count(e => e.State is EscortState.Attack or EscortState.Search);
        int may = Math.Max(1, escorts.Count - 1);
        foreach (var e in escorts.Where(e => e.State is EscortState.Screen or EscortState.Return).OrderBy(e => Vec.Distance(e.Pos, near)))
        {
            if (hunting >= may) break;
            hunting++;
            e.State = EscortState.Search;
            e.Contact = near + Vec.FromBearing(_rng.NextDouble() * Math.PI * 2) * (_rng.NextDouble() * error);
            e.ContactDepth = 100 + _rng.NextDouble() * 150;
            e.ContactAge = 0;
        }
    }

    // ----- the senses: what the escorts know of the boat, and the boat of them --------------------

    private void Listen()
    {
        var b = Boat;
        double skill = Level.EscortSkill;
        foreach (var e in Escorts)
        {
            double d = Vec.Distance(e.Pos, b.Pos);
            double chance = 0;
            if (b.Surfaced)
            {
                double sight = (Night ? EscortSightNight : EscortSightDay) * Visibility;
                if (d < sight) chance = 0.5 * skill * (1 - d / sight * 0.5);
            }
            else
            {
                // A periscope and its feather of spray, near enough and in daylight.
                if (b.AtPeriscopeDepth)
                {
                    double scope = (Night ? 250 : 1000) * Visibility * (0.6 + b.Speed / 8);
                    if (d < scope) chance += 0.06 * skill;
                }
                // Sonar: louder at speed, half as far below the layer; deaf at a fast run and right on top.
                bool tooClose = e.State == EscortState.Attack && d < 250;
                double range = SonarRange * (0.3 + b.Speed / 6) * (b.Depth > Layer ? 0.5 : 1) * (e.Speed > 16 ? 0.3 : 1) * Math.Sqrt(skill);
                if (!tooClose && d < range) chance += (0.15 * (1 - d / range) + 0.02) * skill;
            }
            if (_rng.NextDouble() >= chance) continue;

            double error = 15 + d * 0.04 / skill;
            e.Contact = b.Pos + Vec.FromBearing(_rng.NextDouble() * Math.PI * 2) * (_rng.NextDouble() * error);
            e.ContactDepth = b.Surfaced ? 50 : Math.Max(40, b.Depth + Gauss() * Level.DepthGuess);
            e.ContactAge = 0;
            if (e.State != EscortState.Attack)
            {
                bool first = !Convoy.Alerted;
                e.State = d < 3500 ? EscortState.Attack : EscortState.Search;
                e.Opening = false;
                Say($"{e.Name} IS TURNING TOWARD US", 0xFFFF9A6A);
                Play(Sfx.Alarm);
                Attention();
                if (first) Alert(b.Pos, 600);
            }
        }
    }

    private double Gauss()
    {
        double u = 1 - _rng.NextDouble(), v = _rng.NextDouble();
        return Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * v);
    }

    /// <summary>How far the boat sees ships now, by the bridge or periscope, day or night (0: she can't look).</summary>
    public double SightRange
    {
        get
        {
            var b = Boat;
            if (!b.Surfaced && !(b.AtPeriscopeDepth && b.Works(Part.Periscope))) return 0;
            return (b.Surfaced ? BridgeSight : ScopeSight) * (Night ? NightSight : 1) * Visibility;
        }
    }

    private void Look(double dt)
    {
        var b = Boat;
        double sight = SightRange;
        bool start = GameTime < 1;
        foreach (var s in Convoy.Ships)
        {
            if (s.Gone) { s.SeenNow = s.HeardNow = false; continue; }
            double d = Vec.Distance(s.Pos, b.Pos);
            double see = s.Burning && sight > 0 ? Math.Max(sight, 10000 * Visibility) : sight;
            bool seen = d < see;
            bool heard = b.Works(Part.Hydrophones) && d < (b.Surfaced ? 2500 : s.Speed > 15 ? HearFastRange : HearRange);
            if (seen || heard)
            {
                s.PlotCourse = s.Heading;
                s.PlotKnots = s.Speed;
            }
            else if (s.Known && s.Alive)
                s.Plotted += Vec.FromBearing(s.PlotCourse) * (s.PlotKnots * Field.Knot * dt);
            if (seen)
            {
                s.Plotted = s.Pos;
                s.LastSeen = GameTime;
                double k = Math.Exp(-dt / 80);
                s.CourseError *= k;
                s.SpeedError *= k;
            }
            else if (heard)
            {
                var guess = s.Pos + Vec.FromBearing(_rng.NextDouble() * Math.PI * 2) * (_rng.NextDouble() * d * 0.06);
                s.Plotted = s.Known ? Vec.Lerp(s.Plotted, guess, 0.25) : guess;
            }
            if ((seen || heard) && !s.Known)
            {
                s.Known = true;
                if (!start)
                {
                    Say($"NEW CONTACT BEARING {Angles.Compass((s.Pos - b.Pos).Bearing):000}");
                    Attention();
                }
            }
            s.SeenNow = seen;
            s.HeardNow = heard;
        }
        if (start)
        {
            // On the first look the whole convoy is plotted from the sighting report.
            foreach (var s in Convoy.Ships.Where(s => !s.Known))
            {
                s.Known = true;
                s.Plotted = s.Pos;
                s.PlotCourse = s.Heading;
                s.PlotKnots = s.Speed;
            }
        }
    }

    // ----- torpedoes and damage ------------------------------------------------------------------

    private void MoveTorpedoes(double dt)
    {
        foreach (var t in Torpedoes)
        {
            double step = Torpedo.Knots * Field.Knot * dt;
            t.Pos += Vec.FromBearing(t.Heading) * step;
            t.Run += step;
            if (t.Run > Torpedo.Range) { t.Done = true; continue; }
            var hit = Convoy.Ships.FirstOrDefault(s => s.Alive && s.Contains(t.Pos));
            if (hit is null) continue;
            t.Done = true;
            if (t.Run < Torpedo.ArmingRun)
            {
                Play(Sfx.Dud);
                Say($"{hit.Name}: HIT, BUT TOO CLOSE TO ARM");
            }
            else if (t.Dud)
            {
                Play(Sfx.Dud);
                Say($"{hit.Name}: A DUD!", 0xFFFF9A6A);
            }
            else
            {
                double dmg = 55 + 40 * (1 - Math.Abs(hit.AlongHull(t.Pos))) + (_rng.NextDouble() - 0.5) * 16;
                Effects.Add(new Effect { Kind = EffectKind.Column, Pos = t.Pos, Life = 3.5, Size = 1 });
                Effects.Add(new Effect { Kind = EffectKind.Flash, Pos = t.Pos, Life = 1.2, Size = 1.2 });
                Play(Sfx.Hit);
                hit.Hits++;
                if (hit.Kind.Class == ShipClass.Tanker || _rng.NextDouble() < 0.3) hit.Burning = true;
                Say($"HIT! {hit.Name}", 0xFFFFD84A);
                Attention();
                Damage(hit, dmg, gun: false);
            }
            Alert(t.Start, 700);
        }
        Torpedoes.RemoveAll(t => t.Done);
    }

    private void Damage(Ship s, double amount, bool gun)
    {
        if (!s.Alive) return;
        s.Health -= amount;
        if (gun && s.Hits == 0 && s.Health < s.Kind.Health * 0.5) s.Hits = 1;
        if (s.Health <= 0) StartSinking(s);
    }

    private void StartSinking(Ship s)
    {
        if (!s.Alive) return;
        s.Sinking = true;
        s.Health = 0;
        s.SinkTime = 0;
        Sunk.Add(new Sinking(s.Name, s.Kind.Name, s.Tons, ContactNumber));
        Play(Sfx.Breakup);
        Say($"SUNK: {s.Name}, {s.Kind.Name}, {s.Tons:N0} TONS", 0xFFFFD84A);
        Attention();
        if (Target == s) Target = null;
    }

    // ----- the end of the action -----------------------------------------------------------------

    /// <summary>For the tests: the action never ends on its own (an empty sea would otherwise end it at once).</summary>
    public bool Endless { get; set; }

    private void CheckEnd(double dt)
    {
        if (State != GameState.Action || Endless) return;
        bool practice = Scenario.Kind == ScenarioKind.Practice;
        var afloat = Merchants.Where(s => s.Alive).ToList();
        if (afloat.Count == 0)
        {
            _endTimer += dt;
            bool hunted = Escorts.Any(e => e.State == EscortState.Attack && Vec.Distance(e.Pos, Boat.Pos) < 2500);
            if (_endTimer > 25 && (!hunted || _endTimer > 300))
                EndAction(practice ? "THE TARGET IS SUNK" : "THE WHOLE CONVOY IS SUNK");
            return;
        }
        _endTimer = 0;
        if (afloat.All(s => Vec.Distance(s.Pos, Boat.Pos) > EscapeRange) || GameTime > ActionLimit)
            EndAction(practice ? "THE TARGET GOT AWAY" : "THE CONVOY GOT AWAY");
    }
}
