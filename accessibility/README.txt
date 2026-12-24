AMFR Access - NVDA accessibility mod for Another Mario Forever Remake v1.0.1
=========================================================================

This folder holds the accessibility mod. It does not change any game file.
To remove the mod, delete this folder.

How to use
----------
1. Start NVDA.
2. Run AmfrAccess.exe in this folder. A console window opens.
   It says "AMFR Access ready." when it finds the game.
3. Start Another Mario Forever Remake. The mod keeps looking for the game.
4. Keep the console window open while you play.

If the game runs as administrator, run AmfrAccess.exe as administrator too.
Windows blocks the memory read otherwise.

Hotkeys (work while the game window has focus)
-----------------------------------------------
F1   Read status: screen, level, lives, coins, time, score
F2   Scan ahead: nearest enemies, items, pipes, checkpoint, goal
F3   Automatic announcements on or off
F4   Automatic scan ahead on or off (every 2.5 seconds)
F5   Read the HUD only
F6   Read progress through the level
F7   Debug output on or off
F8   Stop speech
F9   Repeat the last announcement
F10  Exit the mod

Files
-----
AmfrAccess.exe                    The mod (self-contained, Windows 64-bit)
nvdaControllerClient.dll          NVDA controller client (LGPL 2.1)
nvdaControllerClient-license.txt  License text for the NVDA controller client

Full guide and source: see the AMFR Access project.
