# Mody do Valheim

Mody BepInEx do Valheim. Każdy mod ma własny folder z kodem, skryptem budowania i README.

| Mod | Folder | Opis |
|---|---|---|
| Chat Fixer | [chat_fixer](chat_fixer/README.md) | Komendy tylko na początku wiadomości, dosłowne `<` `>` `;` `?` `:` w czacie, `;shrug` i `;kiss` |
| Couples Emotes | [couples_emotes](couples_emotes/README.md) | Koło emotek dla par pod klawiszem H |

## Budowanie

Potrzebne: Visual Studio / Build Tools 2019+ (C#) oraz Valheim z BepInEx. Nie trzeba .NET SDK ani NuGet.

```powershell
powershell -ExecutionPolicy Bypass -File chat_fixer\build.ps1        # + testy offline
powershell -ExecutionPolicy Bypass -File couples_emotes\build.ps1    # -Deploy kopiuje do gry
```

Gra w innym miejscu niż `D:\Steam\steamapps\common\Valheim`: `-ValheimDir` (Chat Fixer) albo `-GameDir` (Couples Emotes).

## Układ

- `<mod>/` - tylko kod i dokumentacja moda: `src/`, `build.ps1`, `README.md`.
- `tools/` - kod narzędzi wspólnych dla modów (Publicizer).
- `_local/` - poza gitem: `dist/<mod>/` (gotowe DLL), `build/`, `publicized/` (kopie DLL gry), `unity/`, `notes/<mod>/`.

## Nowy mod

Utwórz folder `nazwa_moda/` z `src/`, `build.ps1` i `README.md`, kieruj wyniki budowania do `_local/` i dopisz mod do tabeli.
Jeśli mod używa prywatnych składowych gry, wzoruj `build.ps1` i `.csproj` na `couples_emotes`, w innym razie na `chat_fixer`.
