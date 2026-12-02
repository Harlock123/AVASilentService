using AVASilentService.Engine;
using AVASilentService.Models;

namespace AVASilentService.Tests;

public sealed class GameplayTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sub-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    /// <summary>A mission started and past its briefing.</summary>
    private GameEngine Action(int scenario = 1, int level = 1, int seed = 7)
    {
        var g = new GameEngine(seed, RecordTable.Load(_dir)) { Silent = true };
        g.SetChoices(scenario, level);
        g.StartPatrol();
        Assert.Equal(GameState.Briefing, g.State);
        g.SkipBriefing();
        Assert.Equal(GameState.Action, g.State);
        return g;
    }

    /// <summary>An empty sea, for placing ships by hand.</summary>
    private GameEngine EmptySea(int level = 1, int scenario = 1, int seed = 7)
    {
        var g = Action(scenario, level, seed);
        g.ClearSea();
        g.Endless = true;
        return g;
    }

    private static void Dive(GameEngine g, double feet)
    {
        g.SetDepth(feet);
        g.Run(Math.Abs(feet - g.Boat.Depth) / Math.Min(Boat.DiveRate, Boat.RiseRate) + 2);
        Assert.Equal(feet, g.Boat.Depth, 0.5);
    }

    // ----- the title and the missions -------------------------------------------------------------

    [Fact]
    public void The_title_changes_mission_and_level_and_sails()
    {
        var g = new GameEngine(1, RecordTable.Load(_dir)) { Silent = true };
        Assert.Equal(GameState.Title, g.State);
        g.MenuChange(1);
        Assert.Equal(2, g.ScenarioIndex);
        g.MenuMove(1);
        g.MenuChange(-1);
        Assert.Equal(0, g.LevelIndex);
        g.MenuMove(1);
        g.MenuChange(1);
        Assert.Equal(GameState.Briefing, g.State);
        g.Idle((int)(GameEngine.BriefingSeconds * 60) + 2);
        Assert.Equal(GameState.Action, g.State);
    }

    [Fact]
    public void Each_mission_sets_up_its_own_sea()
    {
        for (int seed = 1; seed <= 5; seed++)
        {
            var practice = Action(0, seed: seed);
            Assert.Single(practice.Merchants);
            Assert.Empty(practice.Escorts);
            var convoy = Action(1, seed: seed);
            Assert.InRange(convoy.Merchants.Count(), 4, 6);
            Assert.InRange(convoy.Escorts.Count(), 2, 3);
            Assert.False(convoy.Night);
            var night = Action(2, seed: seed);
            Assert.True(night.Night);
            var patrol = Action(3, seed: seed);
            Assert.InRange(patrol.Escorts.Count(), 1, 4);
            Assert.Equal(1, patrol.ContactNumber);
        }
    }

    [Fact]
    public void The_convoy_starts_out_of_torpedo_range_and_is_plotted()
    {
        var g = Action();
        foreach (var s in g.Ships)
        {
            Assert.True(Vec.Distance(s.Pos, g.Boat.Pos) > Torpedo.Range + 2000);
            Assert.True(s.Known);
        }
        Assert.True(g.Boat.Surfaced);
    }

    // ----- the boat ------------------------------------------------------------------------------

    [Fact]
    public void Her_speed_follows_the_telegraph_on_the_surface_and_below()
    {
        var g = EmptySea();
        g.SetTelegraph(Telegraph.Flank);
        g.Run(120);
        Assert.Equal(Boat.SurfaceKnots[^1], g.Boat.Speed, 0.1);
        Dive(g, 100);
        g.Run(60);
        Assert.Equal(Boat.SubmergedKnots[^1], g.Boat.Speed, 0.1);
        g.SetTelegraph(Telegraph.OneThird);
        g.Run(60);
        Assert.Equal(Boat.SubmergedKnots[1], g.Boat.Speed, 0.1);
    }

    [Fact]
    public void The_helm_turns_her_onto_the_ordered_course()
    {
        var g = EmptySea();
        g.SetCourse(Angles.Deg(90));
        g.Run(5);
        Assert.InRange(Angles.Compass(g.Boat.Heading), 5, 85);
        g.Run(60);
        Assert.Equal(90, Angles.Compass(g.Boat.Heading));
        var at = g.Boat.Pos;
        g.Run(60);
        Assert.True(g.Boat.Pos.X - at.X > 200);
    }

    [Fact]
    public void Diving_takes_time_and_changes_what_she_sees_with()
    {
        var g = EmptySea();
        Assert.Equal("BRIDGE", g.ScopeMode);
        g.SetDepth(Boat.PeriscopeDepth);
        g.Run(10);
        Assert.InRange(g.Boat.Depth, 20, 40);
        g.Run(15);
        Assert.Equal("PERISCOPE", g.ScopeMode);
        g.ChangeDepth(1);
        Assert.Equal(100, g.Boat.OrderedDepth);
        g.Run(20);
        Assert.Equal("SONAR", g.ScopeMode);
        g.SetDepth(0);
        g.Run(60);
        Assert.True(g.Boat.Surfaced);
    }

    [Fact]
    public void The_battery_drains_below_and_charges_on_the_surface()
    {
        var g = EmptySea();
        Dive(g, 100);
        g.SetTelegraph(Telegraph.Flank);
        double before = g.Boat.Battery;
        g.Run(600);
        double fast = before - g.Boat.Battery;
        Assert.True(fast > 20);
        g.SetTelegraph(Telegraph.OneThird);
        before = g.Boat.Battery;
        g.Run(600);
        Assert.True(before - g.Boat.Battery < fast / 3);
        Dive(g, 0);
        g.SetTelegraph(Telegraph.TwoThirds);
        before = g.Boat.Battery;
        g.Run(300);
        Assert.True(g.Boat.Battery > before + 15);
    }

    [Fact]
    public void A_flat_battery_stops_her_below()
    {
        var g = EmptySea();
        Dive(g, 100);
        g.Boat.Battery = 0.01;
        g.SetTelegraph(Telegraph.Full);
        g.Run(60);
        Assert.Equal(0, g.Boat.Speed, 0.01);
        Assert.Contains("BATTERY", g.Message);
    }

    [Fact]
    public void Below_test_depth_the_hull_gives()
    {
        var g = EmptySea();
        Dive(g, 300);
        g.Run(30);
        Assert.Equal(0, g.Boat.Hull);
        g.SetDepth(400);
        g.Run(60);
        Assert.True(g.Boat.Hull > 10);
    }

    // ----- torpedoes -----------------------------------------------------------------------------

    [Fact]
    public void A_torpedo_runs_at_46_knots_and_sinks_at_the_end_of_its_run()
    {
        var g = EmptySea();
        g.ScopeBearing = 0;
        Assert.True(g.FireTorpedo());
        var t = Assert.Single(g.Torpedoes);
        g.Run(60);
        Assert.Equal(Torpedo.Knots * Field.Knot * 60, t.Run, 1);
        g.Run(Torpedo.Range / (Torpedo.Knots * Field.Knot) - 60 + 1);
        Assert.Empty(g.Torpedoes);
    }

    [Fact]
    public void The_cadets_TDC_hits_a_crossing_target()
    {
        var g = EmptySea(level: 0);
        var ship = g.PlaceShip(ShipKind.Freighter, g.Boat.Pos + new Vec(-600, 1500), Angles.Deg(90), 9);
        g.Run(1);
        g.SelectTarget(ship);
        Assert.True(g.FireTorpedo());
        g.Run(80);
        Assert.Equal(1, ship.Hits);
    }

    [Fact]
    public void Without_the_TDC_a_torpedo_runs_down_the_scope()
    {
        var g = EmptySea(level: 2);
        var ship = g.PlaceShip(ShipKind.Freighter, g.Boat.Pos + new Vec(-600, 1500), Angles.Deg(90), 9);
        g.Run(1);
        g.SelectTarget(ship);
        double scope = g.ScopeBearing;
        Assert.True(g.FireTorpedo());
        Assert.Equal(scope, g.Torpedoes[0].Heading, 1e-9);
        // Aimed at where the ship is, it passes astern of it.
        g.Run(80);
        Assert.Equal(0, ship.Hits);
    }

    [Fact]
    public void A_torpedo_must_run_before_it_arms()
    {
        var g = EmptySea(level: 0);
        var ship = g.PlaceShip(ShipKind.Freighter, g.Boat.Pos + new Vec(0, 150), Angles.Deg(90), 0);
        g.Run(1);
        g.SelectTarget(ship);
        Assert.True(g.FireTorpedo());
        g.Run(15);
        Assert.Empty(g.Torpedoes);
        Assert.Equal(0, ship.Hits);
        Assert.Equal(ship.Kind.Health, ship.Health);
    }

    [Fact]
    public void Two_good_hits_sink_a_freighter_and_it_counts_once()
    {
        var g = EmptySea(level: 0);
        var ship = g.PlaceShip(ShipKind.Freighter, g.Boat.Pos + new Vec(0, 1000), Angles.Deg(90), 0);
        g.Run(1);
        g.SelectTarget(ship);
        Assert.True(g.FireTorpedo());
        g.Run(1.5);
        Assert.True(g.FireTorpedo());
        g.Run(60);
        Assert.Equal(2, ship.Hits);
        Assert.True(ship.Sinking);
        var sunk = Assert.Single(g.Sunk);
        Assert.Equal(ship.Tons, sunk.Tons);
        Assert.Equal(ship.Tons, g.Tonnage);
        g.Run(Ship.SinkSeconds + 1);
        Assert.True(ship.Gone);
        Assert.Single(g.Sunk);
    }

    [Fact]
    public void A_ship_hit_once_floods_slows_and_settles()
    {
        var g = EmptySea(level: 0);
        var ship = g.PlaceShip(ShipKind.Transport, g.Boat.Pos + new Vec(0, 1000), Angles.Deg(90), 0);
        g.Run(1);
        g.SelectTarget(ship);
        Assert.True(g.FireTorpedo());
        g.Run(45);
        Assert.Equal(1, ship.Hits);
        double after = ship.Health;
        Assert.True(after > 0);
        g.Run(60);
        Assert.True(ship.Health < after);
        g.Run(30 * 60);
        Assert.False(ship.Alive);
    }

    [Fact]
    public void Captains_get_duds_and_cadets_never_do()
    {
        int Duds(int level)
        {
            var g = EmptySea(level: level, seed: 3);
            int duds = 0;
            for (int i = 0; i < 100; i++)
            {
                Array.Clear(g.Boat.Tubes);
                g.ScopeBearing = 0;
                Assert.True(g.FireTorpedo());
                if (g.Torpedoes[^1].Dud) duds++;
            }
            return duds;
        }
        Assert.Equal(0, Duds(0));
        Assert.InRange(Duds(2), 6, 32);
    }

    [Fact]
    public void Tubes_reload_from_the_racks_until_the_racks_are_empty()
    {
        var g = EmptySea();
        g.Boat.Arm(1, 0, 0);
        g.ScopeBearing = g.Boat.Heading;
        Assert.True(g.FireTorpedo());
        Assert.Equal(Boat.ReloadSeconds, g.Boat.Tubes[0]);
        Assert.Equal(0, g.Boat.BowReloads);
        g.Run(Boat.ReloadSeconds + 1);
        Assert.Equal(0, g.Boat.Tubes[0]);
        for (int i = 0; i < Boat.BowTubes; i++) Assert.True(g.FireTorpedo());
        Assert.False(g.FireTorpedo());
        Assert.Equal(Boat.SternTubes, g.Boat.TorpedoesLeft);
        g.Run(Boat.ReloadSeconds + 1);
        Assert.Equal(0, g.Boat.LoadedBow);
    }

    [Fact]
    public void Stern_tubes_fire_astern_and_neither_fires_too_deep()
    {
        var g = EmptySea();
        g.ScopeBearing = g.Boat.Heading + Math.PI;
        Assert.True(g.FireTorpedo());
        Assert.Equal(Boat.SternTubes - 1, g.Boat.LoadedStern);
        Assert.Equal(Boat.BowTubes, g.Boat.LoadedBow);
        Dive(g, 100);
        Assert.False(g.FireTorpedo());
        Assert.Equal("TOO DEEP TO FIRE", g.Message);
    }

    [Fact]
    public void The_deck_gun_fires_only_on_the_surface_and_hurts_what_it_hits()
    {
        var g = EmptySea(level: 0);
        var ship = g.PlaceShip(ShipKind.Coaster, g.Boat.Pos + new Vec(0, 900), Angles.Deg(90), 0);
        g.Run(1);
        g.SelectTarget(ship);
        for (int i = 0; i < 20; i++)
        {
            g.FireGun();
            g.Run(2.6);
        }
        Assert.True(ship.Health < ship.Kind.Health - 20);
        Assert.Equal(40, g.Boat.Shells);
        Dive(g, 60);
        Assert.False(g.FireGun());
    }

    // ----- the escorts ---------------------------------------------------------------------------

    [Fact]
    public void An_escort_sees_a_surfaced_boat_by_day_but_not_at_night()
    {
        EscortState After(bool night)
        {
            var g = EmptySea(level: 2, seed: 4);
            g.SetNight(night);
            var e = g.PlaceShip(ShipKind.Destroyer, g.Boat.Pos + new Vec(0, 5000), 0, 12);
            e.State = EscortState.Return;
            g.Run(40);
            return e.State;
        }
        Assert.Contains(After(night: false), new[] { EscortState.Attack, EscortState.Search });
        Assert.Contains(After(night: true), new[] { EscortState.Return, EscortState.Screen });
    }

    [Fact]
    public void Deep_and_slow_under_the_layer_she_is_hard_to_hear()
    {
        EscortState After(double depth, Telegraph speed)
        {
            var g = EmptySea(level: 1, seed: 5);
            g.SetLayer(150);
            Dive(g, depth);
            g.SetTelegraph(speed);
            g.Run(30);
            var e = g.PlaceShip(ShipKind.Destroyer, g.Boat.Pos + new Vec(800, 0), 0, 11);
            e.State = EscortState.Search;
            e.Contact = g.Boat.Pos;
            g.Run(60);
            return e.State;
        }
        Assert.Equal(EscortState.Attack, After(100, Telegraph.Flank));
        Assert.Equal(EscortState.Search, After(250, Telegraph.OneThird));
    }

    [Fact]
    public void A_close_charge_hurts_and_one_far_off_or_at_the_wrong_depth_does_not()
    {
        var g = EmptySea();
        Dive(g, 150);
        g.SetTelegraph(Telegraph.AllStop);
        g.Run(30);
        g.Charges.Add(new DepthCharge { Pos = g.Boat.Pos + new Vec(200, 0), SetDepth = 150 });
        g.Charges.Add(new DepthCharge { Pos = g.Boat.Pos, SetDepth = 350 });
        g.Run(40);
        Assert.Equal(0, g.Boat.Hull);
        g.Charges.Add(new DepthCharge { Pos = g.Boat.Pos + new Vec(10, 0), SetDepth = g.Boat.Depth });
        g.Run(20);
        Assert.InRange(g.Boat.Hull, 18, 28);
    }

    [Fact]
    public void Enough_damage_loses_the_boat()
    {
        var g = EmptySea();
        Dive(g, 100);
        g.Boat.Hull = 95;
        g.Charges.Add(new DepthCharge { Pos = g.Boat.Pos, SetDepth = g.Boat.Depth });
        g.Run(20);
        Assert.Equal(GameState.Lost, g.State);
        Assert.True(g.BoatLost);
        g.Idle(7 * 60);
        Assert.Equal(GameState.Summary, g.State);
        Assert.Equal("LOST WITH ALL HANDS", g.Outcome);
    }

    [Fact]
    public void An_escort_with_a_contact_runs_over_it_and_drops_a_pattern()
    {
        var g = EmptySea(level: 1);
        Dive(g, 150);
        g.SetTelegraph(Telegraph.AllStop);
        var e = g.PlaceShip(ShipKind.Destroyer, g.Boat.Pos + new Vec(0, -700), 0, 15);
        e.State = EscortState.Attack;
        e.Contact = g.Boat.Pos;
        e.ContactDepth = 150;
        int most = 0;
        for (int i = 0; i < 60 * 120; i++)
        {
            g.Step();
            most = Math.Max(most, g.Charges.Count);
        }
        Assert.Equal(g.Level.Pattern, most);
        Assert.True(g.Boat.Hull > 0);
    }

    [Fact]
    public void An_escort_rams_a_boat_too_shallow_to_pass_under()
    {
        var g = EmptySea();
        g.SetTelegraph(Telegraph.AllStop);
        g.Run(30);
        var e = g.PlaceShip(ShipKind.Destroyer, g.Boat.Pos + new Vec(0, -200), 0, 25);
        e.State = EscortState.Attack;
        e.Contact = g.Boat.Pos;
        e.RunCooldown = 10;
        g.Run(30);
        Assert.True(g.Boat.Hull >= 35);
    }

    [Fact]
    public void Escorts_give_up_a_lost_contact_and_go_back_to_the_convoy()
    {
        var g = Action(1, level: 1, seed: 9);
        var e = g.Escorts.First();
        e.State = EscortState.Search;
        e.Contact = e.Pos + new Vec(3000, 3000);
        e.ContactAge = 0;
        g.Run(260);
        Assert.Contains(e.State, new[] { EscortState.Return, EscortState.Screen });
    }

    [Fact]
    public void Breaking_off_is_refused_while_the_escorts_hunt()
    {
        var g = Action(1, seed: 3);
        var e = g.Escorts.First();
        e.Pos = g.Boat.Pos + new Vec(0, 2000);
        e.State = EscortState.Search;
        e.Contact = g.Boat.Pos;
        Assert.False(g.BreakOff());
        Assert.Equal(GameState.Action, g.State);
        e.State = EscortState.Screen;
        e.Pos = g.Boat.Pos + new Vec(0, 9000);
        Assert.True(g.BreakOff());
        Assert.Equal(GameState.Report, g.State);
    }

    // ----- the convoy ----------------------------------------------------------------------------

    [Fact]
    public void The_convoy_zigzags_and_turns_away_faster_when_it_is_attacked()
    {
        var g = Action(1, seed: 2);
        var courses = new HashSet<int>();
        for (int i = 0; i < 20; i++)
        {
            g.Run(60);
            g.Boat.Pos = g.Convoy.Center + new Vec(0, -12000);
            courses.Add(Angles.Compass(g.Convoy.Course));
        }
        Assert.True(courses.Count >= 2);
        double knots = g.Convoy.Knots;
        var first = g.Merchants.First();
        var t = new Torpedo { Pos = first.Pos, Start = first.Pos + new Vec(1000, 0), Heading = 0, Run = 2000 };
        g.Torpedoes.Add(t);
        g.Run(1);
        Assert.True(g.Convoy.Alerted);
        Assert.True(g.Convoy.Knots > knots);
        Assert.NotEmpty(g.Hunters);
    }

    [Fact]
    public void Merchants_keep_station_in_their_columns()
    {
        var g = Action(1, seed: 6);
        g.Run(600);
        g.Boat.Pos = g.Convoy.Center + new Vec(0, -12000);
        foreach (var s in g.Merchants)
        {
            var slot = g.Convoy.Center + s.Station.Rotated(g.Convoy.Course);
            Assert.True(Vec.Distance(slot, s.Pos) < 900, $"{s.Name} is {Vec.Distance(slot, s.Pos):0} yards off station");
        }
    }

    // ----- what the boat knows -------------------------------------------------------------------

    [Fact]
    public void Targets_cycle_through_the_plotted_ships_and_the_scope_follows()
    {
        var g = Action(1, seed: 4);
        g.NextTarget();
        var first = g.Target!;
        Assert.Equal(g.Targets()[0], first);
        Assert.True(g.ScopeLocked);
        g.Run(30);
        Assert.Equal(Angles.Compass((first.Plotted - g.Boat.Pos).Bearing), Angles.Compass(g.ScopeBearing));
        g.NextTarget();
        Assert.NotEqual(first, g.Target);
        g.TrainScope(0.1);
        Assert.False(g.ScopeLocked);
    }

    [Fact]
    public void A_contact_out_of_sight_and_hearing_is_dead_reckoned()
    {
        var g = EmptySea();
        var ship = g.PlaceShip(ShipKind.Freighter, g.Boat.Pos + new Vec(0, 5000), Angles.Deg(90), 10);
        g.Run(2);
        Assert.True(ship.SeenNow);
        ship.Pos = g.Boat.Pos + new Vec(0, 40000);
        g.Run(1);
        var plotted = ship.Plotted;
        Assert.False(ship.SeenNow);
        g.Run(60);
        Assert.Equal(10 * Field.Knot * 60, ship.Plotted.X - plotted.X, 25.0);
    }

    [Fact]
    public void At_night_ships_are_seen_only_close_unless_they_burn()
    {
        var g = EmptySea();
        g.SetNight(true);
        var far = g.PlaceShip(ShipKind.Freighter, g.Boat.Pos + new Vec(0, 6000), Angles.Deg(90), 0);
        var near = g.PlaceShip(ShipKind.Freighter, g.Boat.Pos + new Vec(2000, 0), 0, 0);
        g.Run(2);
        Assert.False(far.SeenNow);
        Assert.True(near.SeenNow);
        far.Burning = true;
        g.Run(1);
        Assert.True(far.SeenNow);
    }

    // ----- the end of an action, and the patrol ---------------------------------------------------

    [Fact]
    public void Sinking_the_target_ends_the_practice()
    {
        var g = Action(0, level: 0, seed: 5);
        var t = g.Merchants.Single();
        t.Hits = 1;
        t.Health = 0.5;
        g.Run(60);
        Assert.Equal(GameState.Report, g.State);
        Assert.Equal("THE TARGET IS SUNK", g.Outcome);
        Assert.Single(g.SunkThisContact);
        g.Continue();
        Assert.Equal(GameState.Summary, g.State);
    }

    [Fact]
    public void A_convoy_that_gets_away_ends_the_action()
    {
        var g = Action(1, seed: 8);
        g.Boat.Pos = g.Convoy.Center + new Vec(0, -GameEngine.EscapeRange - 5000);
        g.Run(2);
        Assert.Equal(GameState.Report, g.State);
        Assert.Equal("THE CONVOY GOT AWAY", g.Outcome);
    }

    [Fact]
    public void A_patrol_carries_on_to_more_convoys_with_what_is_left()
    {
        var g = Action(3, seed: 2);
        g.ScopeBearing = g.Boat.Heading;
        g.FireTorpedo();
        g.Boat.Hull = 40;
        int torpedoes = g.Boat.TorpedoesLeft;
        g.Boat.Pos = g.Convoy.Center + new Vec(0, -GameEngine.EscapeRange - 5000);
        g.Run(2);
        Assert.Equal(GameState.Report, g.State);
        g.Continue();
        Assert.Equal(GameState.Patrol, g.State);
        Assert.Equal(0, g.PatrolChoice);
        g.Continue();
        Assert.Equal(GameState.Briefing, g.State);
        Assert.Equal(2, g.ContactNumber);
        Assert.Equal(25, g.Boat.Hull);
        Assert.Equal(torpedoes, g.Boat.TorpedoesLeft);
        Assert.Equal(Boat.BowTubes, g.Boat.LoadedBow);
        Assert.Equal(100, g.Boat.Battery);
    }

    [Fact]
    public void Returning_to_base_ends_the_patrol_and_a_good_one_is_recorded()
    {
        var g = Action(3, seed: 2);
        g.Sunk.Add(new Sinking("BIG ONE", "TRANSPORT", 70000, 1));
        g.Boat.Pos = g.Convoy.Center + new Vec(0, -GameEngine.EscapeRange - 5000);
        g.Run(2);
        g.Continue();
        g.PatrolMove(1);
        g.Continue();
        Assert.Equal(GameState.Summary, g.State);
        Assert.Equal("RETURNED TO BASE", g.Outcome);
        g.Continue();
        Assert.Equal(GameState.EnterInitials, g.State);
        g.Initials!.Type('L');
        g.Initials.Type('W');
        g.Initials.Type('X');
        g.Idle(2);
        Assert.Equal(GameState.HighScores, g.State);
        Assert.Equal(0, g.NewEntryIndex);
        var top = RecordTable.Load(_dir).Entries[0];
        Assert.Equal(("LWX", 70000, 3), (top.Initials, top.Tons, top.Scenario));
    }

    [Fact]
    public void The_records_keep_the_ten_best_by_tonnage()
    {
        var table = RecordTable.Load(_dir);
        Assert.Equal(RecordTable.Size, table.Entries.Count);
        Assert.True(table.Entries.Zip(table.Entries.Skip(1)).All(p => p.First.Tons >= p.Second.Tons));
        Assert.False(table.Qualifies(0));
        Assert.False(table.Qualifies(table.Entries[^1].Tons));
        Assert.Equal(-1, table.Insert("LOW", 100, 1, 1, 1, false));
        Assert.Equal(1, table.Insert("TWO", 50000, 7, 3, 2, true));
        table.Save();
        var again = RecordTable.Load(_dir);
        Assert.Equal(RecordTable.Size, again.Entries.Count);
        Assert.Equal(new RecordEntry("TWO", 50000, 7, 3, 2, true), again.Entries[1]);
        Assert.Equal("TWO", again.LastInitials);
    }

    // ----- time ----------------------------------------------------------------------------------

    [Fact]
    public void Time_runs_faster_when_compressed_and_drops_back_when_found()
    {
        var g = EmptySea(level: 2, seed: 4);
        g.SetTimeScale(8);
        double t0 = g.GameTime;
        g.Update(0.1);
        Assert.Equal(0.8, g.GameTime - t0, 0.05);
        var e = g.PlaceShip(ShipKind.Destroyer, g.Boat.Pos + new Vec(0, 3000), 0, 10);
        e.State = EscortState.Return;
        for (int i = 0; i < 60 * 30 && g.TimeScale > 1; i++) g.Step();
        Assert.Equal(1, g.TimeScale);
    }

    [Fact]
    public void Pausing_stops_the_clock()
    {
        var g = EmptySea();
        g.Pause();
        Assert.Equal(GameState.Paused, g.State);
        double t = g.GameTime;
        g.Update(0.1);
        Assert.Equal(t, g.GameTime);
        g.Resume();
        Assert.Equal(GameState.Action, g.State);
    }

    [Fact]
    public void The_demonstration_starts_after_a_while_on_the_title_and_a_key_ends_it()
    {
        var g = new GameEngine(5, RecordTable.Load(_dir)) { Silent = true };
        g.Idle((int)(GameEngine.TitleIdleSeconds * 60) + 2);
        Assert.True(g.Demo);
        g.Idle(60 * 30);
        Assert.Equal(GameState.Action, g.State);
        g.PressStart();
        Assert.Equal(GameState.Title, g.State);
        Assert.False(g.Demo);
    }

    // ----- the computer captain ------------------------------------------------------------------

    private GameEngine Play(int scenario, int level, int seed, double hours = 12)
    {
        var g = new GameEngine(seed, RecordTable.Load(_dir)) { Silent = true };
        g.SetChoices(scenario, level);
        g.StartPatrol();
        var pilot = new AttractPilot(seed);
        for (int i = 0; i < 60 * 3600 * hours && g.State is not (GameState.Summary or GameState.HighScores or GameState.EnterInitials); i++)
        {
            pilot.Act(g, Field.Step);
            g.Step();
        }
        Assert.Equal(GameState.Summary, g.State);
        return g;
    }

    [Fact]
    public void The_computer_captain_sinks_the_practice_target_at_every_level()
    {
        for (int level = 0; level < Level.All.Count; level++)
        {
            var g = Play(0, level, seed: level + 1, hours: 1);
            Assert.Single(g.Sunk);
            Assert.False(g.BoatLost);
        }
    }

    [Fact]
    public void The_computer_captain_attacks_convoys_and_comes_home()
    {
        int sunk = 0;
        for (int seed = 1; seed <= 4; seed++)
        {
            var g = Play(1, 1, seed, hours: 3);
            Assert.False(g.BoatLost);
            sunk += g.Sunk.Count;
        }
        Assert.True(sunk >= 3, $"only {sunk} ships sunk in four convoy actions");
    }

    [Fact]
    public void The_same_seed_plays_the_same_patrol()
    {
        var a = Play(3, 1, seed: 6);
        var b = Play(3, 1, seed: 6);
        Assert.Equal(a.Tonnage, b.Tonnage);
        Assert.Equal(a.ContactNumber, b.ContactNumber);
        Assert.Equal(a.Boat.Hull, b.Boat.Hull);
        Assert.True(a.ContactNumber > 1);
    }

    [Fact]
    public void Every_sound_has_a_file()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Sounds");
        foreach (var s in Enum.GetValues<Sfx>())
            Assert.True(File.Exists(Path.Combine(folder, $"{s}.wav")), $"missing Sounds/{s}.wav");
    }
}
