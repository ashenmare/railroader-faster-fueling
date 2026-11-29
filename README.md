# Faster Fueling

**Nexus Mods** https://www.nexusmods.com/railroader/mods/2152

This is the source of Faster Fueling 0.2.4. The ready-made zip is on the Nexus page.

Set how fast coal, water and diesel refuel, each on its own. The coaling towers, water towers and columns, and diesel
stands fill a car at a fixed amount a second. This mod multiplies that amount, from 0.5x to 10x, 1x being the base game.
It can also make the coal conveyor's bin bigger.

## Settings

Preferences > Mods > Faster Fueling has three sliders, 0.5x to 10x in steps of 0.5:
- Coal fill speed
- Water fill speed
- Diesel fill speed
All start at 1x, which is exactly the base game. A change applies on the loader's next second, even in the middle of a
fill.

Coal conveyor bin is a fourth slider, 2 to 50 tons, in steps of 1. It starts at 2 tons, the base game.

## Coal conveyor bin

McClain Engine Service, Nantahala Coal Loader and East Whittier Engine Service fuel engines from a coal conveyor, which
draws from a small bin. The game unloads a hopper into that bin only as far as the bin has room, 2 tons, so a 55 ton
hopper empties 2 tons at a time as engines take coal. This setting makes the bin bigger, so more of the hopper goes in at
once. The coaling towers (Alarka, Andrews, Bryson, Dillsboro) already hold 150 tons and are not touched.
- It does not change how fast an engine is filled (the coal fill speed does), only how much coal waits in the bin.
- The setting never makes a bin smaller than the map made it. A bin set to 2 tons is exactly the base game.
- It finds the conveyors from the map's own coal conveyor objects, not by name, so a map mod's conveyor built the same way
  is included too. A tower is never changed, even where it shares a coal supply with a conveyor.
- A change applies at once, and the industry's next service uses it. Lowering it leaves the coal already in the bin, and
  the bin takes no more until engines have drawn it under the new size.
- Only the host's bin matters. Other players' panels may still show the old size.
- Removing the mod, or switching it off, puts the bins back to the map's size at once. The coal already in a bin stays in your save, and a bin over its size takes no more until engines draw it down.

## How it works

Each spout fills the car under it at the game's own rate, one car at a time, a step every second. This mod multiplies that
rate, so at 3x the same fill takes a third of the time. The three fuels are
independent, and a loader for anything else keeps its own speed.

## What stays the same

- The spout's own delays when it is lowered: a few seconds before it starts, however fast it fills.
- One car at a time under a spout, and a car that moves or isn't a car of yours isn't filled.
- When a fill ends: a car is full at 99.9 percent of its capacity, as in the base game, and a fill never goes past what
  the car holds. At a slow speed the last bit under that line is left out (an SD-7 at 0.5x ends at 2,398.5 of 2,400 gal).
- What a fill takes from an Engine Service pile: the same amount per car, only faster. A pile drains faster per second.
- Other mods' own transfers: Tender Love's and Auxiliary Fuel Cars' moves between cars have their own speeds and are not
  changed. Filling their cars at a spout is the spout's, and is changed.

## Multiplayer

The game runs the refuel loaders and the industries only on the host, so the host needs the mod and the host's settings
are the ones used. Other players don't need it. Not tried in a multiplayer game.

## Good to know

- This mod saves nothing of its own in your game (the coal in a bin is the game's, as always). Removing it leaves the save as it is, and spouts fill at the base game's speed
  again. Its settings are in its own mod folder.
- If the game changes the loaders' code in an update, the mod patches nothing, says so once in the game's log, and the
  game fills at its own speed.
- Conductor's Refuel stop waits for the fill to end, not for a set time, so it should work at any speed here. Not tested.

## Install

Unzip so the FasterFueling folder sits in Documents\Railroader\Mods, start the game, and turn the mod on in the mod list.
Turn on Allow DLL Mods in Preferences > Features (Experimental section).

## Player.log
The mod writes one line to Player.log when it loads (the three speeds and the coal conveyor bin), a line when you save its
settings, a line the first time it writes its settings file with the defaults, and a warning if something fails. Nothing else.
The game may load the mod list twice at start, so the load line can show twice.

## Debug log
Turn on "Debug log (for bug reports)" in Preferences > Mods > Faster Fueling, load your game, and send the newest
ashenmare-debug file from Documents/Railroader/Logs. It lists each fill a spout starts, with the game's own rate, your
speed and the rate used, and each conveyor bin with its size before and after. The switch is shared with our other mods,
and this row always shows it as it is now, wherever you turned it on. Off by default.

## Changes
0.2.4:
Added: the debug log shows each fill (the game's rate, your speed, the rate used) and each coal conveyor bin's size before and after.
Fixed: the Debug log row always shows the switch as it is now, so saving another setting can never turn the debug log off by mistake.
0.2.3:
Fixed: a crash can no longer leave a broken debug switch file.
Changed: updated the mod feed code.
0.2.2:
Fixed: the Debug log switch saved your settings file in two steps. It now swaps the file in one.
Changed: updated settings menu.
0.2.1:
Fixed: an extra line in Player.log at each world load.
Added: a Debug log switch for bug reports in Preferences > Mods, off by default.
0.2.0:
Added: Coal conveyor bin setting, 2 to 50 tons (2 is the base game).
Changed: updated settings menu (searchable).
0.1.0: First release.
Added: Coal, water and diesel fill speed sliders, 0.5x to 10x, in Preferences > Mods.
Added: a read-only feed for other mods (FEEDS.md), on the shared feed list.

## Building

Needs the .NET SDK (8 or newer) and a Railroader install for the game's dlls. Point the build at the game's
Managed folder (`Railroader_Data/Managed`) with a property or an environment variable.

```
dotnet build FasterFueling.csproj -c Release -p:ManagedPath="<game folder>/Railroader_Data/Managed"
```

or set `RAILROADER_MANAGED` to that folder once and run `dotnet build FasterFueling.csproj -c Release`. The build stops with a
message if the folder is missing. NuGet brings in Harmony and the .NET Framework reference assemblies.

The output is `bin/Release/FasterFueling.dll` and `bin/Release/0Harmony.dll`. To try it, put both beside `Info.json`
in a folder named `FasterFueling` under `Documents/Railroader/Mods`, and turn on Allow DLL Mods in Preferences.

## License

MIT, see LICENSE.
The release zip includes Harmony (MIT), see THIRD-PARTY-NOTICES.txt.

Making a Railroader mod? Use our settings menu in yours: https://github.com/ashenmare/railroader-mod-settings
Made with AI assistance (Claude), every release reviewed and audited in game by a human.
