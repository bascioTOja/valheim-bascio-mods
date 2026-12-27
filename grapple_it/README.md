# Grapple It (Valheim, BepInEx)

A client-side mod for the vanilla **grappling hook**:

- **Range x2**: the hook flies twice as far and the rope holds twice as long.
- **Cooldown 33%**: the hook is ready again about three times sooner. The slider is a percentage of the vanilla cooldown, down to
  0% = instant.
- **Reloads while you sprint**, without slowing you down. In vanilla sprinting cancels the reload.

All three can be changed or switched off separately. Crossbows and all other weapons stay as they are.

## Installation

1. BepInEx for Valheim is required (BepInExPack_Valheim).
2. Copy `GrappleIt.dll` (after building: `_local\dist\grapple_it\` in the repo directory) to `Valheim\BepInEx\plugins\GrappleIt\`.
3. Start the game. `BepInEx\LogOutput.log` should contain `Grapple It 1.0.0 loaded`.
4. Uninstalling: delete the folder `BepInEx\plugins\GrappleIt` (and optionally `BepInEx\config\bascio.valheim.grappleit.cfg`).

## Configuration (`BepInEx\config\bascio.valheim.grappleit.cfg`)

| Option (`General`) | Default | Range | Description |
|---|---|---|---|
| `RangeMultiplier` | `2` | 1-3 | How many times farther the hook reaches. 1 = vanilla (about 40 m). |
| `CooldownPercent` | `33` | 0-100 | Cooldown as a percentage of the vanilla one. 100 = vanilla, 0 = instant. |
| `ReloadWhileSprinting` | `true` | | The hook also reloads while you sprint. Off = vanilla: sprinting cancels the reload. |

Changes made in game (ConfigurationManager, F1) work at once: range from the next shot, cooldown from the next reload.
`1`, `100` and `false` give the vanilla hook back.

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

## Good to know

- With a range above x1 the pull also works the same at every frame rate. In vanilla it stops early at high frame rates: at 144 fps
  after about 14 m, because the game counts frames between two physics steps as "not moving".
- As in vanilla, the hook does not reload while you hang on the rope, and jumping or dodging cancels a reload.
- As in vanilla, holding the attack button fires again as soon as the hook is loaded. At 0% that is right away.
- The hook cannot fly beyond the area the game simulates around you. With the lowest simulation distance in the graphics settings
  that can be as near as about 64 m in some directions, whatever the range.
- The hook on the secondary attack gets the same range. It has no cooldown in vanilla either.

## Multiplayer

Only the player who uses the hook needs the mod: the game runs the shot, the rope, the pull and the reload on that player's computer.
The server and other players do not need it, and their hooks do not change. This follows from the game's code; it was not tested with
a second player. The server cannot limit or enforce the settings.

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
