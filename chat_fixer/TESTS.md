# Testy ręczne w grze

Przygotowanie:

1. Zainstaluj mod (README, „Instalacja”). Na czas testów ustaw `Debug.DebugLogging = true` w `BepInEx\config\valheim.chatfixer.cfg`.
2. Uruchom grę, wejdź do świata (może być lokalny). Otwórz `BepInEx\LogOutput.log` i sprawdź linię
   `Patched: Chat.InputText=True, ServerDevcommands.Split=True, vanilla '<>' replace calls=2, Chatter '<>' filter calls=1, ServerDevcommands.CheckLogic=True, ServerDevcommands.InputPlaceholders=True`.
   Przy Chatterze 2.14.0+ zamiast `filter calls=1` jest `filter calls=not needed` i nie ma ostrzeżenia o Chatterze.
   Inne liczby albo ostrzeżenie `[Warning :Chat Fixer]` = zgłoś, coś nie zostało załatane.
3. Czat otwierasz Enterem. Każdy test: wpisz tekst, Enter, sprawdź panel czatu (Chatter) i dymek nad postacią.

## A. Tabela z zadania

| # | Wpisz | Oczekiwane |
|---|---|---|
| A1 | `;help` | Wykonuje się komenda `help` (lista komend w czacie/konsoli), jak przed modem. |
| A2 | `;_; smutno mi` | Traktowane jak komenda (jak przed modem): pojawia się komunikat o nieznanej komendzie `_`/`smutno`, wiadomość nie idzie na czat w całości. |
| A3 | `smutno mi ;_;` | Na czacie i w dymku: `smutno mi ;_;` w całości. Brak komunikatu o nieznanej komendzie. |
| A4 | `>w< hej` | Na czacie: `>w< hej`. |
| A5 | `hej >.<` | Na czacie: `hej >.<`. |
| A6 | `a ; b` | Na czacie: `a ; b`. |
| A7 | `hej >w<` | Na czacie: `hej >w<`. |

## B. Regresje i przypadki brzegowe

| # | Wpisz | Oczekiwane |
|---|---|---|
| B1 | `zwykly tekst bez znakow` | Wygląda dokładnie jak bez moda. |
| B2 | `/help` | Komenda działa jak dotąd. |
| B3 | `/s krzyk` (albo przełącznik Shout w Chatter) | Krzyk, wielkie litery, żółty kolor, jak dotąd. |
| B4 | `<#ff00ff>test` | Tekst `<#ff00ff>test` w zwykłym kolorze (tag NIE zmienia koloru). |
| B5 | `<color=red>x</color> <b>y</b>` | Widoczne dosłownie, bez czerwieni i pogrubienia. |
| B6 | ` ;_; spacja na początku` | Zwykła wiadomość z `;_;`. |
| B7 | `;;;` / `<<<>>>` / `;<>;` | `;;;` = komenda (jak przed modem); pozostałe widoczne dosłownie. |
| B8 | `a;b;c <x> d;e` | Widoczne w całości. |
| B9 | bardzo długa wiadomość (wklej ~500 znaków z wieloma `;` i `<`/`>`) | Widoczna w całości, bez błędów w logu. |
| B10 | pusty Enter | Nic się nie dzieje (jak w vanilli). |
| B11 | Konsola F5: `help;help` (jeśli masz devcommands) | Dwie komendy jak dotąd (mod nie zmienia konsoli). |
| B12 | Tabliczka: wpisz `<color=red>test</color>` | Tabliczka działa jak przed modem (mod jej nie dotyka). |
| B13 | Ping na mapie (klik środkowym) | Ping działa jak dotąd. |
| B14 | `General.CommandsOnlyAtStart = false` (F1 / config) i A3 | Stare zachowanie: `;_;` znika. Przywróć `true`. |
| B15 | `General.KeepAngleBrackets = false` i A4 | Stare zachowanie: spacje zamiast `>`/`<`. Przywróć `true`. |

## C. Multiplayer (jeśli możesz, z drugim graczem)

| # | Test | Oczekiwane |
|---|---|---|
| C1 | Ty (z modem) piszesz `smutno mi ;_;` | Drugi gracz (z modem lub bez) widzi całość. |
| C2 | Drugi gracz bez moda pisze `hej >.<` | Ty widzisz `hej >.<`; on u siebie nadal widzi `hej  . ` (jego gra zamienia przy odbiorze). |
| C3 | Drugi gracz bez moda (z Server Devcommands) pisze `smutno mi ;_;` | Jego gra dzieli wiadomość przed wysłaniem – do Ciebie dociera `smutno mi`. Na to mod po Twojej stronie nie ma wpływu. |

## D. Log

Po testach: w `BepInEx\LogOutput.log` brak `[Error` i brak `[Warning :Chat Fixer]`; folder z crashami gry pusty.
Linie `[Info   :Chat Fixer] [debug] ...` pokazują decyzje moda (zwykła wiadomość / komenda) – przy zgłaszaniu błędu dołącz je.

## E. Komenda `;shrug` (1.1.0)

| # | Wpisz | Oczekiwane |
|---|---|---|
| E1 | `;shrug` | Na czacie i w dymku twoja wiadomość `¯\_(ツ)_/¯` (znak `ツ` czytelny, nie kwadracik). Brak komunikatu o błędzie/nieznanej komendzie. |
| E2 | `;shrug no cóż` | `no cóż ¯\_(ツ)_/¯`. |
| E3 | `;shrug a;b >.<` | `a;b >.< ¯\_(ツ)_/¯` w całości. |
| E4 | `/shrug hm` | `hm ¯\_(ツ)_/¯`. |
| E5 | Konsola F5: `shrug test` | `test ¯\_(ツ)_/¯` na czacie. |
| E6 | `hej ;shrug` | Zwykła wiadomość `hej ;shrug` (to nie jest komenda). |
| E7 | `Commands.EnableShrug = false`, potem `;shrug` | Zachowanie jak przed 1.1 (Server Devcommands: nieznana komenda `shrug`). Przywróć `true`. |

## F. Komenda `;kiss` (1.1.0)

| # | Test | Oczekiwane |
|---|---|---|
| F1 | Sam w świecie: `;kiss` | Przez ok. 2,5 s nad twoją głową lecą serduszka. Na czacie nic się nie pojawia. |
| F2 | `/kiss`, konsola F5 `kiss` | Jak F1. |
| F3 | `;kiss` kilka razy szybko | Najwyżej jeden wyzwalacz na sekundę, bez błędów w logu. |
| F4 | `Commands.KissRadius = 5`, `KissHeartsSeconds = 6` (F1) | Dłuższa emisja; zasięg sprawdzisz w G. Przywróć 1.5 / 2.5. |
| F5 | `Commands.EnableKiss = false`, `;kiss` | Brak serduszek, zachowanie jak przed 1.1. Przywróć `true`. |

## G. `;kiss` w multiplayerze (2 graczy, najlepiej 3)

| # | Ustawienie | Oczekiwane |
|---|---|---|
| G1 | Obaj z modem, stoicie ~1 m od siebie, A pisze `;kiss` | A i B widzą serduszka nad A i nad B. |
| G2 | Obaj z modem, B stoi ~3 m od A, A pisze `;kiss` | Serduszka tylko nad A (u obu graczy). |
| G3 | Trzeci gracz C z modem stoi daleko (20 m) i patrzy | C widzi serduszka nad A i B (jeśli ma ich wczytanych). |
| G4 | B **bez moda**, ~1 m, A pisze `;kiss` | A widzi serduszka nad sobą i nad B. B nie widzi nic, nie ma błędów w logu B, gra B działa normalnie. |
| G5 | B **bez moda** pisze `;kiss` | Zachowanie u B jak bez moda (u niego to zwykła wiadomość/komenda SDC). A nie widzi serduszek. |
| G6 | `;shrug` od A | B (z modem i bez) widzi `¯\_(ツ)_/¯` na czacie. |
| G7 | Serwer dedykowany bez moda | G1 działa (serwer tylko przekazuje RPC). |

Do zgłoszenia: z `DebugLogging = true` w logu powinny być linie `Kiss sent: N player(s) within 1.5 m` (nadawca) i
`Kiss from peer ...: hearts above N/M player(s)` (każdy klient z modem).

## H. Wiadomości z `?` i `:` (1.2.0)

| # | Wpisz | Oczekiwane |
|---|---|---|
| H1 | `test:cos?` | Wysłane i widoczne w całości. W logu brak nowego `IndexOutOfRangeException`. |
| H2 | `http://example.com/?q=1` | Widoczne w całości. |
| H3 | `a?b:c` | Widoczne jako `a?b:c` (bez moda SDC zamieniał na `c`). |
| H4 | `:?`, `?:`, `co?:)`, `true?tak:nie` | Widoczne dosłownie. |
| H5 | `kup <input> drewna` | Wysłane dosłownie, bez okna wpisywania SDC. |
| H6 | `a:b`, `a?`, `pytanie? odp: tak` | Widoczne dosłownie (jak dotąd). |
| H7 | `;shrug test:cos?` | `test:cos? ¯\_(ツ)_/¯`. |
| H8 | Regresja komend: konsola F5 lub `/` z składnią SDC, której używasz (np. alias/bind z `?:`) | Działa jak przed 1.2.0. |
| H9 | `General.LiteralPlainMessages = false`, potem H1 | Stare zachowanie (wiadomość ginie, błąd w logu). Przywróć `true`. |
