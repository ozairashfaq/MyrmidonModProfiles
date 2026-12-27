# Myrmidon's Mod Profiles
Private source code. Copyright (c) 2026 Myrmidon. All rights reserved. The page text, read me and pictures for Nexus Mods are in `nexus`.

Switches Bannerlord's launcher between saved mod lists. Each profile can have its own saves.

- `ModProfiles.exe` opens the program. Its own files are in `data` beside it: profiles, state, and backups (only those from the latest switch are kept).
- `ModProfiles.exe "<copy of the game's documents folder>" "<data folder>" "<copy of the game folder>"` works on a copy, for practice and tests.
- With separate saves on, the profile in use has its saves in `Game Saves`; the others wait in `Profile Saves\<profile>` beside it. The game lists only `*.sav` directly in `Game Saves`.
- A switch backs everything up, writes a journal (`data\unfinished_switch.xml`), then renames. A switch that was cut off is put back when the program opens.
- Only one version of a mod can be in `Modules`. The others wait in `Mod Versions\<mod id>\<version>` in the game folder; a switch or a new choice swaps the folders, in the same journal. In a profile, `use="<version>"` names its choice. Steam Workshop mods can't have several versions, because Steam manages their folders.
- The order follows the launcher's own rule (`Rules` in `Mods.cs`): a mod stays below the mods it loads after. The game's official mods are always on, as in the launcher.
- Deleting a save sends it to the Recycle Bin and deletes the program's backups of it. Copies made in another profile with "Copy to" stay.
- Steam Cloud must be off for the game when saves are separate.
- Windows' Controlled folder access blocks new programs from changing Documents (seen as "could not find file"). The program checks for that before every change there, changes nothing, and shows how to allow it.
- The order of the profiles and the pins are in `data\order.xml`. Pinned profiles stay on top; drag, or Alt+Up/Alt+Down, moves a profile within its group, Ctrl+P pins it (`Sidebar.cs`).
- The tip line at the bottom left opens the page in `KofiPage` (`Program.cs`); `PatreonPage` is empty for now. The Ko-fi and Patreon shapes come from Simple Icons (CC0).
- The game and its saves are looked up at every start (`Folders.cs`). A folder set by hand in Settings (`Settings.cs`) is kept in `data\settings.xml` and never replaced by a found one. Changing folders moves nothing, and is refused while a switch is unfinished, the game runs, or other profiles' saves would stay behind.
- The window is WPF without build-time XAML: `Theme.xaml` and `Main.xaml` are read when it starts, so it also builds on Linux. `Board.cs` is the mod list, `Panes.cs` the Mods and Saves tabs.
- Build: `python3 tools/release.py <folder>` for the public download, or `dotnet build src/ModProfiles.csproj -c Release -o <folder>`. Tests: compile `Core.cs`, `Mods.cs`, `Vanilla.cs`, `StartGame.cs` and `Folders.cs` with `src\tests\Tests.cs`; they run on throw-away copies. They read a real mod list (`src/tests/mods.json` and a launcher file) that is left out of this repository because it is private.

- Changes to a list stay in memory (`Unsaved.cs`) until Save; `Rules.Moves` finds which mods moved. The program asks before it closes, switches or opens the launcher with unsaved changes.
- Saves are grouped by the campaign id the game writes in each save (`UniqueGameId`), not by the hero's name.
- Installed mods that a profile has never seen are in its list, off (`Engine.AddNew`), where the launcher would load them. They are marked "New" only while no profile knows them; "Leave off" notes them in the profile. When one is ticked before the launcher has seen it, the program adds it to the launcher's file.
- `FreshIcon.cs` asks Windows, once after each update, to read the program's icon again.
- The search box (`Search.cs`, Ctrl+F) looks through all mods of a profile, on or off, by id and name. Found mods keep their numbers and can be ticked, but not moved; a double-click shows one in the full list.
- The profile "Vanilla" is made once, when the program first finds the game (`Vanilla.cs`): the official modules, with War Sails when it is installed, all mods off, and pinned at the top. A gold star marks it, also when it is renamed. `data\vanilla_made.txt` notes it, so a deleted one stays away. New mods are not pointed out in it.
- A right-click on a profile, or on its name above the page, opens the menu with Rename (F2), Copy, Pin and Delete (`WireMenu` in `Sidebar.cs`).
- Copy makes a second profile with the same saved list, right below the first, and copies its saves only when that is ticked (`Engine.CopyProfile`).

## Pictures

The icon and pictures are drawn by `src/art/art.py` (shapes in `helmet.py` and `icons.py`; `ICON` picks the icon), from scratch, as SVG shapes. `tavern.jpg` is cut from the Ko-fi cover. To redraw them: `python3 src/art/art.py <work folder> <path to Chrome> [<Ko-fi cover.png>]`, with Pillow installed. The Ko-fi and Patreon marks come from Simple Icons and belong to those companies.
- When the launcher's list fits no profile, it was changed outside this program. It then stands above the profiles as "Custom list" (`Custom.cs`), and a profile only gets it when the player asks for that by name. What the launcher does by itself (official mods on, uninstalled mods dropped) is no change (`Engine.Fits`).
- Play starts `bin\Win64_Shipping_Client\Bannerlord.exe` with the words the launcher itself uses, `/singleplayer _MODULES_*Id*Id*_MODULES_` (`StartGame.cs`, checked against the game's own log). Skipped with the launcher: its caution about unverified and mismatched mods. Without that exe, the button opens the launcher.
