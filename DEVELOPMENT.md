# Development

How to build the mods and how the repository is organised. Technical notes on each mod:
[Couples Emotes](couples_emotes/DEVELOPMENT.md), [Grapple It](grapple_it/DEVELOPMENT.md), [Zoom It](zoom_it/DEVELOPMENT.md).

## Building

Requirements: Visual Studio / Build Tools 2019+ (C#) and Valheim with BepInEx. No .NET SDK or NuGet needed.

```powershell
powershell -ExecutionPolicy Bypass -File couples_emotes\build.ps1    # + offline tests, -Deploy copies it to the game
powershell -ExecutionPolicy Bypass -File zoom_it\build.ps1           # + offline tests, -Deploy copies it to the game
powershell -ExecutionPolicy Bypass -File grapple_it\build.ps1        # + offline tests, -Deploy copies it to the game
```

If the game is not in `D:\Steam\steamapps\common\Valheim`, add `-GameDir "<path>"`.

## Layout

- `<mod>/` - only the mod's code and documentation: `src/`, `tests/`, `build.ps1`, `README.md` (for players),
  `DEVELOPMENT.md` (technical), `CHANGELOG.md`.
- `tools/` - code of the tools shared by the mods (Publicizer).
- `_local/` - not in git: `dist/<mod>/` (built DLLs), `build/`, `publicized/` (copies of game DLLs), `unity/`, `notes/<mod>/`.

## Adding a mod

Create a `mod_name/` folder with `src/`, `build.ps1`, `README.md`, `DEVELOPMENT.md` and `CHANGELOG.md`, send the build output to
`_local/` and add the mod to the main README. Base `build.ps1`, the `.csproj` and the tests on `zoom_it`.

A mod's README is also its page on Thunderstore and Nexus Mods: keep it about what the player gets, and use full links
(`https://github.com/...`), because relative ones do not work there.
