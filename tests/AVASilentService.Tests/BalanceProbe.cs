using System.Diagnostics;
using AVASilentService.Engine;
using AVASilentService.Models;

namespace AVASilentService.Tests;

/// <summary>
/// Not a test: the computer captain fights each mission on several seeds, for tuning. Run with SUB_BALANCE=1
/// (SUB_LEVEL picks the level, SUB_SPREAD its aim error in degrees, SUB_SEEDS how many patrols).
/// </summary>
public sealed class BalanceProbe(ITestOutputHelper output)
{
    [Fact]
    public void Report()
    {
        if (Environment.GetEnvironmentVariable("SUB_BALANCE") != "1") return;
        int level = int.Parse(Environment.GetEnvironmentVariable("SUB_LEVEL") ?? "1");
        int seeds = int.Parse(Environment.GetEnvironmentVariable("SUB_SEEDS") ?? "6");
        double spread = double.Parse(Environment.GetEnvironmentVariable("SUB_SPREAD") ?? "1", System.Globalization.CultureInfo.InvariantCulture);
        var dir = Path.Combine(Path.GetTempPath(), "sub-balance-" + Guid.NewGuid().ToString("N"));
        for (int sc = 0; sc < Scenario.All.Count; sc++)
        {
            int lost = 0, ships = 0, tons = 0, fired = 0;
            double hours = 0;
            var sw = Stopwatch.StartNew();
            var lines = new List<string>();
            for (int seed = 1; seed <= seeds; seed++)
            {
                var g = new GameEngine(seed, RecordTable.Load(dir)) { Silent = true };
                g.SetChoices(sc, level);
                g.StartPatrol();
                var pilot = new AttractPilot(seed) { Spread = spread };
                int startTorps = g.Boat.TorpedoesLeft;
                double gameSeconds = 0;
                for (int i = 0; i < 60 * 60 * 60 * 12 && g.State is not (GameState.Summary or GameState.HighScores or GameState.EnterInitials); i++)
                {
                    pilot.Act(g, Field.Step);
                    g.Step();
                    if (g.State == GameState.Action) gameSeconds += Field.Step;
                }
                if (g.BoatLost) lost++;
                ships += g.Sunk.Count;
                tons += g.Tonnage;
                fired += startTorps - g.Boat.TorpedoesLeft;
                hours += gameSeconds / 3600;
                lines.Add($"   seed {seed}: {g.Sunk.Count} ships {g.Tonnage:N0} t, hull {g.Boat.Hull:0}, {(g.BoatLost ? "LOST" : g.Outcome)}, convoys {g.ContactNumber}, {gameSeconds / 60:0} min, state {g.State}");
            }
            output.WriteLine($"== {Scenario.All[sc].Name}: lost {lost}/{seeds}, {ships / (double)seeds:0.0} ships {tons / seeds:N0} t a patrol, {fired / (double)seeds:0.0} torpedoes, {hours / seeds:0.0} h game  ({sw.Elapsed.TotalSeconds:0}s)");
            foreach (var l in lines) output.WriteLine(l);
        }
    }
}
