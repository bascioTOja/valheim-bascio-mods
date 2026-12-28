# Couples Emotes - development notes

What the mod does for players is in the [README](README.md). Building in general: [DEVELOPMENT.md](../DEVELOPMENT.md).

## Building from source

Requirements: Visual Studio / Build Tools 2019+ (MSBuild + C#), Valheim installed with BepInEx.
No .NET SDK and no NuGet package downloads needed.

```powershell
.\build.ps1                                  # builds ..\_local\dist\couples_emotes\CouplesEmotes.dll and runs the offline tests
.\build.ps1 -SkipTests
.\build.ps1 -Deploy                          # + copies to BepInEx\plugins\CouplesEmotes
.\build.ps1 -GameDir "E:\Games\Valheim" -Deploy
```

`build.ps1` first builds `..\tools\Publicizer` and creates in `..\_local\publicized\` "publicized" copies of
`assembly_valheim.dll` / `assembly_utils.dll` from your install (the folder is in .gitignore - do not commit it).

The offline tests (`tests\OfflineTests.cs`) check the translations, that the installed game uses the same language names, that
settings from 1.0.1 are kept, and how `;kiss` is recognised and packed for the network. They do not run the game.

## Emotes and their poses

| On the wheel | Full name | Duration | Roles | Placeholder (temporary animation) |
|---|---|---|---|---|
| Na plecach (On the back) | Leżenie obok siebie na plecach (Lying side by side on the back) | until movement | symmetric | vanilla `attach_bed` (bed) |
| Na boku (On the side) | Leżenie bokiem w przytuleniu (Lying on the side, cuddled) | until movement | symmetric, facing each other | vanilla "Relax" (`relax`), B mirrored |
| Litera T (Letter T) | Leżenie w kształcie T (Lying in a T shape) | until movement | A flat, B with their head on A's belly | vanilla "Rest" (`rest`) for both |
| Przytulas (Hug) | Przytulenie (Hug) | 6 s (configurable, 0 = until movement) | symmetric, very close | standing + leaning towards each other |
| Buziak (Kiss) | Pocałunek (Kiss) | 4 s (configurable) | symmetric, hearts | standing + arms around the partner |
| Na kolanach (On the lap) | Głowa na kolanach (Head on the lap) | until movement | A sits, B lies with their head on A's thighs | A: `sit`, B: "Rest" (`rest`) |
| Twarzą w twarz (Face to face) | Twarzą w twarz (Face to face) | until movement | A (who picks) sits upright on B's thighs, hands on B's chest; B lies on their back | A: `attach_chair` + procedural hands, B: `attach_bed` |

**The animations are temporary (placeholders)** built from vanilla poses + offsets. Your own Unity clips can be
plugged in without code changes - see below.

During an emote the two participants **do not collide with each other** (the capsules do not push apart), and each client keeps
its own character in the planned place. There is no check for flat ground - only for water and a wall between the players.

In lying poses, getting up during the first ~3.5 s waits until the character has lain down; otherwise the game "froze" it.

## How to add a new emote

The poses are in the registry `src\EmoteRegistry.cs`. Add an entry in `RegisterBuiltIns()` and its names (`emote.<id>`
and `emote.<id>.short`) for every language in `src\LangTable.cs`:

```csharp
RegisterBuiltIn(new CoupleEmoteDef
{
    Id = "sit_together",                  // permanent ID (sent over the network) - do not change after release
    Duration = () => 0f,                  // seconds; 0 = until movement
    Effect = EmoteEffect.None,            // or EmoteEffect.Hearts
    RoleA = new RolePose
    {
        Mode = BodyMode.Attach, AttachAnimation = "attach_chair",   // "attached" pose (bed, chair...)
        // or: Mode = BodyMode.Emote, VanillaEmote = "sit"           // vanilla emote (sit, relax, rest...)
        Offset = new Vector3(-0.3f, 0f, 0f), Yaw = 0f,             // position in "couple space"
        ClipName = "CE_sit_together_A",                            // optional custom clip from the bundle
    },
    RoleB = new RolePose { /* ... */ },   // null = copy of RoleA
});
```

**Couple space:** origin = the midpoint between the players (on the ground), +Z = direction from the initiator (A)
to the partner (B), +X = to the right of that direction, `Yaw` in degrees (0 = facing +Z). For `BodyMode.Stand`
with a zero `Offset` the mod itself places A and B facing each other at a distance of `StandDistance`.

Another plugin can also call `CouplesEmotes.EmoteRegistry.Register(...)` in its `Awake`
(with `[BepInDependency("bascio.valheim.couplesemotes")]`). Such an emote sets `Label` (full name: centre of the wheel and the
text above the head) and `ShortLabel` (1-2 short words on the wheel segment); they are shown as they are, without translation.

## Languages

`src\LangTable.cs` holds every in-game text, one block per language, named as the game names it. To add a language, copy the English
block, translate it and raise the count in `tests\OfflineTests.cs`. The settings file stays in English, because the section name is part
of a setting's identity.

## Custom animations (Unity → AssetBundle)

1. Open the project `_local\unity\Valheim Couples Emotes` (Unity 6000.0.x - the game uses 6000.0.75). It is not in the repo:
   in a fresh clone create an empty project there and copy `unity\BuildCouplesEmotesBundle.cs` to `Assets\CouplesEmotes\Editor\`.
2. Put the clips in `Assets\CouplesEmotes\Animations\` named `CE_<id>_A` / `CE_<id>_B`
   (e.g. `CE_lie_back_A`; new: `CE_lap_A/B`, `CE_face_A/B`). A clip must animate the bones of the Valheim character - the console command
   `ce_bones` prints the bone paths (to `BepInEx\LogOutput.log`). The game model must not be published or committed.
3. Menu **Couples Emotes → Build Animation Bundle** - creates `couplesemotes` and copies it to `couples_emotes\assets\`.
4. `.\build.ps1 -Deploy` copies the bundle next to the DLL. A clip that exists replaces the placeholder of its role.

## Console commands (F5)

| Command | Description |
|---|---|
| `kiss` | the same as `;kiss` in chat; not registered if another mod already has a command with this name |
| `ce_list` | list of emotes |
| `ce_check <id>` | checks the partner and the place without starting |
| `ce_solo <id> [A\|B]` | plays a role alone (singleplayer test, imaginary partner 0.8 m in front of you) |
| `ce_stop` | ends the current emote |
| `ce_bones`, `ce_clips` | print the skeleton and the animator clips (for making animations) |
| `ce_measure` | prints the head/hips/knees position in the current pose (for tuning offsets) |

## Networking

- `CouplesEmotes_Start` (A → client B): session id, emote id, both ZDOIDs, B's position and rotation, time, A's name.
- `CouplesEmotes_End` (both ways): session id + reason (e.g. a refusal because B is busy). Since 1.1.0 a refusal
  also carries B's name and the reason as a `LangTable` key, so that A sees it in their own language; 1.0.x ignores both.
- Each player writes `CouplesEmotes.pose = id|A/B|partner|session` to their ZDO; based on this all
  clients with the mod draw the overlay, the label and the hearts. Movement and the `attach_bed` animation are synchronised by vanilla.

- `CouplesEmotes_KissHearts` (to everyone): protocol version and the ZDOIDs of the players who get hearts, at most 32. Cooldown: 1 s when
  sending, 0.5 s per sender when receiving. Clients and servers without the mod ignore it.

## The `;kiss` command

`src\KissCommand.cs`. A prefix on `Chat.InputText` takes a line that starts with `;kiss` or `/kiss` and skips the original, so the line never
reaches `Terminal.TryRunCommand`, where Server Devcommands would split it at `;`. Any text after the command is ignored. The command
character has to be the first character. The sender picks the players (`Player.GetPlayersInRange`, always including themselves).

Manual tests:

| # | Test | Expected |
|---|---|---|
| 1 | Alone in the world: `;kiss`, `/kiss`, console `kiss` | For about 2.5 s hearts fly above your head. Nothing appears in chat. |
| 2 | `;kiss` several times quickly | At most one trigger per second, no errors in the log. |
| 3 | `hey ;kiss` (with Chat Fixer) | An ordinary message. |
| 4 | `EnableKiss = false`, `;kiss` | No hearts, the game handles the line. Set it back to `true`. |
| 5 | A and B with the mod, ~1 m apart, A types `;kiss` | Both see hearts above A and above B. |
| 6 | The same, ~3 m apart | Hearts only above A, for both players. |
| 7 | B without the mod, ~1 m | A sees hearts above both. B sees nothing and has no errors in the log. |
| 8 | Dedicated server without the mod | Test 5 works. |
| 9 | With and without Chat Fixer 1.3.0 | `;kiss` works the same, the hearts appear once. |

With `DebugLog = true` the log contains `Kiss sent: N player(s) within 1.5 m` (sender) and
`Kiss from peer ...: hearts above N/M player(s)` (every client with the mod).

## Two-player test (checklist)

The texts are quoted in Polish; each player sees them in the language of their own game.

Both: the same `CouplesEmotes.dll` in `BepInEx\plugins\CouplesEmotes\`. Console: F5 (works if you have
commands enabled, e.g. through Server Devcommands). For full logs set in
`BepInEx\config\bascio.valheim.couplesemotes.cfg`: `DebugLog = true` (for both).

1. **Wheel:** H opens the wheel, the labels are short and readable (check especially for the person with the lower resolution;
   `WheelFontSize` changes the size). Full name in the centre. H or Esc closes it.
2. **Validation:** standing far apart -> "Nikogo w zasięgu" (Nobody in range); standing with your back turned -> "Musicie stać twarzą w twarz" (You must stand face to face).
   `ce_check hug` prints what the mod sees.
3. **Every emote** (A = who picks, B = partner). After the start B sees "<name>: <emote>" in the centre, and the emote name appears briefly
   above A's head. Check for **both** (each looks at their own screen):
   - **Przytulas / Buziak (hug / kiss):** the characters do NOT push apart, they stand close; they end by themselves after the time; hearts with the kiss.
   - **Na plecach (on the back):** you lie next to each other, in parallel.
   - **Na boku (on the side):** you both lie on your side (vanilla "Relax") **facing each other**; the camera does not jerk.
   - **Litera T (letter T):** A flat, B's head on A's belly.
   - **Na kolanach (on the lap, new):** A sits, B lies with their head on A's thighs.
   - **Twarzą w twarz (face to face):** A (who picks) sits upright on B's thighs, hands in front; B lies on their back.
   For each one write down: whether the positions match (how many cm off and in which direction), whether anyone "levitates" or
   is in the ground, whether anyone turns the wrong way. The offsets can be corrected with numbers.
4. **Ending:** B moves (WASD) -> it ends for both. Repeat with A. Jumping/crouching also ends it.
5. **Third person** (if there is one): presses H during the emote -> normal wheel.
6. **Tuning:** in a given pose `ce_measure` writes the head/hips/knees position to the log -> send the log.
   `ce_solo <id> A|B` plays a role alone, `ce_stop` ends it.

**Logs to send after the test (from both):**
- `<Valheim>\BepInEx\LogOutput.log` (overwritten at every game start -
  copy it right after leaving the game),
- optionally `%USERPROFILE%\AppData\LocalLow\IronGate\Valheim\Player.log`,
- screenshots of the problematic poses.

## Automatic test (developer only)

`.\build.ps1 -AutoTest` compiles a self-driving test (`AutoTest.cs`). The normal build and the deployed DLL do not
contain it. The test only runs with `COUPLES_EMOTES_AUTOTEST=1` and only on the character `CETest` in a local
world `CETest` without other players.
