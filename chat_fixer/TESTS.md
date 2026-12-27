# Manual in-game tests

Preparation:

1. Install the mod (README, "Installation"). For the tests set `Debug.DebugLogging = true` in `BepInEx\config\valheim.chatfixer.cfg`.
2. Start the game and enter a world (a local one is fine). Open `BepInEx\LogOutput.log` and check the line
   `Patched: Chat.InputText=True, ServerDevcommands.Split=True, vanilla '<>' replace calls=2, Chatter '<>' filter calls=1, ServerDevcommands.CheckLogic=True, ServerDevcommands.InputPlaceholders=True`.
   With Chatter 2.14.0+ it says `filter calls=not needed` instead of `filter calls=1` and there is no warning about Chatter.
   Other numbers or a `[Warning :Chat Fixer]` warning = report it, something was not patched.
3. Open the chat with Enter. Each test: type the text, press Enter, check the chat panel (Chatter) and the bubble above the character.

## A. Table from the task

| # | Type | Expected |
|---|---|---|
| A1 | `;help` | The `help` command runs (list of commands in chat/console), as before the mod. |
| A2 | `;_; feeling sad` | Treated as a command (as before the mod): a message about the unknown command `_`/`feeling` appears, the message is not sent to chat in full. |
| A3 | `feeling sad ;_;` | In chat and in the bubble: `feeling sad ;_;` in full. No unknown command message. |
| A4 | `>w< hey` | In chat: `>w< hey`. |
| A5 | `hey >.<` | In chat: `hey >.<`. |
| A6 | `a ; b` | In chat: `a ; b`. |
| A7 | `hey >w<` | In chat: `hey >w<`. |

## B. Regressions and edge cases

| # | Type | Expected |
|---|---|---|
| B1 | `plain text without special characters` | Looks exactly as without the mod. |
| B2 | `/help` | The command works as before. |
| B3 | `/s shout` (or the Shout toggle in Chatter) | Shout, capital letters, yellow, as before. |
| B4 | `<#ff00ff>test` | The text `<#ff00ff>test` in the normal colour (the tag does NOT change the colour). |
| B5 | `<color=red>x</color> <b>y</b>` | Shown literally, no red and no bold. |
| B6 | ` ;_; leading space` | Ordinary message with `;_;`. |
| B7 | `;;;` / `<<<>>>` / `;<>;` | `;;;` = command (as before the mod); the others are shown literally. |
| B8 | `a;b;c <x> d;e` | Fully visible. |
| B9 | a very long message (paste ~500 characters with many `;` and `<`/`>`) | Fully visible, no errors in the log. |
| B10 | empty Enter | Nothing happens (as in vanilla). |
| B11 | F5 console: `help;help` (if you have devcommands) | Two commands as before (the mod does not change the console). |
| B12 | Sign: type `<color=red>test</color>` | The sign works as before the mod (the mod does not touch it). |
| B13 | Map ping (middle click) | Ping works as before. |
| B14 | `General.CommandsOnlyAtStart = false` (F1 / config) and A3 | Old behaviour: `;_;` disappears. Set it back to `true`. |
| B15 | `General.KeepAngleBrackets = false` and A4 | Old behaviour: spaces instead of `>`/`<`. Set it back to `true`. |

## C. Multiplayer (with a second player, if you can)

| # | Test | Expected |
|---|---|---|
| C1 | You (with the mod) type `feeling sad ;_;` | The other player (with or without the mod) sees all of it. |
| C2 | The other player without the mod types `hey >.<` | You see `hey >.<`; they still see `hey  . ` on their side (their game replaces it on receipt). |
| C3 | The other player without the mod (with Server Devcommands) types `feeling sad ;_;` | Their game splits the message before sending – `feeling sad` reaches you. The mod on your side cannot affect this. |

## D. Log

After the tests: no `[Error` and no `[Warning :Chat Fixer]` in `BepInEx\LogOutput.log`; the game's crash folder is empty.
The `[Info   :Chat Fixer] [debug] ...` lines show the mod's decisions (ordinary message / command) – include them when reporting a bug.

## E. The `;shrug` command (1.1.0)

| # | Type | Expected |
|---|---|---|
| E1 | `;shrug` | Your message `¯\_(ツ)_/¯` in chat and in the bubble (the `ツ` character is readable, not a box). No error/unknown command message. |
| E2 | `;shrug oh well` | `oh well ¯\_(ツ)_/¯`. |
| E3 | `;shrug a;b >.<` | `a;b >.< ¯\_(ツ)_/¯` in full. |
| E4 | `/shrug hm` | `hm ¯\_(ツ)_/¯`. |
| E5 | F5 console: `shrug test` | `test ¯\_(ツ)_/¯` in chat. |
| E6 | `hey ;shrug` | Ordinary message `hey ;shrug` (this is not a command). |
| E7 | `Commands.EnableShrug = false`, then `;shrug` | Behaves as before 1.1 (Server Devcommands: unknown command `shrug`). Set it back to `true`. |

## F. The `;kiss` command (1.1.0)

| # | Test | Expected |
|---|---|---|
| F1 | Alone in the world: `;kiss` | For about 2.5 s hearts fly above your head. Nothing appears in chat. |
| F2 | `/kiss`, F5 console `kiss` | Same as F1. |
| F3 | `;kiss` several times quickly | At most one trigger per second, no errors in the log. |
| F4 | `Commands.KissRadius = 5`, `KissHeartsSeconds = 6` (F1) | Longer emission; the range is checked in G. Set back to 1.5 / 2.5. |
| F5 | `Commands.EnableKiss = false`, `;kiss` | No hearts, behaves as before 1.1. Set it back to `true`. |

## G. `;kiss` in multiplayer (2 players, ideally 3)

| # | Setup | Expected |
|---|---|---|
| G1 | Both with the mod, standing ~1 m apart, A types `;kiss` | A and B see hearts above A and above B. |
| G2 | Both with the mod, B stands ~3 m from A, A types `;kiss` | Hearts only above A (for both players). |
| G3 | A third player C with the mod stands far away (20 m) and watches | C sees hearts above A and B (if C has them loaded). |
| G4 | B **without the mod**, ~1 m, A types `;kiss` | A sees hearts above themselves and above B. B sees nothing, there are no errors in B's log, B's game works normally. |
| G5 | B **without the mod** types `;kiss` | B gets the same behaviour as without the mod (for them it is an ordinary message/SDC command). A sees no hearts. |
| G6 | `;shrug` from A | B (with and without the mod) sees `¯\_(ツ)_/¯` in chat. |
| G7 | Dedicated server without the mod | G1 works (the server only forwards the RPC). |

For reports: with `DebugLogging = true` the log should contain the lines `Kiss sent: N player(s) within 1.5 m` (sender) and
`Kiss from peer ...: hearts above N/M player(s)` (every client with the mod).

## H. Messages with `?` and `:` (1.2.0)

| # | Type | Expected |
|---|---|---|
| H1 | `test:what?` | Sent and fully visible. No new `IndexOutOfRangeException` in the log. |
| H2 | `http://example.com/?q=1` | Fully visible. |
| H3 | `a?b:c` | Shown as `a?b:c` (without the mod SDC turned it into `c`). |
| H4 | `:?`, `?:`, `what?:)`, `true?yes:no` | Shown literally. |
| H5 | `buy <input> wood` | Sent literally, without the SDC input window. |
| H6 | `a:b`, `a?`, `question? ans: yes` | Shown literally (as before). |
| H7 | `;shrug test:what?` | `test:what? ¯\_(ツ)_/¯`. |
| H8 | Command regression: F5 console or `/` with SDC syntax you use (e.g. an alias/bind with `?:`) | Works as before 1.2.0. |
| H9 | `General.LiteralPlainMessages = false`, then H1 | Old behaviour (the message is lost, error in the log). Set it back to `true`. |
