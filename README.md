# Valheim mods

BepInEx mods for Valheim. Each mod has its own folder with the code, a build script and a README.

| Mod | Folder | Description |
|---|---|---|
| Chat Fixer | [chat_fixer](chat_fixer/README.md) | Commands only at the start of a message, literal `<` `>` `;` `?` `:` in chat, `;shrug` and `;kiss` |
| Couples Emotes | [couples_emotes](couples_emotes/README.md) | Emote wheel for couples on the H key |
| Zoom It | [zoom_it](zoom_it/README.md) | Hold Z to zoom the view (x4), mouse wheel to zoom further in and out |
| Grapple It | [grapple_it](grapple_it/README.md) | Grappling hook with x2 range, 3 times shorter cooldown and reloading while sprinting |

## Building

Requirements: Visual Studio / Build Tools 2019+ (C#) and Valheim with BepInEx. No .NET SDK or NuGet needed.

```powershell
powershell -ExecutionPolicy Bypass -File chat_fixer\build.ps1        # + offline tests
powershell -ExecutionPolicy Bypass -File couples_emotes\build.ps1    # -Deploy copies it to the game
powershell -ExecutionPolicy Bypass -File zoom_it\build.ps1           # + offline tests, -Deploy copies it to the game
powershell -ExecutionPolicy Bypass -File grapple_it\build.ps1        # + offline tests, -Deploy copies it to the game
```

If the game is not in `D:\Steam\steamapps\common\Valheim`: `-ValheimDir` (Chat Fixer) or `-GameDir` (Couples Emotes, Zoom It, Grapple It).

## Layout

- `<mod>/` - only the mod's code and documentation: `src/`, `build.ps1`, `README.md`, `CHANGELOG.md`.
- `tools/` - code of the tools shared by the mods (Publicizer).
- `_local/` - not in git: `dist/<mod>/` (built DLLs), `build/`, `publicized/` (copies of game DLLs), `unity/`, `notes/<mod>/`.

## Adding a mod

Create a `mod_name/` folder with `src/`, `build.ps1`, `README.md` and `CHANGELOG.md`, send the build output to `_local/` and add the mod to the table.
If the mod uses private members of the game, base `build.ps1` and the `.csproj` on `couples_emotes`, otherwise on `chat_fixer`.
