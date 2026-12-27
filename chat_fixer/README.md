# Chat Fixer (Valheim, BepInEx)

A client-side mod that:

1. treats a chat message as a command **only when the command character (`/` or `;`) is its first character**,
2. shows `<` and `>` in chat literally instead of turning them into spaces,
3. sends ordinary messages literally, including those with `?` and `:` (e.g. `test:what?`, links) – since 1.2.0,
4. adds the commands `;shrug` (sends `¯\_(ツ)_/¯`) and `;kiss` (hearts above you and nearby players) – since 1.1.0.

This lets you write `feeling sad ;_;`, `hey >w<`, `hey >.<`, `a ; b`.

| Typed message | Result with the mod |
|---|---|
| `;command arg` | command (as before) |
| `;_; feeling sad` | command (as before) |
| `feeling sad ;_;` | ordinary message, fully visible |
| `>w< hey` | ordinary message, `>` and `<` visible |
| `hey >.<` | ordinary message, fully visible |
| `a ; b` | ordinary message, `;` visible |
| `/command a;b` | command (Server Devcommands' multiple commands per line work as before) |
| ` ;_;` (leading space) | ordinary message |

## Where the bugs came from (found by decompiling: Valheim 1.0.21, Unity 6000.0, BepInEx 5.4.23.5)

**`;` disappears / "acts as a command" in the middle of a message – this is NOT vanilla, it is the Server Devcommands mod (JereKuusela, 1.116.0).**

- Vanilla `Chat.InputText()` turns a message without `/` into `"say " + text` and calls `Terminal.TryRunCommand`. Vanilla does not use `;` at all.
- Server Devcommands has a Harmony prefix on `Terminal.TryRunCommand` (`ServerDevcommands.TryRunCommand.Prefix`) which, with the options
  `Improved chat = true` and `Multiple commands per line = true` (both enabled by default, and also in your config),
  splits EVERY chat line at `;` (`ServerDevcommands.MultiCommands.Split` → `string.Split(';')` + `Trim`).
  `say feeling sad ;_;` becomes three commands: `say feeling sad`, `_`, `` – so the rest of the text disappears,
  and `;command` "works" as a command (`say ` + `command arg`).
- This happens on the **client that sends** the message.

**`<` and `>` turned into spaces – vanilla, plus a second time in Chatter.**

- Vanilla: `Chat.OnNewChatMessage` → the callback after the permission check
  (`Chat.<>c__DisplayClass12_0.<OnNewChatMessage>g__OnCheckPermissionAsyncCompleted|0`) does
  `text = text.Replace('<', ' ').Replace('>', ' ')`. This is a crude protection against other players injecting Rich Text
  (TextMeshPro) tags. The regular chat window (`Terminal.AddString`) and the speech bubble (`Chat.AddInworldText`) both use this text.
- Chatter up to version 2.13.0 (ComfyMods) has its own chat panel and does the same in `Chatter.ChatPatch.OnNewChatMessagePrefix`:
  `Regex.Replace(text, "(<|>)", " ")`.
- This happens on **every client that receives** the message (including the sender, who also receives their own message).
  The text is not changed when sending or on the server (the server only forwards the `ChatMessage` / `Say` RPC).

Conclusion: a **client-only** mod is enough. Nothing has to be installed on the server.

## How the mod works (Harmony, minimal patches)

| Patch | Target | What it does |
|---|---|---|
| prefix + finalizer | `Chat.InputText` | Checks the first character of the typed text. If it is neither `/` nor `;`, marks the message as ordinary for the duration of the call. |
| prefix | `ServerDevcommands.MultiCommands.Split` (only when SDC is installed) | Returns an ordinary message whole, without splitting at `;`. Commands, the F5 console, binds and aliases work as before. |
| transpiler | callback in `Chat.OnNewChatMessage` | Replaces the two `string.Replace('<'/'>', ' ')` calls with the mod's function. |
| transpiler | `Chatter.ChatPatch.OnNewChatMessagePrefix` (only Chatter up to 2.13.0) | Replaces `Regex.Replace(text, "(<|>)", " ")` with the mod's function. |

The mod's function does not remove the brackets, it only inserts an invisible U+200B character (zero width space) after every `<`.
This way `<` cannot start a TextMeshPro tag: `<#ff00ff>` and `<color=red>` are displayed as text
and do not change the colour. TextMeshPro always has a glyph for U+200B (it generates one itself), so no "box" appears.

### Rich Text trade-off

- In **chat** literal characters take priority, so Rich Text tags typed in chat **do not work** (they are shown as text).
  This is also safer: nobody can put e.g. `<size=500>` or a fake colour/name into your chat.
  Tags did not work in vanilla either (the brackets were turned into spaces), so you lose no feature.
- **Signs, map pins etc.** have separate code (`Sign`, `TextInput`, `Minimap`) which the mod does not touch – whatever worked there before still works.
- The mod only changes what **you see**. Players without the mod still see spaces instead of `<` `>` (their game does this on receipt).
  The `;` problem is on the sender's side, so here the mod helps everyone: your `feeling sad ;_;` reaches others in full.

## Messages with `?` and `:` (1.2.0)

**Symptom:** `test:what?` is not sent. `LogOutput.log` then contains `IndexOutOfRangeException: Index was outside the bounds of the array.`
(35 times in your log, trace: `Chat.InputText` ← `Terminal.SendInput` ← `Chatter...OnChatterTextInputFieldSubmit`).

**Cause: Server Devcommands, on the sender's side (not vanilla, not Chatter, not Chat Fixer).** The SDC prefix on
`Terminal.TryRunCommand` passes every chat line (`say ...`) through `TryRunCommand.CheckLogic`, which calls `Parse.Logic` for every word
(separated by spaces; with a single `=`, for the part after `=`): this is SDC's conditional syntax `condition?a:b`.
If a word contains both `?` and `:` (in any order), SDC splits it at `?`, then at `:` and:
- when there is no `:` after `?` (e.g. `test:what?`, `http://x.pl?y`, `x=a:b?`) – it reads past the end of the array → exception → the message is not sent;
- otherwise it replaces the word: `a?b:c` → `c` (or `b` if you happen to be holding the A key – SDC treats the condition as a key),
  `true?yes:no` → `yes`, `?:` → nothing, `what?:)` → `)`.
Not affected: `a:b`, `a?`, `question? ans: yes` (the characters are in different words). The message is lost before it is sent, so the recipients get nothing.

**Fix:** for an ordinary message (first character is neither `/` nor `;`) the mod skips `CheckLogic` (returns the text unchanged) and
`TerminalUtils.TryResolveInputPlaceholders` (SDC would open an input window for `<input>` in the text). Commands (`/...`, `;...`, the F5 console,
binds, aliases) still have the full SDC syntax. Option: `General.LiteralPlainMessages` (default `true`).

## The `;shrug` and `;kiss` commands (1.1.0)

| Type | Effect |
|---|---|
| `;shrug` | Sends `¯\_(ツ)_/¯` to chat (an ordinary "say" message, seen by everyone, also without the mod). |
| `;shrug oh well` | Sends `oh well ¯\_(ツ)_/¯` – the added text goes **before** the emote (as in Discord). The text is taken literally, including `;`, `<`, `>`. |
| `;kiss` | For 2.5 s hearts fly above you and every player within 1.5 m of you. All players **with the mod** see it. Text after `;kiss` is ignored. |
| `/shrug`, `/kiss` | Work the same way (same interception, same "command character only at the start" rule). |
| F5 console: `shrug`, `kiss` | Work (registered as `Terminal.ConsoleCommand`, so also in Server Devcommands binds/aliases). |
| `hey ;shrug`, ` ;kiss`, `;shrugx` | These are NOT mod commands – ordinary message / previous behaviour. |

**How it is hooked up.** A chat message that starts with `;` or `/` followed by the name `shrug`/`kiss` is handled by the mod already
in the `Chat.InputText` prefix (the same one that has recognised a "command at the start" since 1.0), and the original `InputText` is then skipped.
The line therefore never reaches `Terminal.TryRunCommand`, so Server Devcommands does not split it at `;` and does not print an empty `say` error;
it also works without Server Devcommands (vanilla does not know `;` at all). Every other message takes exactly the same path as in 1.0.
The names are also registered as `Terminal.ConsoleCommand` (if another mod already has a command with that name, the mod does not overwrite it
and logs a warning; `;shrug`/`;kiss` in chat still work then).

**Heart synchronisation.** The sender picks the players (`Player.GetPlayersInRange` from their position, 3D distance, always including themselves)
and sends one routed RPC `ValheimChatFixer_KissHearts` to everyone (`ZRoutedRpc.Everybody`) with the list of their `ZDOID`s.
Vanilla handles it immediately on the sender's side, and the server forwards it to the other players. Every client with the mod draws hearts
above those of the players it has loaded. Spam protection: 1 s cooldown on the sender's side, 0.5 s per sender on the receiver's side, max. 32 players.
The heart effect is code from the CouplesEmotes mod (`HeartsEffect.cs`), ported with an added emission time.

**Players without the mod.** Vanilla `ZRoutedRpc.HandleRoutedRPC` simply ignores an unknown RPC (no error, no log), and a server without the mod also
forwards it unchanged. A player without the mod does not see the hearts, nothing breaks for them and nothing appears in their chat. The server does not need the mod.
`;shrug` is an ordinary chat message, so everyone sees it (provided the font has the `ツ` character – Valheim has Japanese fonts, but this needs checking in game).

## Installation

1. BepInEx for Valheim is required (you have: BepInExPack 5.4.2351).
2. Copy `ValheimChatFixer.dll` (after building: `_local\dist\chat_fixer\` in the repo directory) to `D:\Steam\steamapps\common\Valheim\BepInEx\plugins\ValheimChatFixer\`.
3. Start the game. `BepInEx\LogOutput.log` should contain the line:
   `[Info   :Chat Fixer] Patched: Chat.InputText=True, ServerDevcommands.Split=True, vanilla '<>' replace calls=2, Chatter '<>' filter calls=1`
   (with Chatter 2.14.0+ `not needed` instead of `1`: it has no filter of its own and takes the text from the game)
4. Uninstalling: delete the folder `BepInEx\plugins\ValheimChatFixer` (and optionally `BepInEx\config\valheim.chatfixer.cfg`).

Installation on a dedicated server is not needed (the mod only loads in `valheim.exe` anyway).

## Configuration (`BepInEx\config\valheim.chatfixer.cfg`)

| Option | Default | Description |
|---|---|---|
| `General.CommandsOnlyAtStart` | `true` | A command only when the command character is the first character. `false` = old behaviour. |
| `General.CommandStartChars` | `/;` | Characters that mean a command at the start of a message. |
| `General.LiteralPlainMessages` | `true` | Ordinary messages are sent literally: without the SDC `condition?a:b` syntax and without the `<input>` window. Fixes `test:what?`. |
| `General.KeepAngleBrackets` | `true` | `<` and `>` visible in chat. `false` = old behaviour (spaces). |
| `Commands.EnableShrug` | `true` | `;shrug` / `/shrug` / console `shrug`. `false` = `;shrug` behaves as before 1.1. |
| `Commands.EnableKiss` | `true` | Sending `;kiss`. |
| `Commands.ShowKissHearts` | `true` | Showing hearts (yours and those of other players with the mod). |
| `Commands.KissRadius` | `1.5` | Radius in metres from the player who used `;kiss` (0–20). |
| `Commands.KissHeartsSeconds` | `2.5` | How long new hearts keep appearing (0.5–15 s). |
| `Debug.DebugLogging` | `false` | Detailed log of the mod's decisions (including message text) in `LogOutput.log`. |

Changes take effect immediately (also through ConfigurationManager, F1).

Note: a leading space (` ;_;`) means an ordinary message – this is intentional, "at the start" means the first character.

## Building

No .NET SDK or NuGet needed. You need the C# compiler from Visual Studio / Build Tools (Roslyn `csc.exe`):

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1                 # builds ..\_local\dist\chat_fixer\ValheimChatFixer.dll and runs the offline tests
powershell -ExecutionPolicy Bypass -File build.ps1 -SkipTests
powershell -ExecutionPolicy Bypass -File build.ps1 -ValheimDir "E:\Games\Valheim"
```

It compiles against the DLLs of your game install (`valheim_Data\Managed`, `BepInEx\core`); nothing from the game goes into the repo.

## Files

- `src\Plugin.cs` – BepInEx plugin, configuration.
- `src\ChatPatches.cs` – Harmony patches.
- `src\ChatText.cs` – text logic (no Unity), testable offline.
- `src\ChatCommands.cs` – recognising `;shrug`/`;kiss`, the shrug text (no Unity).
- `src\CommandPatches.cs` – console command registration, RPC, running the commands.
- `src\KissHearts.cs` – picking players within the radius, RPC, packet format.
- `src\HeartsEffect.cs` – hearts (based on CouplesEmotes).
- `tests\OfflineTests.cs` – offline tests on the real `assembly_valheim.dll`, `ServerDevcommands.dll`, `Chatter.dll`.
- `TESTS.md` – list of manual in-game tests.
