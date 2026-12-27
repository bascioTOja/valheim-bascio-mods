# Grapple It - development notes

What the mod does for players is in the [README](README.md). Building in general: [DEVELOPMENT.md](../DEVELOPMENT.md).

Plugin id `bascio.valheim.grappleit`. Once the mod is loaded, `BepInEx\LogOutput.log` contains `Grapple It <version> loaded`.

## Building

Requirements: Visual Studio / Build Tools 2019+ (MSBuild + C#), Valheim installed with BepInEx. No .NET SDK or NuGet needed.

```powershell
.\build.ps1                                  # builds ..\_local\dist\grapple_it\GrappleIt.dll and runs the offline tests
.\build.ps1 -SkipTests
.\build.ps1 -Deploy                          # + copies to BepInEx\plugins\GrappleIt
.\build.ps1 -GameDir "E:\Games\Valheim"
```

The offline tests (`tests\OfflineTests.cs`) cover the cooldown and range maths, check that everything the mod patches and uses exists
in the installed game, and that the game code still works the way the patches rely on. They do not run the game.

## How it works (checked against Valheim 1.0.32)

| Patch | Target | What it does |
|---|---|---|
| prefix | `Projectile.Setup` | Multiplies speed and gravity of this one projectile, so it follows the vanilla path enlarged by the range. |
| prefix | `GrapplingPoint.Awake` | Multiplies the rope length of this one rope. |
| prefix | `GrapplingPoint.Update` | Counts only time in which the player really gets no closer before a pull is given up (range above x1). |
| prefix | `ZNetScene.CreateDestroyObjects` | Breaks the rope normally before the game unloads its far end; otherwise the rope animation and fall protection would stay on. |
| postfix | `Attack.ProjectileAttackTriggered` | Shortens the pause between a shot and the start of the reload (vanilla 1.1 s). |
| postfix | `ItemData.GetWeaponLoadingTime` | Shortens the reload (vanilla 2 s). |
| prefix | `Player.QueueReloadAction` | At 0% loads the hook directly, under the game's own conditions. |
| prefix, postfix | `Player.SetWeaponLoaded`, `Humanoid.StartAttack`, `Player.InMinorAction` | Shortens the wait for the end of the reload animation before the next shot (vanilla about 1 s). |
| prefix, postfix | `Player.CheckRun`, `Player.ClearActionQueue`, `Player.InMinorActionSlowdown` | Keeps the hook's reload when sprinting clears the action queue, and keeps sprint speed. |

The hook is recognised by its projectile, which leaves a `GrapplingPoint`, not by its name. The game's item and projectile templates
are never changed.

## Measured in game (Valheim 1.0.32)

| Range, horizontal shot | x1 | x2 |
|---|---|---|
| Flight before the hook disappears | 40.3 m | 80.6 m |
| Longest rope | 60 m | 120 m |

| Cooldown | 100% | 66% | 33% | 5% | 0% |
|---|---|---|---|---|---|
| From the shot to loaded | 3.12 s | 2.08 s | 1.18 s | 0.62 s | 0.52 s |
| From shot to shot, attack button held | 4.32 s | 2.77 s | 1.54 s | 0.74 s | 0.74 s |

At 0% only the firing animation is left; the mod does not speed that up.

## Details

- Vanilla ends the pull early at high frame rates: at 144 fps after about 14 m, because the game counts frames between two physics
  steps as "not moving". With a range above x1 the mod corrects this.
- The game runs the shot, the rope, the pull and the reload on the computer of the player who uses the hook, so only that player
  needs the mod. This follows from the game's code; it was not tested with a second player. The server cannot limit or enforce
  the settings.
- The hook on the secondary attack gets the same range. It has no cooldown in vanilla either.
- The hook cannot fly beyond the simulated area. With the lowest simulation distance that can be as near as about 64 m in some
  directions, whatever the range.
- At 0% cooldown only the firing animation is left; the mod does not speed that up.
