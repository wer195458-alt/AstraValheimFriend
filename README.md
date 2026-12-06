# Astra, a friend in Valheim

A game integration for **Astra** (the desktop assistant with a 3D character) in **Valheim**: she walks
beside your Viking, talks with you in the world, goes gathering when you ask her to, and stands with
you in a fight.

It runs on the Astra Unity foundation ([astra-bepinex](https://github.com/mihailinl/astra-bepinex)),
which already draws her inside the game — lit by Valheim's own sun and moon, hidden by its walls and
seen through its camera. This plugin adds what only code that knows Valheim can do.

Only you see her. Single-player and co-op worlds without anti-cheat. In co-op she is drawn on your
screen only; with anyone else in the world this plugin changes nothing there (no RPC of her own, no
ZDO, no global key), and the work in the world below is refused unless you host the world alone.

**An unofficial mod**, not made or supported by Iron Gate.

## What she does in Valheim

- **Accompanies your Viking**, never another player's, a little shorter than you
  (`MatchPlayerHeight` 0.92), on Valheim's own ground: terrain, rocks, buildings, ship decks.
- **Reads the moment**: sitting at the fire, in bed, swimming, crouching, aboard a ship, in a crypt
  or a cave, under a roof, at night, wet, cold, freezing, rested, encumbered, in a fight.
- **Keeps up with you**: she walks while you walk, appears beside you when you get 30 m away, and
  waits on the shore while you swim (in open water, right where she is).
- Is lit by Valheim's sun and moon and seen through its camera, and hidden by its walls.

## Her AI in Valheim (Astra Link)

With [Astra Link](https://github.com/mihailinl/AstraPlugins) her AI can see the game and act in it.
It is off until you switch it on for Valheim in Astra, and only what you switch on is granted: "AI may
act" for the tools, "Tell Astra what happens" for the context and the events, "She may speak on her
own" for the moments she speaks first.

Everything stays on your machine. What the game tells her is facts — names from the schemas in
`astra/`, numbers and booleans — never text from the game or from another player.

- **Talk to her**: through Astra's chat or her voice key. She answers, and `say` puts a line over her
  head, in Valheim's own speech-bubble style, where you are looking.
- **Her tools:** `say` (up to 64 characters over her head), `move` (follow, come, stay), `look_at`
  (you, or the nearest enemy), `status` (your health, stamina, food, rested, wet, cold, encumbered),
  `enemies` (how many fight you within 30 m, how far the nearest is, its stars).
- **What she hears:** the context (biome, day, night, your health, food, enemies near, weather,
  whether you are alone), and the events `session_started`, `session_ended`, `player_hurt` (a hit of
  15% of your health or more), `player_died`, `player_revived`, `goal_reached` (a boss fell),
  `work_ended`.
- **Her work** — only when you ask, only in a turn you started, only in a world you host alone:
  - Her tools are **yours**: the best axe (or pickaxe) in your own bag, and only what that tool can
    take. With a flint axe she leaves birch and oak standing; with a bronze one she takes them. No
    axe at all: she answers `no_tool`.
  - `gather` a resource — `wood` (trees and logs), `stone` (rocks), `berries` (berries and
    mushrooms): she finds the nearest one within 80 m that her own tools can work, walks there, works
    it at the pace you would, and what falls into her hands goes into **your** bag; then she moves on
    to the next one. She gives up when nothing is left in reach, when you walk more than 45 m off, or
    when you say `stop_work`.
  - `fight` — `target`: she goes for the creature that is fighting you (or the nearest one within
    30 m) and hits it with her own weapon; `guard`: she stays by you and hits whatever comes close.
    She hits like a novice, about once a second, using Valheim's own damage types; nothing in the
    game can hit her back.
  - `stop_work` ends any of it at once and brings her back.

Her work stops by itself when the switch goes off, Astra's session ends, the connection drops, you
die, or someone else joins the world.

## Install with Astra

Paste this repository's address into Astra's **Games** tab:

```
https://github.com/wer195458-alt/AstraValheimFriend
```

Astra fetches the latest release's `astra-gi.zip`, installs it into a profile of its own, and starts
Valheim with it when you press Play.

One integration per game: install this one *instead of* another Valheim integration (Astra's
foundation takes the last integration that registers).

## Parameters it sends

Her animation set reads these raw facts (pack authors: this is what you can react to):

| parameter | type | meaning |
|---|---|---|
| `speed`, `airborne` | float, bool | measured by the Astra foundation in every game |
| `sitting` | bool | you sit (a chair, a bench, the sit emote) |
| `sleeping` | bool | you are in bed or asleep |
| `swimming` | bool | you are swimming |
| `crouching` | bool | you are crouching |
| `on_ship` | bool | you are aboard a ship |
| `in_dungeon` | bool | you are inside (a crypt, a cave, a dungeon) |
| `sheltered` | bool | you are under a roof, by the game's own measure |
| `player_dead` | bool | you are dead (until you respawn) |
| `night` | bool | it is night |
| `resting` | bool | you have Valheim's Rested effect |
| `threat` | bool | an enemy has targeted you |
| `encumbered` | bool | you carry too much |
| `on_job` | bool | she is doing work you asked for: gathering, fighting, guarding |
| `fighting` | bool | she is in a fight with a creature now |
| `carrying` | bool | reservised for a loaded walk (always false for now) |
| `unarmed` | bool | she fights bare-handed (always false for now) |
| `weather` | float | 0 dry, 1 wet, 2 cold, 3 freezing |

Moment cues: `player_died` when you die, and while she works `chop`, `mine`, `pick_up` and `strike`.

## Build

```bash
bash tools/fetch.sh       # once: the pinned Astra SDK into nuget-local/, the foundation into foundation/
dotnet build -c Release   # → bin/Release/netstandard2.1/AstraValheimFriend.dll and astra-item.json
bash tools/make-astra-gi.sh   # → astra-gi.zip, what a release carries
```

On Windows (PowerShell, no bash): `powershell -File tools/fetch.ps1`, `dotnet build -c Release`,
`python tools/make-astra-gi.py`.

`GameDir` stays empty: the game's own types are reached by name (`Game.cs`), so this builds from
public packages alone, in CI too. Commit `packages.lock.json`: CI restores exactly those packages.

## Check the game's names

`members.tsv` lists every type, field, property and parameterless method this plugin reads from
Valheim. After every Valheim update:

```
dotnet run --project <astra-bepinex>/tools/check-game-members -- check "<Valheim>/valheim_Data/Managed" members.tsv
```

It reads metadata only; nothing of the game is run, loaded or copied. The members it cannot check
(the ones with parameters) are listed at the top of the file and are checked by the plugin itself:
in a running game it logs once, after 20 seconds, either `every Valheim name this build reads was
found` or the list of what it lacks.

## Check the Link declaration

```
python tools/check-link.py <AstraPlugins>      # the spec's own schemas: manifest, tool params and
                                               # results, events, the context, the skill
```

## Release

1. Bump the version in three places: `<Version>` in `AstraValheimFriend.csproj`,
   `[integration].version` in `astra-gi.toml`, `version` in `astra-item.toml`.
2. Commit, then tag and push: `git tag v0.1.0 && git push origin v0.1.0`.
   `.github/workflows/release.yml` builds `astra-gi.zip`, attests it and attaches it to the release.

A tag is final. The attestation is GitHub's signed statement that this repository's `release.yml`
built this exact zip: do not rename or move the workflow, and keep its attestation step and its
permissions.

## Rules of the road

- Send raw facts, never animation names for movement: her animation set decides what a fact looks
  like.
- Never touch rendering, the socket or the frame ring: the foundation owns them.
- Never put the game's files, or code decompiled from it, in this repository or its zip.
- Single-player and co-op games without anti-cheat only.
