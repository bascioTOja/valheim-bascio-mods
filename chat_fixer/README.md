# Chat Fixer (Valheim, BepInEx)

Mod kliencki, który:

1. traktuje wiadomość czatu jako komendę **tylko wtedy, gdy znak komendy (`/` albo `;`) jest jej pierwszym znakiem**,
2. pokazuje `<` i `>` w czacie dosłownie, zamiast zamieniać je na spacje,
3. wysyła zwykłe wiadomości dosłownie, także te z `?` i `:` (np. `test:cos?`, linki) – od 1.2.0,
4. dodaje komendy `;shrug` (wysyła `¯\_(ツ)_/¯`) i `;kiss` (serduszka nad tobą i graczami obok) – od wersji 1.1.0.

Dzięki temu można pisać `smutno mi ;_;`, `hej >w<`, `hej >.<`, `a ; b`.

| Wpisana wiadomość | Wynik z modem |
|---|---|
| `;komenda arg` | komenda (jak dotąd) |
| `;_; smutno mi` | komenda (jak dotąd) |
| `smutno mi ;_;` | zwykła wiadomość, widoczna w całości |
| `>w< hej` | zwykła wiadomość, `>` i `<` widoczne |
| `hej >.<` | zwykła wiadomość, widoczna w całości |
| `a ; b` | zwykła wiadomość, `;` widoczne |
| `/komenda a;b` | komenda (wielokomendowość Server Devcommands działa jak dotąd) |
| ` ;_;` (spacja na początku) | zwykła wiadomość |

## Skąd brały się błędy (ustalone w dekompilacji: Valheim 1.0.21, Unity 6000.0, BepInEx 5.4.23.5)

**`;` znika / „działa jak komenda” w środku wiadomości – to NIE jest vanilla, tylko mod Server Devcommands (JereKuusela, 1.116.0).**

- Vanilla `Chat.InputText()` zamienia wiadomość bez `/` na `"say " + tekst` i woła `Terminal.TryRunCommand`. Vanilla w ogóle nie używa `;`.
- Server Devcommands ma prefix Harmony na `Terminal.TryRunCommand` (`ServerDevcommands.TryRunCommand.Prefix`), który przy opcjach
  `Improved chat = true` i `Multiple commands per line = true` (obie domyślnie włączone, tak też jest w Twoim configu)
  dzieli KAŻDĄ linię czatu na `;` (`ServerDevcommands.MultiCommands.Split` → `string.Split(';')` + `Trim`).
  `say smutno mi ;_;` staje się trzema komendami: `say smutno mi`, `_`, `` – dlatego reszta tekstu znika,
  a `;komenda` „działa” jako komenda (`say ` + `komenda arg`).
- Dzieje się to po stronie **klienta, który wysyła** wiadomość.

**`<` i `>` zamieniane na spacje – vanilla, plus drugi raz w Chatter.**

- Vanilla: `Chat.OnNewChatMessage` → wywołanie zwrotne po sprawdzeniu uprawnień
  (`Chat.<>c__DisplayClass12_0.<OnNewChatMessage>g__OnCheckPermissionAsyncCompleted|0`) robi
  `text = text.Replace('<', ' ').Replace('>', ' ')`. To prymitywna ochrona przed wstrzykiwaniem tagów Rich Text
  (TextMeshPro) przez innych graczy. Z tego tekstu korzystają zwykłe okno czatu (`Terminal.AddString`) i dymek nad głową (`Chat.AddInworldText`).
- Chatter do wersji 2.13.0 (ComfyMods) ma własny panel czatu i w `Chatter.ChatPatch.OnNewChatMessagePrefix` robi to samo:
  `Regex.Replace(text, "(<|>)", " ")`.
- Dzieje się to po stronie **każdego klienta, który odbiera** wiadomość (także nadawcy, bo on też dostaje swoją wiadomość).
  Przy wysyłaniu i na serwerze tekst nie jest zmieniany (serwer tylko przekazuje RPC `ChatMessage` / `Say`).

Wniosek: wystarczy mod **wyłącznie kliencki**. Na serwerze nic nie trzeba instalować.

## Jak działa mod (Harmony, minimalne patche)

| Patch | Cel | Co robi |
|---|---|---|
| prefix + finalizer | `Chat.InputText` | Sprawdza pierwszy znak wpisanego tekstu. Jeśli nie jest `/` ani `;`, oznacza wiadomość jako zwykłą na czas tego wywołania. |
| prefix | `ServerDevcommands.MultiCommands.Split` (tylko gdy SDC jest zainstalowany) | Dla zwykłej wiadomości zwraca ją w całości, bez dzielenia na `;`. Komendy, konsola F5, bindy i aliasy działają jak dotąd. |
| transpiler | callback w `Chat.OnNewChatMessage` | Zamienia dwa wywołania `string.Replace('<'/'>', ' ')` na funkcję moda. |
| transpiler | `Chatter.ChatPatch.OnNewChatMessagePrefix` (tylko Chatter do 2.13.0) | Zamienia `Regex.Replace(text, "(<|>)", " ")` na funkcję moda. |

Funkcja moda nie usuwa nawiasów, tylko wstawia po każdym `<` niewidoczny znak U+200B (zero width space).
Dzięki temu `<` nie może rozpocząć tagu TextMeshPro: `<#ff00ff>` i `<color=red>` wyświetlą się jako tekst,
a nie zmienią koloru. TextMeshPro zawsze ma glif dla U+200B (generuje go sam), więc nie pojawi się „kwadracik”.

### Kompromis Rich Text

- W **czacie** priorytetem są dosłowne znaki, więc tagi Rich Text wpisane w czacie **nie działają** (wyświetlają się jako tekst).
  To jest też bezpieczniejsze: nikt nie wstawi do Twojego czatu np. `<size=500>` czy fałszywego koloru/nicka.
  W vanilli tagi też nie działały (nawiasy były zamieniane na spacje), więc nie tracisz żadnej funkcji.
- **Tabliczki/znaki, przypinki na mapie itd.** mają osobny kod (`Sign`, `TextInput`, `Minimap`) i mod ich nie dotyka – działa tam to, co działało wcześniej.
- Mod zmienia tylko to, co **Ty widzisz**. Gracze bez moda nadal zobaczą u siebie spacje zamiast `<` `>` (tak robi ich gra przy odbiorze).
  Problem z `;` jest po stronie nadawcy, więc tu mod pomaga każdemu: Twoje `smutno mi ;_;` dociera do innych w całości.

## Wiadomości z `?` i `:` (1.2.0)

**Objaw:** `test:cos?` się nie wysyła. W `LogOutput.log` jest wtedy `IndexOutOfRangeException: Index was outside the bounds of the array.`
(w Twoim logu 35 razy, ślad: `Chat.InputText` ← `Terminal.SendInput` ← `Chatter...OnChatterTextInputFieldSubmit`).

**Przyczyna: Server Devcommands, po stronie nadawcy (to nie vanilla, nie Chatter, nie Chat Fixer).** Prefiks SDC na
`Terminal.TryRunCommand` przepuszcza każdą linię czatu (`say ...`) przez `TryRunCommand.CheckLogic`, które dla każdego słowa
(rozdzielonego spacją; przy jednym `=` – części po `=`) woła `Parse.Logic`: to składnia warunkowa SDC `warunek?a:b`.
Jeśli słowo zawiera i `?`, i `:` (w dowolnej kolejności), SDC dzieli je na `?`, potem na `:` i:
- gdy po `?` nie ma `:` (np. `test:cos?`, `http://x.pl?y`, `x=a:b?`) – sięga poza tablicę → wyjątek → wiadomość nie wychodzi;
- w przeciwnym razie podmienia słowo: `a?b:c` → `c` (albo `b`, jeśli akurat trzymasz klawisz A – SDC traktuje warunek jako klawisz),
  `true?tak:nie` → `tak`, `?:` → nic, `co?:)` → `)`.
Nie dotyczy: `a:b`, `a?`, `pytanie? odp: tak` (znaki w różnych słowach). Wiadomość ginie przed wysłaniem, odbiorcy nic nie dostają.

**Poprawka:** dla zwykłej wiadomości (pierwszy znak nie jest `/` ani `;`) mod pomija `CheckLogic` (zwraca tekst bez zmian) i
`TerminalUtils.TryResolveInputPlaceholders` (SDC otwierałby okno wpisywania dla `<input>` w treści). Komendy (`/...`, `;...`, konsola F5,
bindy, aliasy) dalej mają pełną składnię SDC. Opcja: `General.LiteralPlainMessages` (domyślnie `true`).

## Komendy `;shrug` i `;kiss` (1.1.0)

| Wpisz | Efekt |
|---|---|
| `;shrug` | Na czat (zwykła wiadomość „say”, widzą ją wszyscy, także bez moda) idzie `¯\_(ツ)_/¯`. |
| `;shrug no cóż` | Idzie `no cóż ¯\_(ツ)_/¯` – dopisany tekst trafia **przed** emotkę (jak w Discordzie). Tekst jest brany dosłownie, łącznie z `;`, `<`, `>`. |
| `;kiss` | Przez 2,5 s nad tobą i każdym graczem w promieniu 1,5 m od ciebie lecą serduszka. Widzą to wszyscy gracze **z modem**. Tekst po `;kiss` jest ignorowany. |
| `/shrug`, `/kiss` | Działa tak samo (to samo przechwycenie, ta sama zasada „znak komendy tylko na początku”). |
| konsola F5: `shrug`, `kiss` | Działa (zarejestrowane jako `Terminal.ConsoleCommand`, więc też w bindach/aliasach Server Devcommands). |
| `hej ;shrug`, ` ;kiss`, `;shrugx` | To NIE są komendy moda – zwykła wiadomość / dotychczasowe zachowanie. |

**Jak to jest podpięte.** Wiadomość czatu zaczynająca się od `;` lub `/` i od nazwy `shrug`/`kiss` jest obsługiwana przez mod już
w prefiksie `Chat.InputText` (ten sam, który od 1.0 rozpoznaje „komendę na początku”), a oryginalne `InputText` jest wtedy pomijane.
Dzięki temu linia nie trafia do `Terminal.TryRunCommand`, więc Server Devcommands nie dzieli jej na `;` i nie wypisuje błędu pustego `say`;
działa to też bez Server Devcommands (vanilla w ogóle nie zna `;`). Każda inna wiadomość idzie dokładnie tą samą drogą co w 1.0.
Dodatkowo nazwy są rejestrowane jako `Terminal.ConsoleCommand` (jeśli inny mod już ma komendę o tej nazwie, mod jej nie nadpisuje
i pisze ostrzeżenie; `;shrug`/`;kiss` w czacie działają wtedy dalej).

**Synchronizacja serduszek.** Nadawca wybiera graczy (`Player.GetPlayersInRange` od swojej pozycji, odległość 3D, siebie zawsze)
i wysyła jeden routowany RPC `ValheimChatFixer_KissHearts` do wszystkich (`ZRoutedRpc.Everybody`) z listą ich `ZDOID`.
Vanilla obsługuje go od razu lokalnie u nadawcy, a serwer przekazuje go pozostałym graczom. Każdy klient z modem rysuje serduszka
nad tymi graczami, których ma wczytanych. Ochrona przed spamem: 1 s przerwy po stronie nadawcy, 0,5 s na nadawcę po stronie odbiorcy, maks. 32 graczy.
Efekt serduszek to kod z Twojego moda CouplesEmotes (`HeartsEffect.cs`), przeniesiony z czasem emisji.

**Gracze bez moda.** Vanilla `ZRoutedRpc.HandleRoutedRPC` po prostu ignoruje nieznany RPC (bez błędu, bez logu), także serwer bez moda
przekazuje go dalej bez zmian. Gracz bez moda: nie widzi serduszek, nic mu się nie psuje, nic nie dostaje na czat. Serwer nie potrzebuje moda.
`;shrug` to zwykła wiadomość czatu, więc widzą ją wszyscy (pod warunkiem, że czcionka ma znak `ツ` – Valheim ma czcionki japońskie, ale to do sprawdzenia w grze).

## Instalacja

1. Wymagany BepInEx dla Valheim (masz: BepInExPack 5.4.2351).
2. Skopiuj `ValheimChatFixer.dll` (po zbudowaniu: `_local\dist\chat_fixer\` w katalogu repo) do `D:\Steam\steamapps\common\Valheim\BepInEx\plugins\ValheimChatFixer\`.
3. Uruchom grę. W `BepInEx\LogOutput.log` powinna być linia:
   `[Info   :Chat Fixer] Patched: Chat.InputText=True, ServerDevcommands.Split=True, vanilla '<>' replace calls=2, Chatter '<>' filter calls=1`
   (przy Chatterze 2.14.0+ na końcu `not needed`: nie ma on własnego filtra, bierze tekst z gry)
4. Odinstalowanie: usuń folder `BepInEx\plugins\ValheimChatFixer` (i opcjonalnie `BepInEx\config\valheim.chatfixer.cfg`).

Na serwerze dedykowanym instalacja nie jest potrzebna (mod i tak ładuje się tylko w `valheim.exe`).

## Konfiguracja (`BepInEx\config\valheim.chatfixer.cfg`)

| Opcja | Domyślnie | Opis |
|---|---|---|
| `General.CommandsOnlyAtStart` | `true` | Komenda tylko, gdy znak komendy jest pierwszym znakiem. `false` = stare zachowanie. |
| `General.CommandStartChars` | `/;` | Znaki, które na początku wiadomości oznaczają komendę. |
| `General.LiteralPlainMessages` | `true` | Zwykłe wiadomości wysyłane dosłownie: bez składni SDC `warunek?a:b` i bez okna `<input>`. Naprawia `test:cos?`. |
| `General.KeepAngleBrackets` | `true` | `<` i `>` widoczne w czacie. `false` = stare zachowanie (spacje). |
| `Commands.EnableShrug` | `true` | `;shrug` / `/shrug` / konsola `shrug`. `false` = `;shrug` zachowuje się jak przed 1.1. |
| `Commands.EnableKiss` | `true` | Wysyłanie `;kiss`. |
| `Commands.ShowKissHearts` | `true` | Pokazywanie serduszek (twoich i innych graczy z modem). |
| `Commands.KissRadius` | `1.5` | Promień w metrach od gracza, który użył `;kiss` (0–20). |
| `Commands.KissHeartsSeconds` | `2.5` | Jak długo pojawiają się nowe serduszka (0,5–15 s). |
| `Debug.DebugLogging` | `false` | Szczegółowy log decyzji moda (z treścią wiadomości) w `LogOutput.log`. |

Zmiany działają od razu (także przez ConfigurationManager, F1).

Uwaga: spacja na początku (` ;_;`) oznacza zwykłą wiadomość – to celowe, „na początku” znaczy pierwszy znak.

## Budowanie

Nie trzeba .NET SDK ani NuGet. Potrzebny kompilator C# z Visual Studio / Build Tools (Roslyn `csc.exe`):

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1                 # buduje ..\_local\dist\chat_fixer\ValheimChatFixer.dll i uruchamia testy offline
powershell -ExecutionPolicy Bypass -File build.ps1 -SkipTests
powershell -ExecutionPolicy Bypass -File build.ps1 -ValheimDir "E:\Gry\Valheim"
```

Kompilacja odbywa się względem DLL-i z Twojej instalacji gry (`valheim_Data\Managed`, `BepInEx\core`); nic z gry nie trafia do repo.

## Pliki

- `src\Plugin.cs` – plugin BepInEx, konfiguracja.
- `src\ChatPatches.cs` – patche Harmony.
- `src\ChatText.cs` – logika tekstu (bez Unity), testowalna offline.
- `src\ChatCommands.cs` – rozpoznawanie `;shrug`/`;kiss`, tekst shrug (bez Unity).
- `src\CommandPatches.cs` – rejestracja komend konsoli, RPC, wykonanie komend.
- `src\KissHearts.cs` – wybór graczy w promieniu, RPC, format pakietu.
- `src\HeartsEffect.cs` – serduszka (na podstawie CouplesEmotes).
- `tests\OfflineTests.cs` – testy offline na prawdziwych `assembly_valheim.dll`, `ServerDevcommands.dll`, `Chatter.dll`.
- `TESTS.md` – lista testów ręcznych w grze.
