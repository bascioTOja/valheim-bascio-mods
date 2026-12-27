# Zoom It (Valheim, BepInEx)

A client-side mod: hold **Z** to zoom the view in like a spyglass (x4), turn the **mouse wheel** while holding it to zoom
further in, or out until the camera pulls far back from your character; release to return to the normal view.

- Zooming in magnifies the picture (narrower field of view) and moves the camera to its closest distance, so x4 is the same x4
  whether your camera was near or far. Your own camera distance comes back on release.
- Zooming out below x1 moves the camera away, beyond the game's normal limit. x0.5 is twice the game's largest camera distance,
  x0.06 (the default limit) about 17 times.
- Wheel changes are not remembered: every press starts at `DefaultPower` again.
- While you hold the key the wheel only controls the zoom: it does not change the camera distance or rotate a build piece.
- Looking around slows down in proportion to the zoom, so that aiming feels the same (`ScaleLookSensitivity`).
- The key does nothing while you type or have a menu, the inventory, the map, a shop or an emote/item wheel open. Opening one of these,
  dying, teleporting or switching to another window ends the zoom; press the key again to zoom.
- Nothing is sent over the network. The server and other players do not need the mod.

## Installation

1. BepInEx for Valheim is required (BepInExPack_Valheim).
2. Copy `ZoomIt.dll` (after building: `_local\dist\zoom_it\` in the repo directory) to `Valheim\BepInEx\plugins\ZoomIt\`.
3. Start the game. `BepInEx\LogOutput.log` should contain `Zoom It 1.2.1 loaded, zoom key Z`.
4. Uninstalling: delete the folder `BepInEx\plugins\ZoomIt` (and optionally `BepInEx\config\bascio.valheim.zoomit.cfg`).

**Remove the mod called Zoom (`FrostJack.Zoom`) first.** Both change the field of view in the same place, so this mod is
marked as incompatible with it: with both installed, BepInEx does not load this one and says so in the log.

## Configuration (`BepInEx\config\bascio.valheim.zoomit.cfg`)

| Option (`General`) | Default | Range | Description |
|---|---|---|---|
| `ZoomKey` | `Z` | key or mouse button | Hold this key to zoom. |
| `DefaultPower` | `4` | `MinPower`-`MaxPower` | Zoom at the start of every press; a value outside your `MinPower` and `MaxPower` is moved to the nearest of them. Below 1 the key pulls the camera back. |
| `MinPower` | `0.06` | 0.03-4 | Lowest zoom reachable with the wheel. 1 = normal view (set it to turn zooming out off), below 1 the camera moves away. |
| `MaxPower` | `50` | 1-100 | Highest magnification reachable with the wheel. |
| `ScrollStep` | `1.25` | 1.01-3 | One notch multiplies or divides the magnification by this number. |
| `TransitionSpeed` | `12` | 1-60 | Speed of zooming in, out and following the wheel. 95% of the way takes 3 / `TransitionSpeed` seconds (12 = 0.25 s). |
| `ScaleLookSensitivity` | `true` | | Slow down looking around in proportion to the magnification. |

Changes made in game (ConfigurationManager, F1) take effect immediately, `DefaultPower` from the next press.

Valheim itself does not use Z by default. Some mods do, e.g. MyDirtyHoe (`Step Back Key`): both then react to the key.

## Known limits

- The view stays in third person, so at high zoom your own character can cover part of the picture.
- Pulled back, the camera still stops at terrain and buildings, so indoors there is little room to zoom out.
- Zoom only shows what the game has loaded around your character; it does not increase the view distance.
- No zoom in the free camera (`freefly`, Couples Emotes' Left Alt camera).
- Mods that read the wheel directly from Unity instead of through the game (`ZInput`) still react to it.

## How it works (checked against Valheim 1.0.32)

| Patch | Target | What it does |
|---|---|---|
| prefix + postfix | `GameCamera.UpdateCamera` | Narrows the field of view of the main and sky camera after the game has set it, and puts the original back before the next update. `GameCamera.m_fov` is never changed. |
| prefix + finalizer | `GameCamera.GetCameraPosition` | Swaps in the zoom's camera distance for this calculation only; `GameCamera.m_distance` keeps the player's value. |
| postfix | `ZInput.GetMouseScrollWheel` | Returns 0 to everyone else while zooming. The game and most mods read the wheel here. |
| prefix | `Player.SetMouseLook` | Divides the look movement by the current magnification. |

Whether zooming is allowed is decided by the game's own `Player.TakeInput`, plus checks for the wheel menus, the build menu and window focus.

## Building

Requirements: Visual Studio / Build Tools 2019+ (MSBuild + C#), Valheim installed with BepInEx. No .NET SDK or NuGet needed.

```powershell
.\build.ps1                                  # builds ..\_local\dist\zoom_it\ZoomIt.dll and runs the offline tests
.\build.ps1 -SkipTests
.\build.ps1 -Deploy                          # + copies to BepInEx\plugins\ZoomIt
.\build.ps1 -GameDir "E:\Games\Valheim"
```

The offline tests (`tests\OfflineTests.cs`) cover the zoom maths and check that everything the mod patches and uses exists in
the installed game. They do not run the game.
