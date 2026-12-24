# AMFR Access - NVDA accessibility mod for Another Mario Forever Remake

AMFR Access is an external screen-reader companion for **Another Mario Forever Remake v1.0.1** (Clickteam Fusion 2.5, build 295). It reads the game's state from memory and speaks it through NVDA. It does not change any game file, so you can remove it at any time.

## Requirements

- Windows 10 or 11 (64-bit)
- NVDA running (Windows SAPI is used as a fallback if NVDA is not running)
- Another Mario Forever Remake v1.0.1 (`Another Mario Forever Remake.exe`)

## Install and run

1. Copy the `accessibility` folder to the game folder (for example `C:\Users\jaydi\Downloads\amfr-v101\accessibility`). The ready build is in `accessibility/` (or in `dist/AmfrAccess-win-x64.zip` after a build).
2. Start NVDA.
3. Run `AmfrAccess.exe`. A console window opens and says "AMFR Access ready." when it finds the game.
4. Start Another Mario Forever Remake (or start it before the mod; the mod keeps looking for it).
5. Keep the console window open while you play. Close it or press **F10** to stop the mod.

If the game runs as administrator, run `AmfrAccess.exe` as administrator too. Otherwise Windows blocks the memory read.

## Hotkeys

The hotkeys work while the game window has focus.

| Key | Action |
| --- | --- |
| F1 | Read status: current screen, level, lives, coins, time, score |
| F2 | Scan ahead: nearest enemies, items, pipes, checkpoint and goal |
| F3 | Turn automatic announcements on or off (life lost, low time, boss fight) |
| F4 | Turn automatic scan ahead on or off (every 2.5 seconds, nearest danger) |
| F5 | Read the HUD only |
| F6 | Read progress through the level (position and percent) |
| F7 | Turn debug output on or off |
| F8 | Stop speech |
| F9 | Repeat the last announcement |
| F10 | Exit the mod |

## What is announced automatically

- Screen changes: main menu, world maps, levels ("World 1-1. 3 lives."), cutscenes, game over, credits, demo end.
- Main menu and options: the highlighted item ("Start game", "Options: Music", "Options: Back", and so on).
- World map: the selected stage ("Stage 1", "Stage 2", ...).
- Game over menu: "Continue", "Go back to lobby", "Quit".
- In a level: life lost, low time warnings (100, 50, 30, 20, 10, 5, 4, 3, 2, 1), and boss fight start.
- Optional automatic scan ahead (F4): nearest enemy or hazard in front of Mario.

## Scan ahead

F2 lists the nearest objects in front of and behind Mario, up to 6 items, within about 22 tiles. Each item is described with a direction and distance in tiles (one tile is 32 pixels), for example:

- "Goomba, 3 tiles ahead"
- "Piranha Plant, 5 tiles ahead, below"
- "Coin, 2 tiles behind, above"
- "Checkpoint, 12 tiles ahead"

Enemies, hazards, power-ups, coins, question blocks, pipes, checkpoints and the goal are recognized.

## Known limits (version 0.1)

- Built for game version 1.0.1 only. Other versions may use different memory offsets.
- The on/off state of the options switches (music, sound, effects, XScroll, framerate) is not spoken yet. The option name is spoken.
- Power-up state, checkpoints reached and boss health are not announced automatically yet. Boss fight start is announced.
- The mod was compiled and checked on Linux; it has not been run against the game with NVDA yet. If it does not attach or speaks wrong values, run with F7 debug on and share the console output.

## Build from source

Needs the .NET 8 SDK.

```bash
cd src/AmfrAccess
dotnet publish -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -p:DebugType=none -p:DebugSymbols=false -o ../../dist/win-x64
```

On Windows, run `build.ps1`. The output is `AmfrAccess.exe` plus `nvdaControllerClient.dll` (NVDA controller client, LGPL 2.1, see `nvdaControllerClient-license.txt`).

## How it works

The game is a Clickteam Fusion 2.5 runtime (version 770). AMFR Access finds the runtime application structure in the game process, reads the current frame, the active objects and the HUD counters, and maps object handles to names using a table extracted from the game executable. Speech goes through the official NVDA controller client DLL, with Windows SAPI as fallback. The memory layout follows the public CTFPV project.
