# Couples Emotes (Valheim)

Mod BepInEx dodający koło emotek dla par pod klawiszem **H**. Dwie osoby stoją twarzą w twarz, jedna wybiera
emotkę i animacja startuje od razu u obu (bez zaproszenia i akceptacji). Każdy z graczy przerywa ją ruchem.

**Oboje gracze muszą mieć mod** - animacja partnera jest uruchamiana na jego własnym kliencie.

## Emotki

| Na kole | Pełna nazwa | Czas | Role | Placeholder (tymczasowa animacja) |
|---|---|---|---|---|
| Na plecach | Leżenie obok siebie na plecach | do ruchu | symetryczne | vanilla `attach_bed` (łóżko) |
| Na boku | Leżenie bokiem w przytuleniu | do ruchu | symetryczne, twarzą do siebie | vanilla „Zrelaksuj się” (`relax`), B odbite lustrzanie |
| Litera T | Leżenie w kształcie T | do ruchu | A płasko, B głową na brzuchu A | vanilla „Odpocznij” (`rest`) u obu |
| Przytulas | Przytulenie | 6 s (konfig., 0 = do ruchu) | symetryczne, bardzo blisko | stanie + pochylenie do siebie |
| Buziak | Pocałunek | 4 s (konfig.) | symetryczne, serduszka | stanie + ramiona wokół partnera |
| Na kolanach | Głowa na kolanach | do ruchu | A siedzi, B leży z głową na udach A | A: `sit`, B: „Odpocznij” (`rest`) |
| Twarzą w twarz | Twarzą w twarz | do ruchu | A (kto wybiera) siedzi prosto na udach B, dłonie na piersi B; B leży na plecach | A: `attach_chair` + dłonie proceduralnie, B: `attach_bed` |

**Animacje są tymczasowe (placeholdery)** zbudowane z vanillowych póz + przesunięć. Własne klipy z Unity można
podpiąć bez zmian w kodzie - patrz niżej.

W trakcie emotki dwaj uczestnicy **nie kolidują ze sobą** (kapsuły się nie odpychają), a każdy klient trzyma
swoją postać w zaplanowanym miejscu. Nie ma sprawdzania płaskości terenu - tylko: woda i ściana między graczami.

## Instalacja

1. Zainstaluj **BepInExPack_Valheim** (Thunderstore, autor denikson) - jeśli grasz już z modami, masz go.
2. Skopiuj `CouplesEmotes.dll` do `Valheim\BepInEx\plugins\CouplesEmotes\`.
   (Opcjonalnie plik `couplesemotes` - paczka animacji - do tego samego folderu.)
3. Uruchom grę. Konfiguracja: `Valheim\BepInEx\config\bascio.valheim.couplesemotes.cfg`
   (albo w grze przez Configuration Manager, F1).

## Jak używać

1. Stań twarzą w twarz z drugim graczem (domyślnie do 1,5 m, oboje patrzą na siebie w kącie 60°).
   Na kole są krótkie napisy (wielkość: `WheelFontSize`), pełna nazwa pojawia się na środku koła.
2. Wciśnij **H**, wybierz emotkę myszką/padem (wygląda jak vanillowe koło emotek). H ponownie / Esc zamyka.
3. Mod sprawdza tylko, czy miejsce nie jest w wodzie i czy między wami nie ma ściany. Jeśli tak - komunikat.
4. Postacie płynnie przesuwają się na pozycje i startuje animacja. Nad głową inicjatora na chwilę pojawia się nazwa.
5. **Kamera:** w trakcie emotki kamera i głowa działają normalnie (jak w zwykłych emotkach), postać trzyma
   pozę. **Lewy Alt** włącza **wolną kamerę**: latasz WASD, Spacja/Ctrl = góra/dół, kółko myszy = prędkość,
   lewy Shift = szybciej. Postać się wtedy nie rusza i emotka trwa. Alt ponownie (albo koniec emotki) = zwykła
   kamera. Opcje: `FreeLookKey`, `FreeLookEnabled`, `FreeCamFastKey`, `FreeCamFastMultiplier`,
   `FreeCamMaxDistance` (domyślnie 40 m od postaci, 0 = bez limitu).
6. Ruch, skok, kucnięcie, atak lub blok któregokolwiek z graczy kończy emotkę u obu. W pozach leżących
   wstanie w pierwszych ~3,5 s czeka, aż postać się położy (inaczej gra ją „zawieszała”).
   Przytulenie i pocałunek kończą się też same po czasie.

Osoba trzecia, która wciśnie H w trakcie cudzej emotki, dostaje normalne koło (nie jest uczestnikiem).
Uczestnik po H dostaje komunikat, że musi się ruszyć, aby zakończyć.

## Budowanie ze źródeł

Wymagane: Visual Studio / Build Tools 2019+ (MSBuild + C#), zainstalowany Valheim z BepInEx.
Nie trzeba .NET SDK ani pobierania paczek NuGet.

```powershell
.\build.ps1                                  # buduje ..\_local\dist\couples_emotes\CouplesEmotes.dll
.\build.ps1 -Deploy                          # + kopiuje do BepInEx\plugins\CouplesEmotes
.\build.ps1 -GameDir "E:\Gry\Valheim" -Deploy
```

`build.ps1` najpierw buduje `..\tools\Publicizer` i tworzy w `..\_local\publicized\` "upublicznione" kopie
`assembly_valheim.dll` / `assembly_utils.dll` z Twojej instalacji (folder w .gitignore - nie commituj go).

## Jak dodać nową emotkę

Wszystko jest w rejestrze `src\EmoteRegistry.cs`. Dodaj wpis w `RegisterBuiltIns()`:

```csharp
Register(new CoupleEmoteDef
{
    Id = "sit_together",                  // stałe ID (idzie po sieci) - nie zmieniaj po wydaniu
    Label = "Siedzenie razem",            // pełna nazwa: środek koła i napis nad głową
    ShortLabel = "Razem",                 // 1-2 krótkie słowa na segmencie koła
    Duration = () => 0f,                  // sekundy; 0 = do ruchu
    Effect = EmoteEffect.None,            // albo EmoteEffect.Hearts
    RoleA = new RolePose
    {
        Mode = BodyMode.Attach, AttachAnimation = "attach_chair",   // poza "przyczepiona" (łóżko, krzesło...)
        // albo: Mode = BodyMode.Emote, VanillaEmote = "sit"         // vanillowa emotka (sit, relax, rest...)
        Offset = new Vector3(-0.3f, 0f, 0f), Yaw = 0f,             // pozycja w "przestrzeni pary"
        ClipName = "CE_sit_together_A",                            // opcjonalny własny klip z paczki
    },
    RoleB = new RolePose { /* ... */ },   // null = kopia RoleA
});
```

**Przestrzeń pary:** początek = punkt w połowie między graczami (na ziemi), +Z = kierunek od inicjatora (A)
do partnera (B), +X = w prawo od tego kierunku, `Yaw` w stopniach (0 = patrzy w +Z). Dla `BodyMode.Stand`
z zerowym `Offset` mod sam ustawia A i B naprzeciw siebie w odległości `StandDistance`.

Inny plugin może też wywołać `CouplesEmotes.EmoteRegistry.Register(...)` w swoim `Awake`
(z `[BepInDependency("bascio.valheim.couplesemotes")]`).

## Własne animacje (Unity → AssetBundle)

1. Otwórz projekt `_local\unity\Valheim Couples Emotes` (Unity 6000.0.x - gra używa 6000.0.75). Nie ma go w repo:
   w świeżym klonie utwórz tam pusty projekt i skopiuj `unity\BuildCouplesEmotesBundle.cs` do `Assets\CouplesEmotes\Editor\`.
2. Włóż klipy do `Assets\CouplesEmotes\Animations\` z nazwami `CE_<id>_A` / `CE_<id>_B`
   (np. `CE_lie_back_A`; nowe: `CE_lap_A/B`, `CE_face_A/B`). Klip musi animować kości postaci Valheim - ścieżki kości wypisze komenda konsoli
   `ce_bones` (do `BepInEx\LogOutput.log`). Modelu gry nie wolno publikować ani commitować.
3. Menu **Couples Emotes → Build Animation Bundle** - tworzy `couplesemotes` i kopiuje do `couples_emotes\assets\`.
4. `.\build.ps1 -Deploy` skopiuje paczkę obok DLL. Klip, który istnieje, zastępuje placeholder danej roli.

## Komendy konsoli (F5)

| Komenda | Opis |
|---|---|
| `ce_list` | lista emotek |
| `ce_check <id>` | sprawdza partnera i miejsce bez startu |
| `ce_solo <id> [A\|B]` | odgrywa rolę samemu (test w singleplayer, wyimaginowany partner 0,8 m przed tobą) |
| `ce_stop` | kończy bieżącą emotkę |
| `ce_bones`, `ce_clips` | wypisują szkielet i klipy animatora (do tworzenia animacji) |
| `ce_measure` | wypisuje położenie głowy/bioder/kolan w bieżącej pozie (do strojenia przesunięć) |

## Sieć (dla ciekawych)

- `CouplesEmotes_Start` (A → klient B): id sesji, id emotki, ZDOID obu, pozycja i obrót B, czas, nazwa A.
- `CouplesEmotes_End` (w obie strony): id sesji + powód (np. odmowa, bo B jest zajęty).
- Każdy gracz zapisuje w swoim ZDO `CouplesEmotes.pose = id|A/B|partner|sesja`; na tej podstawie wszyscy
  klienci z modem rysują nakładkę, napis i serduszka. Ruch i animacja `attach_bed` synchronizują się vanillowo.

## Test we dwoje (lista kontrolna)

Oboje: ten sam `CouplesEmotes.dll` w `BepInEx\plugins\CouplesEmotes\`. Konsola: F5 (działa, jeśli macie
włączone komendy, np. przez Server Devcommands). Dla pełnych logów ustaw w
`BepInEx\config\bascio.valheim.couplesemotes.cfg`: `DebugLog = true` (u obu).

1. **Koło:** H otwiera koło, napisy krótkie i czytelne (sprawdźcie zwłaszcza u osoby z niższą rozdzielczością;
   wielkość zmienia `WheelFontSize`). Pełna nazwa na środku. H lub Esc zamyka.
2. **Walidacja:** stojąc daleko -> „Nikogo w zasięgu”; stojąc tyłem -> „Musicie stać twarzą w twarz”.
   `ce_check hug` wypisze, co mod widzi.
3. **Każda emotka** (A = kto wybiera, B = partner). Po starcie u B na środku: „<imię>: <nazwa>”, nad głową A
   na chwilę nazwa. Sprawdźcie u **obu** (każdy patrzy na swoim ekranie):
   - **Przytulas / Buziak:** postacie NIE odpychają się, stoją blisko; po czasie same kończą; serduszka przy buziaku.
   - **Na plecach:** leżycie obok siebie, równolegle.
   - **Na boku:** oboje leżycie na boku (vanillowa „Zrelaksuj się”) **twarzą do siebie**; kamera bez szarpania.
   - **Litera T:** A płasko, głowa B na brzuchu A.
   - **Na kolanach (nowa):** A siedzi, B leży z głową na udach A.
   - **Twarzą w twarz:** A (kto wybiera) siedzi prosto na udach B, dłonie z przodu; B leży na plecach.
   Przy każdej zapiszcie: czy pozycje się zgadzają (o ile cm/w którą stronę obok), czy ktoś „lewituje” lub
   jest w ziemi, czy obraca się w złą stronę. Przesunięcia da się poprawić liczbami.
4. **Przerwanie:** B rusza się (WASD) -> koniec u obu. Powtórzyć z A. Skok/kucnięcie też kończą.
5. **Osoba trzecia** (jeśli jest): w trakcie wciska H -> normalne koło.
6. **Strojenie:** w danej pozie `ce_measure` zapisuje do logu położenie głowy/bioder/kolan -> wyślijcie log.
   `ce_solo <id> A|B` odgrywa rolę samemu, `ce_stop` kończy.

**Logi do wysłania po teście (od obu):**
- `D:\Steam\steamapps\common\Valheim\BepInEx\LogOutput.log` (nadpisywany przy każdym starcie gry -
  skopiujcie go zaraz po wyjściu z gry),
- ewentualnie `%USERPROFILE%\AppData\LocalLow\IronGate\Valheim\Player.log`,
- zrzuty ekranu z problematycznych póz.

## Test automatyczny (tylko dla dewelopera)

`.\build.ps1 -AutoTest` kompiluje samosterujący test (`AutoTest.cs`). Zwykła kompilacja i wdrożona DLL go nie
zawierają. Test uruchamia się tylko z `COUPLES_EMOTES_AUTOTEST=1` i tylko na postaci `CETest` w lokalnym
świecie `CETest` bez innych graczy.

Zrobione z pomocą AI (Claude).
