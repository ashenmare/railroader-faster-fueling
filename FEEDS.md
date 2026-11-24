# Faster Fueling 0.2.0: the feed

Faster Fueling publishes a read-only feed for other mods: id `faster-fueling`, schema `api` 1. It is on the shared feed
list (ModFeeds, `ModFeeds.Read("faster-fueling")`) and also as `FasterFueling.Api.Read()` for mods that scan assemblies.

Plain data only: dictionaries, strings, booleans and numbers. Numbers are always finite. Call it on the game's main
thread. It reads only and never throws; on a problem it answers `{ "api": 1, "feed": "faster-fueling", "error": "..." }`.
Within `api` 1 keys are only added; a rename, a change of type or meaning, or a removal raises it.

## Top level

| Key | Type | Meaning |
|---|---|---|
| `api` | int | the schema version, 1 |
| `feed` | string | "faster-fueling" |
| `error` | string | only on a problem (then no other keys but `api` and `feed`) |
| `active` | bool | the speeds apply now: the mod running, a save loaded, and this computer is the host (single player or the multiplayer host) |
| `coalBinApplied` | bool | the coal conveyor bin setting applies now: `active`, and the game members the bin needs were found (added in 0.2.0, still `api` 1) |
| `settings` | dictionary | the settings this computer holds (below); only the host's change anything |

## settings

The three speeds are multiples of the base game's refuel speed, 0.5 to 10, 1 being the base game. A value outside that range
in the settings file is read as the nearest end, and one that isn't a number as 1. `coalBinTons` is not a speed: short tons,
2 to 50, 2 being the base game (a value under 2 reads as 2, over 50 as 50, one that isn't a number as 2). These are the
values the mod holds, not proof that they apply: on a client, or where the bin is unavailable, a value is published and
nothing changes; `coalBinApplied` says whether the bin does.

| Key | Type | Meaning |
|---|---|---|
| `coalSpeed` | number | coal (rr/coal) fill speed |
| `waterSpeed` | number | water (rr/water) fill speed |
| `dieselSpeed` | number | diesel (rr/diesel-fuel) fill speed |
| `coalBinTons` | number | the coal conveyor bin, in short tons (2 to 50; 2 is the base game); added in 0.2.0, still `api` 1 |
