# Grapple It

**The grappling hook, set free.** Valheim's hook is one of the most enjoyable ways to get around, until it falls just short of the ledge
or keeps you standing still while it reloads. This mod gives it the reach and the rhythm it deserves: shoot, fly, land running, shoot
again.

## Features

- **Twice the range.** The hook flies up to about 80 m instead of 40, and the rope is twice as long too.
- **No cooldown.** The hook is ready again as soon as the shot is over. Prefer to wait a little? Set any cooldown up to the original.
- **Ready while you sprint.** In the unmodded game sprinting cancels the reload. Here it does not, and nothing slows you down.
- **Steady pull at any frame rate.** On fast computers the game sometimes stops pulling you halfway; with the longer range that is fixed.

You use the hook exactly as before, there are no new keys. Each change can be adjusted or switched off separately. Crossbows and all
other weapons stay as they are.

## Installation

- **With a mod manager:** install it from Thunderstore.
- **By hand:** install [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/), download the mod from
  Nexus Mods or [GitHub Releases](https://github.com/bascioTOja/valheim-bascio-mods/releases) and put `GrappleIt.dll` in
  `Valheim\BepInEx\plugins\GrappleIt`.

## Settings

Change them in game with Configuration Manager (F1), or in `BepInEx\config\bascio.valheim.grappleit.cfg`. Changes made in game work
right away.

| Setting | Default | What it changes |
|---|---|---|
| `RangeMultiplier` | `2` | How many times farther the hook reaches, from 1 (as in the game) to 3 |
| `CooldownPercent` | `0` | Cooldown compared to the original: 100 = as in the game, 0 = instant |
| `ReloadWhileSprinting` | `true` | Whether the hook reloads while you sprint |

## Multiplayer

Only you need the mod. The server and other players do not, and their hooks stay as they were. It has not been tested with a second
player yet, so if anything looks wrong, [let me know](https://github.com/bascioTOja/valheim-bascio-mods/issues).

## Good to know

- Jumping or dodging still cancels a reload, and the hook does not reload while you hang on the rope, just like in the original.
- If you hold the attack button, the hook fires again as soon as it is ready. With the default instant cooldown that is right away.
- The hook cannot fly past the area the game keeps active around you. If it disappears early, raise the simulation distance in the
  graphics settings.

---

[Changelog](https://github.com/bascioTOja/valheim-bascio-mods/blob/main/grapple_it/CHANGELOG.md) |
[Technical notes](https://github.com/bascioTOja/valheim-bascio-mods/blob/main/grapple_it/DEVELOPMENT.md) |
[More mods](https://github.com/bascioTOja/valheim-bascio-mods)
