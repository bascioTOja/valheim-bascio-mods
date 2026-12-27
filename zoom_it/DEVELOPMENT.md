# Zoom It - development notes

What the mod does for players is in the [README](README.md). Building in general: [DEVELOPMENT.md](../DEVELOPMENT.md).

Plugin id `bascio.valheim.zoomit`. Once the mod is loaded, `BepInEx\LogOutput.log` contains `Zoom It <version> loaded, zoom key Z`.
It is marked as incompatible with `FrostJack.Zoom`, which changes the field of view in the same place.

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

## How it works (checked against Valheim 1.0.32)

| Patch | Target | What it does |
|---|---|---|
| prefix + postfix | `GameCamera.UpdateCamera` | Narrows the field of view of the main and sky camera after the game has set it, and puts the original back before the next update. `GameCamera.m_fov` is never changed. |
| prefix + finalizer | `GameCamera.GetCameraPosition` | Swaps in the zoom's camera distance for this calculation only; `GameCamera.m_distance` keeps the player's value. |
| postfix | `ZInput.GetMouseScrollWheel` | Returns 0 to everyone else while zooming. The game and most mods read the wheel here. |
| prefix | `Player.SetMouseLook` | Divides the look movement by the current magnification. |

Whether zooming is allowed is decided by the game's own `Player.TakeInput`, plus checks for the wheel menus, the build menu and window focus.

## Details

- The transition covers 95% of the way in 3 / `TransitionSpeed` seconds (12 = 0.25 s).
- x0.5 is twice the game's largest camera distance, x0.06 (the default limit) about 17 times.
- Mods that read the wheel directly from Unity instead of through the game (`ZInput`) still react to it while zooming.
- Besides the menus, dying, teleporting or switching to another window also ends the zoom; the key has to be pressed again.
- Valheim itself does not use Z by default. Some mods do, e.g. MyDirtyHoe (`Step Back Key`).
