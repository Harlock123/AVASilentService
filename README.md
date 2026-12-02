# AVASilentService

[![Build](https://github.com/Harlock123/AVASilentService/actions/workflows/build.yml/badge.svg)](https://github.com/Harlock123/AVASilentService/actions/workflows/build.yml)

A submarine game in the style of the 1985 home computer classic Silent Service, built with .NET 10 and Avalonia UI.
You command a submarine against the convoys. Get ahead of them on the surface while the escorts can't see you, dive,
and close at periscope depth. Pick a target, let the **TDC** (torpedo data computer) work out the lead, and fire a
spread. Then go deep under the thermal layer and run silent while the escorts ping and drop their depth charges. Come
home with the tonnage.

## Features

- **Four missions**:
  - **Target Practice**: one merchant and no escort. Learn the boat and the torpedoes.
  - **Convoy Action**: a daylight convoy of four to six merchants with two or three escorts.
  - **Night Action**: a convoy after dark. You can't see far, but neither can they, so you can attack on the
    surface.
  - **War Patrol**: up to six convoys on one load of torpedoes. Each new convoy has more escorts. Between them, choose
    to hunt the next one or bring her home.
- **The views**:
  - The **bridge** when surfaced: naked eye, or binoculars for a closer look.
  - The **periscope** at periscope depth, with a graticule and low and high power.
  - The **sonar** dial when deeper: propellers round the compass, and red when an escort is pinging.
  - The **chart**: every contact as last seen, heard or reckoned, the torpedo tracks and your own track.
  - Click the chart to steer.
- **Ships drawn side-on**, turned to their true angle and scaled by range: freighters, tankers, transports, coasters,
  destroyers and corvettes. A hit sends up a column of water; tankers burn and light up the night; a sinking ship
  settles by the bow or the stern.
- **The boat**:
  - **Speed**: five speeds on the engine telegraph, 20 knots on the diesels, under 9 on the battery.
  - **Depth**: the surface, periscope depth, then every 50 feet down to 400. Below 300 feet, test depth, the hull
    starts to give.
  - **Battery**: it runs down fast at speed submerged and charges on the surface.
  - **Damage**: a hull damage gauge, and five parts that can be knocked out and repaired (the periscope, diesels,
    motors, tubes and hydrophones).
- **Torpedoes**:
  - Six bow tubes and four stern tubes, with reloads from the racks.
  - Torpedoes run at 46 knots out to 4,500 yards, and must run 250 yards before they arm.
  - A hit amidships does the most harm. A hit ship floods and settles, and a crippled one stops in the water.
- **The deck gun**, on the surface only: finishes cripples, but its flashes give you away.
- **The escorts hunt you**:
  - They **see** a surfaced boat by day from 8,000 yards, a periscope's feather close in.
  - Their **sonar** hears you louder the faster you go, half as far below the layer, and not at all while they are
    running fast or right on top of you.
  - When they have you, they come in slowly, listening, then run over the spot and drop a **pattern** of depth charges
    set to the depth they guess.
  - Lose them, and they search for a while, then go back to the convoy.
  - They shoot at a boat on the surface, and ram one too shallow to pass under.
- **The convoy** zig-zags, and when attacked it turns away and speeds up.
- **Three levels**:
  - **Cadet**: the TDC aims exactly, the escorts are sleepy, and there are no duds.
  - **Officer**: the TDC aims from estimates of the target's course and speed, which get better the longer you watch
    it. One torpedo in ten is a dud.
  - **Captain**: no TDC, so you lead the target by eye. The escorts are sharp and lay bigger patterns, and there are
    more duds.
- **Time compression** up to sixteen times, which drops back to normal the moment something needs you.
- **The ten best patrols** by tonnage, with initials, a demonstration in which the computer captain fights a convoy,
  sounds made from scratch, and a gamepad, keyboard or mouse.

## Screenshots

| Title screen | A briefing | Through the periscope |
|:------------:|:----------:|:---------------------:|
| ![Title screen](Images/AVASilentService-title.png) | ![A convoy briefing](Images/AVASilentService-briefing.png) | ![A freighter through the periscope](Images/AVASilentService-periscope.png) |
| The mission and the level. | Six merchants and two escorts, 11,500 yards off. | A freighter at 1,800 yards; the TDC's lead mark to the right. |

| From the bridge | At night | The chart |
|:---------------:|:--------:|:---------:|
| ![A torpedo hit from the bridge](Images/AVASilentService-bridge.png) | ![A burning transport at night](Images/AVASilentService-night.png) | ![The chart during an attack](Images/AVASilentService-chart.png) |
| A torpedo hits the practice target. | A burning transport lights up the night. | A spread running toward the convoy. |

| Depth charges | An action report | On patrol |
|:-------------:|:----------------:|:---------:|
| ![The sonar under attack](Images/AVASilentService-sonar.png) | ![An action report](Images/AVASilentService-report.png) | ![Between convoys](Images/AVASilentService-patrol.png) |
| Under the layer, an escort pinging overhead. | A whole convoy sunk. | Hunt the next convoy, or go home. |

| The patrol report | A best patrol | The best patrols |
|:-----------------:|:-------------:|:----------------:|
| ![The patrol report](Images/AVASilentService-summary.png) | ![Entering initials](Images/AVASilentService-initials.png) | ![The best patrols](Images/AVASilentService-records.png) |
| What was sunk, and a rank. | Three initials for one of the ten best. | The new entry flashes. |

The screenshots are made by the tests, which play the game in a real (headless) window; see [Tests](#tests).

## Download and run

Ready-to-run builds for Windows, macOS and Linux, on both Intel/AMD and ARM, are on the
[Releases page](https://github.com/Harlock123/AVASilentService/releases/tag/latest). **Latest build** is rebuilt on
every push to `main`. Each download is one self-contained executable: no .NET install is needed.

| Platform | Archive |
|---|---|
| Windows | `AVASilentService-win-x64.zip`, `AVASilentService-win-x86.zip`, `AVASilentService-win-arm64.zip` |
| macOS | `AVASilentService-osx-arm64.tar.gz` (Apple silicon), `AVASilentService-osx-x64.tar.gz` (Intel) |
| Linux | `AVASilentService-linux-x64.tar.gz`, `AVASilentService-linux-arm64.tar.gz`, `AVASilentService-linux-arm.tar.gz` |

```bash
tar -xzf AVASilentService-linux-x64.tar.gz     # or linux-arm64, linux-arm, osx-arm64, osx-x64
./AVASilentService
```

On Windows, unzip and run `AVASilentService.exe`. On macOS, if Gatekeeper refuses to open it, run
`xattr -d com.apple.quarantine AVASilentService` once. Run with `--no-audio` for silence.

**Sound** comes through OpenAL Soft, which is built in for every platform: nothing to install. In a virtual machine
the game detects it and uses a larger audio buffer, so the sound doesn't break up.

**Gamepads** use SDL2, which is bundled for Windows, macOS and Intel/AMD Linux. ARM Linux builds need it installed;
without it the keyboard and mouse still work:

```bash
sudo apt install libsdl2-dev            # Debian / Ubuntu / Raspberry Pi OS
sudo pacman -S --needed sdl2-compat     # Arch / Omarchy
```

## Controls

| | Keyboard | Gamepad | Mouse |
|---|---|---|---|
| Helm (hold) | Left / Right (Shift: faster) | Left stick across | Click the chart to steer there |
| Engine telegraph | Up / Down | Left stick up / down | |
| Depth | W / S (or Page Up / Down) | D-pad up / down | DIVE and UP buttons |
| Crash dive (150 feet, full speed) | C | | |
| Train the scope (hold) | A / D (Shift: faster) | D-pad left / right | |
| Low / high power | Q | | Wheel on the scope |
| Next / previous target | T / R | X | Click a ship on the scope, or TARGET |
| Fire a torpedo | Space or F | A or right trigger | FIRE |
| Deck gun | G | B | GUN |
| Chart or scope | Tab or V | Y | VIEW |
| Chart zoom | Z / X | | Wheel on the chart |
| Time compression | 1 to 5, or + / − | Bumpers | |
| Break off the attack | B | Back | |
| Pause | P or Esc | Start | |
| Sound on / off | M | | |
| Save a screenshot | Ctrl+S (to Pictures) | | |

Picking a target locks the scope on it until you train the scope by hand.

## How to fight

- **The approach.** The convoy starts 11 to 14 thousand yards off. On the surface you make 20 knots, more than twice
  the convoy's speed, but by day an escort sees you from 8,000 yards. Get ahead of the convoy and off its track, then
  dive before the escorts come over the horizon. Submerged you make under 9 knots, and that empties the battery fast.
  At 2/3 or less it lasts.
- **The attack.** The best shot is from 1,500 to 3,000 yards, with the target crossing your bow (an angle on the bow
  near 90). With the TDC, select the target and fire: the red TDC mark in the scope shows where the torpedo will run.
  Fire two or three, a second apart, to spread them along the hull. Without it, aim ahead of the target by eye: the
  torpedo runs down the scope's bearing. Bow tubes fire within 100 degrees of the bow, stern tubes within 100 of the
  stern.
- **Getting away.** After you fire, the escorts head for where the torpedo tracks came from. Go deep, below the layer
  (the briefing says how deep it is), slow to 1/3, and turn across their runs. They can't hear you while they run in
  fast. Sprint as one passes overhead, then slow again.
- **Night.** You can see only about 3,500 yards from the bridge, and the escorts only 2,200. A surface attack is
  possible, but a burning ship lights you up.
- **Ending an action.** It ends when the convoy is sunk or gets more than 15,000 yards away, or when you break off.
  You can't break off while an escort is hunting you nearby.

## Tests

```bash
dotnet test AVASilentService.slnx
```

The engine has no UI and runs in fixed 60 Hz steps, so it plays the same at any frame rate and with time compression,
and a seed always plays the same patrol. The tests check:
- The missions: what each one sets out, and that the convoy starts out of range and is plotted.
- The boat:
  - speeds on the surface and below;
  - the helm;
  - diving and surfacing, and the view that goes with each depth;
  - the battery, a flat one, and test depth.
- Torpedoes:
  - their speed and range;
  - the TDC hitting a crossing target, while without it the torpedo runs down the scope;
  - arming distance;
  - two hits sinking a freighter, counted once;
  - flooding;
  - duds at each level;
  - reloads, the stern tubes, and firing depth.
- The deck gun.
- The escorts:
  - seeing a surfaced boat by day and not by night;
  - sonar against a fast, shallow boat and a slow, deep one;
  - depth charge damage by distance and depth;
  - an attack run and its pattern;
  - ramming;
  - giving up a lost contact.
- Losing the boat, breaking off, the convoy's zig-zag, station keeping and alarm.
- Target selection, dead reckoning and night sighting.
- The end of an action, the patrol between convoys, returning home, and the records.
- Time compression, pausing, the demonstration and the sound files.

The computer captain must sink the practice target at every level, and sink ships in convoy actions without losing
the boat. The same seed must play the same patrol.

The screenshot tests draw the real screen in a headless window, and check that clicks work the title, the buttons
and the chart. To refresh the README's pictures:

```bash
SUB_SHOTS=$PWD/Images dotnet test tests/AVASilentService.Tests --filter ScreenshotTests
```

`SUB_BALANCE=1 dotnet test tests/AVASilentService.Tests --filter BalanceProbe --logger "console;verbosity=detailed"`
plays every mission on several seeds with the computer captain and prints the results. Set `SUB_LEVEL` (0 to 2),
`SUB_SEEDS`, and `SUB_SPREAD` (how far off its aim is, in degrees).

## Building

```bash
dotnet build AVASilentService.slnx
dotnet run --project src/AVASilentService
```

Needs the .NET 10 SDK. The sounds are made by `tools/make_sounds.py` (standard-library Python):
`python3 tools/make_sounds.py` rewrites `src/AVASilentService/Sounds`.

## Project structure

```
AVASilentService/
├── AVASilentService.slnx
├── src/AVASilentService/
│   ├── Engine/
│   │   ├── GameEngine.cs          # Missions, levels, the title, briefings, reports, the patrol, records
│   │   ├── GameEngine.Action.cs   # The action: the boat, the convoy, the escorts' hunt, torpedoes, charges, the gun
│   │   ├── Boat.cs                # The submarine, her tubes and damage; torpedoes, depth charges, effects
│   │   ├── Ships.cs               # Ship kinds and silhouettes, ships, the convoy, invented names
│   │   ├── AttractPilot.cs        # The computer captain (demonstration, tests and balance)
│   │   ├── RecordTable.cs, InitialsEntry.cs
│   │   ├── InputHandler.cs, ControllerManager.cs  # SDL2 gamepads
│   │   └── SoundManager.cs        # Effects and tunes through OpenAL
│   ├── Audio/                     # The OpenAL engine (from the author's AVABand)
│   ├── Models/Geometry.cs         # Yards, knots and bearings; the intercept
│   ├── Views/                     # The scope, bridge and sonar, the chart, the panel, and the screens between
│   └── Sounds/                    # The synthesised effects and tunes
├── tests/AVASilentService.Tests/  # Gameplay and screenshot tests, and the balance probe
├── tools/make_sounds.py
└── Images/                        # Screenshots
```

## About and licence

AVASilentService © 2026 Lonnie Watson, under the [MIT License](LICENSE). It is a fan-made game in the style of a home
computer classic. Its sea, ships, names, drawings, sounds and tunes are its own: no real navy, vessel or battle is
depicted. It is not affiliated with or endorsed by the owners of the original.

Bundled components keep their own licences: the VT323 font (SIL Open Font License 1.1, by Peter Hull;
`src/AVASilentService/Assets/Fonts/VT323-OFL.txt`), OpenAL Soft (LGPL-2.0-or-later; loaded as a separate library;
`src/AVASilentService/Audio/native/COPYING-openal-soft.txt`), and the MIT-licensed Avalonia, Silk.NET, NVorbis,
NLayer and SDL2-CS (with SDL2 under the zlib licence).
