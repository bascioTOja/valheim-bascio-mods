# Zoom It

**A spyglass on a single key.** Is that a troll or just a rock? Is there copper on that hill, and what is waiting on the far shore? Hold
**Z** and see for yourself. Release it and you are back in the game, with your camera just as you left it.

It works the other way too: pull the camera far back, well beyond the game's usual limit, and take in your whole base at once.

## Features

- **Hold to zoom.** One key brings the view four times closer, quickly and smoothly.
- **Mouse wheel for more.** Zoom in up to x50, or out until your character is a dot in the landscape.
- **Steady aim.** Looking around slows down with the zoom, so the view does not jump about.
- **Stays out of the way.** The key does nothing while you type, or have the map, the inventory or a menu open.

## How to use it

| Action | Effect |
|---|---|
| Hold **Z** | Zoom in |
| **Z** + wheel up | Zoom in further |
| **Z** + wheel down | Zoom out, past the normal view and far behind your character |
| Release **Z** | Back to the normal view |

Every press starts from the same zoom, which you can set yourself.

## Installation

- **With a mod manager:** install it from Thunderstore.
- **By hand:** install [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/), download the mod from
  Nexus Mods or [GitHub Releases](https://github.com/bascioTOja/valheim-bascio-mods/releases) and put `ZoomIt.dll` in
  `Valheim\BepInEx\plugins\ZoomIt`.

**Using the mod called Zoom by FrostJack?** Remove it first. The two do not work together, and Zoom It will not start next to it.

## Settings

Change them in game with Configuration Manager (F1), or in `BepInEx\config\bascio.valheim.zoomit.cfg`. Changes made in game work right
away.

| Setting | Default | What it changes |
|---|---|---|
| `ZoomKey` | `Z` | Key or mouse button to hold |
| `DefaultPower` | `4` | Zoom at the start of every press. Below 1 the key pulls the camera back instead |
| `MaxPower` | `50` | How far you can zoom in, up to 100 |
| `MinPower` | `0.06` | How far you can zoom out. Set it to 1 to turn zooming out off |
| `ScrollStep` | `1.25` | How much one notch of the wheel changes the zoom |
| `TransitionSpeed` | `12` | How fast the view moves in and out |
| `ScaleLookSensitivity` | `true` | Slow down looking around while zoomed in |

## Multiplayer

Only you need the mod. The server and other players do not.

## Good to know

- The view stays in third person, so at high zoom your own character can cover part of the picture.
- Zoom shows only what the game has already loaded; it does not increase the view distance.
- The camera still stops at walls and terrain, so there is little room to zoom out indoors.
- Zoom does not work in a free camera, including the one in Couples Emotes.
- If another mod also uses Z, both will react to it. Change `ZoomKey` in that case.

---

[Changelog](https://github.com/bascioTOja/valheim-bascio-mods/blob/main/zoom_it/CHANGELOG.md) |
[Technical notes](https://github.com/bascioTOja/valheim-bascio-mods/blob/main/zoom_it/DEVELOPMENT.md) |
[More mods](https://github.com/bascioTOja/valheim-bascio-mods)
