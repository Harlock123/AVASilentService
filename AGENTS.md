# AGENTS.md

Notes for anyone, human or AI agent, changing this code. `README.md` covers playing the game, its controls and what
the tests check; this file covers how the code is put together and the rules that keep it working.

## What this is

A submarine game in C# on .NET 10 and Avalonia 12, in the style of the 1985 Silent Service:
- a submarine against convoys and their escorts;
- the bridge, periscope and sonar views, and a chart;
- torpedoes with a TDC, a deck gun, and depth charges to get away from;
- four missions (target practice, a day convoy, a night convoy, a war patrol of up to six convoys) and three levels.

One self-contained executable per platform (Windows, macOS and Linux, x64 and ARM). Everything is drawn in code
(`Views/`), and the sounds are synthesised by `tools/make_sounds.py`.

## Commands

```bash
dotnet build AVASilentService.slnx           # the SDK version is in global.json (10.0.400 or later)
dotnet test AVASilentService.slnx            # every test runs headless: no window opens
dotnet run --project src/AVASilentService    # play it; --no-audio for silence
SUB_SHOTS=$PWD/Images dotnet test tests/AVASilentService.Tests --filter ScreenshotTests   # refresh the README's pictures
SUB_BALANCE=1 SUB_LEVEL=1 dotnet test tests/AVASilentService.Tests --filter BalanceProbe --logger "console;verbosity=detailed"
python3 tools/make_sounds.py                 # rebuild src/AVASilentService/Sounds (standard-library Python only)
```

`Directory.Build.props` sets `TreatWarningsAsErrors`, nullable reference types and implicit usings for every project:
a warning fails the build, so keep it at zero (the xUnit analyzers count too).

## Layout

- `src/AVASilentService/Engine/`: the game, with no Avalonia drawing in it. Units:
  - yards on the sea, with +Y north and bearings 0 north, clockwise;
  - feet for depth;
  - knots for speed (`Field.Knot` turns them into yards a second);
  - seconds for time.
  - `GameEngine.cs`:
    - the states (title, briefing, action, lost, report, patrol, summary, records) and `Scenario` and `Level`;
    - the title's choices; setting up a convoy (`SetUpContact`);
    - the patrol between convoys (`NextContact`, `EndPatrol`);
    - time compression; the test helpers.
  - `GameEngine.Action.cs`, the action itself, in this order each step:
    - the boat (`MoveBoat`), the convoy's zig-zag (`MoveConvoy`) and station keeping;
    - the escorts' hunt (`Hunt`: screen, search, attack, return; `DropPattern`);
    - torpedoes and depth charges;
    - every half second, the senses: what the escorts hear and see of the boat (`Listen`), and what the boat sees and
      hears of the ships (`Look`, which plots them and dead-reckons those out of contact);
    - the end of the action.
    The captain's orders (`Steer`, `SetDepth`, `FireTorpedo`, `TorpedoHeading` (the TDC), `FireGun`, `BreakOff`…) are
    here too.
  - `Boat.cs`: the submarine (speeds, depths, battery, hull, broken parts, tubes and reloads), `Torpedo`,
    `DepthCharge` and `Effect`.
  - `Ships.cs`: `ShipKind` (tonnage, size, speed, health and the silhouette's blocks), `Ship` (including what the boat
    knows of it and an escort's hunt), `Convoy`, and the invented `ShipNames`.
  - `AttractPilot.cs` is the computer captain. It gets ahead of the target to a firing spot off its track, attacks
    at periscope depth (or on the surface when unseen), fires a spread, then evades deep. It gives the same orders a
    player does.
  - `RecordTable.cs` (the ten best patrols by tonnage), `InitialsEntry.cs`, `SoundManager.cs`, `InputHandler.cs` and
    `ControllerManager.cs` (SDL2).
- `src/AVASilentService/Models/Geometry.cs`: `Vec`, `Field` (the step and the knot), `Angles` (including
  `Intercept`, which the TDC and the computer captain both use).
- `src/AVASilentService/Views/`:
  - `GameCanvas` fits the fixed 1024×768 screen to the window, runs the 60 Hz timer and turns input into orders.
  - `GameCanvas.Scope.cs` draws the bridge, periscope and sonar. Ships are projected side-on from their true angle and
    range (heights drawn twice true so they read).
  - `GameCanvas.Chart.cs` draws the plot (also used, recentred, by the briefing).
  - `GameCanvas.Draw.cs` draws the panel: gauges, tubes, the target box, the log and the buttons.
  - `GameCanvas.Screens.cs` draws the title, briefing, reports, the patrol, the summary, the records and initials.
- `tests/AVASilentService.Tests/`: xUnit v3 with `Avalonia.Headless.XUnit`, gameplay and screenshot tests, and
  `BalanceProbe` (does nothing unless `SUB_BALANCE=1`).

## Rules that keep it working

- **Fixed steps.** `GameEngine.Step` is 1/60 s of game time. Time compression runs more steps, never longer ones, so
  a seed always plays the same patrol whatever the frame rate. Random numbers come from the engine's seeded `_rng`,
  never `Random.Shared`. (The views use their own fixed seeds for stars.)
- **The boat sees only what it has sensed.** The views, the panel and the TDC use `Ship.Plotted`, `SeenNow` and
  `HeardNow`, not `Ship.Pos`. The computer captain plays by the same rule, except that it reads the escorts' states
  (a player hears their pinging).
- **One TDC.** `TorpedoHeading` is the only firing solution. The scope's red mark draws it, and `FireTorpedo` uses it.
- **Balance with the probe.** After changing detection, depth charges, torpedoes or the convoy, run the balance probe
  at each level. The gameplay tests need the computer captain to sink the practice target at every level, and to
  sink at least three ships in four convoy actions at Officer without losing the boat.
- **The sea is invented.** Ship names, navies and places are made up. Keep them that way.
- **SDL under one lock.** `ControllerManager` starts, polls and stops SDL only inside `lock (Sdl)`. The tests create
  many handlers in parallel, and unlocked SDL calls corrupt its heap.
- **Audio.** OpenAL Soft through Silk.NET. `Directory.Build.targets` swaps in the official Windows `soft_oal.dll` from
  `Audio/native/`, which needs no Visual C++ runtime. Every `Sfx` needs a `Sounds/<name>.wav` (a test checks).
- **Tests never touch the player's files.** Records live in the app-data folder (`AVASilentService`); tests load the
  table from a fresh folder under the system temp path, and use a silent `SoundManager`.
- **Line endings.** Keep each file's existing line endings (`Engine/ControllerManager.cs` is CRLF).

## Making a change

- Add or update tests with every gameplay change. `dotnet test` must pass, with no warnings.
- If the change shows on screen, refresh the screenshots with the command above, and look at them.
- Update `README.md` (features, controls, how to fight, the test list) to match.
- New sounds go into `tools/make_sounds.py`, not as hand-edited WAV files.

## CI and releases

`.github/workflows/build.yml` builds and tests every push. It then publishes self-contained single-file builds for
win-x64/x86/arm64, linux-x64/arm64/arm and osx-x64/arm64. Every run keeps the builds as workflow artifacts. Only pushes
to `main` replace the assets of the `latest` pre-release, and a `v*` tag makes a proper release. After a release it
asks the portfolio site (Harlock123.github.io) to rebuild, if the `SITE_REFRESH_TOKEN` secret is set.
