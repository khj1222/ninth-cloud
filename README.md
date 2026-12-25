# Ninth Cloud

**One button. 60 seconds. Build a skyscraper above the ninth cloud — and leave it on today's skyline.**

A walk-up booth game for an esports event, made for the *Sky's The Limit* hackathon (Category 3, Event Mini Game).
Every finished tower is saved and rebuilt in the attract screen, so over a day the booth grows its own city skyline.

![Today's skyline on the title screen](docs/skyline.png)

## How it plays
- A floor slides back and forth over your tower. **Click or Space drops it.** Whatever hangs over the edge is cut off and falls.
- A perfect drop keeps the floor whole; three perfect drops in a row grow it back a little.
- Every 6 floors you break through a cloud layer: +50 points and a gold band around your building.
  The facade changes as you climb: stone, then glass, then bronze.
- Pass the **ninth cloud** (54 floors) before the clock runs out to top out with a spire and beacon, plus a time bonus.
- Miss completely, or run out of time, and your building is finished: a crown rises, the building gets a name
  ("THE STRATOSCRAPER", "THE LEANING NEEDLE", "THE GOLDEN SPIRE", ...), and you sign it with three letters.

![Climbing through the clouds](docs/play.png)

![Topped out above the ninth cloud](docs/summit.png)

## Built for a booth
- **One button, no tutorial.** The rules fit on one line at the bottom of the title screen.
- **Fast turnover.** Up to 60 s of play, a few seconds for the result, then straight back to the skyline.
- **A shared result.** Today's top 12 towers stand side by side on the title screen, rebuilt floor by floor from the saved runs,
  labelled with their builders' initials where there is room. The newest tower is marked "JUST BUILT".
- **Nothing lost on walk-away.** The tower is saved the moment the run ends; initials only rename it.
- **Offline.** Scores and towers are a JSON file on disk. Staff quit by holding Esc for 1.5 s.
- **No third-party assets.** The buildings, textures and sounds are generated from code at runtime; the clouds and sky
  use Unity's built-in shapes. Text uses Bahnschrift, which ships with Windows 10/11 and is read from the system at runtime (nothing is bundled), falling back to Segoe UI.

## Play it (Windows 10/11, x64)
Download the build from [Releases](../../releases), unzip, run `NinthCloud.exe`.
Leaderboard file: `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Ninth Cloud\leaderboard.json`. Override it with `-board <path>`.

## Build from source
Unity **6000.6.10f1** (6.6), built-in render pipeline. Open this folder in Unity, then **Ninth Cloud → Build Windows**, or:
```
Unity -batchmode -nographics -projectPath . -executeMethod NinthCloud.EditorTools.BuildScript.BuildWindows -quit
```
The output is `Build/Win/NinthCloud.exe`. The scene is empty; the game builds itself at runtime (`Assets/Scripts/Game.cs`).

## Headless bot players (balance and soak testing)
```
NinthCloud.exe -batchmode -nographics -autoplay 40 -sigma 0.14 -speed 30 -seed 1 -board tmp.json -logFile out.log
```
`-sigma` is the bot's aiming error in world units. Each run logs one `[ROUND]` line (floors, perfects, clouds, summit,
building name, live meshes, objects, managed memory). `-every N` changes the floors per cloud layer (default 6).
Bot sweep used to choose 6 (40 runs each, seed 1): σ 0.06 topped out in 39 runs, σ 0.14 in 13, σ 0.25 in none.

Screenshots without a visible window: add `-shots <dir>`. The camera and UI render into an off-screen texture and the
title, play, result and signed screens are saved as PNG files. This needs a graphics device, so run it windowed;
`tools/hidden-desktop.ps1 -Exe <path to NinthCloud.exe> -ArgLine "..."` runs it on a separate, never-shown desktop.

## How it was made
The first version (`a0a2d07` the Skyline prototype, `3a995ee` Ninth Cloud and `a54d9c7` booth hardening, December 3)
was written with Claude Code in a terminal. From `1bf67c8` on (December 25), code changes were made by Claude Code running
as the agent in JetBrains Air inside Rider:
- `1bf67c8` Added an AudioListener; sound effects were never audible.
- `126e37f` Softer sound effects; fixed the broken Lose sweep.
- `d2f31c9` Title screen: kept labels on tall towers, fitted the help text.
- `5469a82` Rider project files.
- `71820c8` README: exact bot numbers, this section.
- `e68431a` Title screen: the day's best tower always keeps its label.
- `44cb3f2` README: corrected which commits were made in Air.
- `cda7af0` Building names: split the name most players got.

The skyline screenshot and the last README edit were added with Claude Code outside the IDE.

## License
[MIT](LICENSE)
