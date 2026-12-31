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
settings from 1.0.1 are kept, that the animations are in the DLL, how the chat commands are recognised and packed for the network, and how the target of a flying effect is
chosen. They do not run the game.

## Emotes and their poses

| On the wheel | Full name | Duration | Roles | Placeholder (temporary animation) |
|---|---|---|---|---|
| Na plecach (On the back) | Leżenie obok siebie na plecach (Lying side by side on the back) | until movement | side by side, holding hands; A's other hand under their head, B's on their own belly, looking at A | own clip; without the bundle: vanilla `attach_bed` (bed) |
| Na boku (On the side) | Leżenie bokiem w przytuleniu (Lying on the side, cuddled) | until movement | in each other's arms, facing each other: B's head on A's lower arm, the upper arms around each other's back | own clip; without the bundle: vanilla "Relax" (`relax`), B mirrored |
| Litera T (Letter T) | Leżenie w kształcie T (Lying in a T shape) | until movement | A on the back, B with their head on A's belly; A's hand on B's hair, A's other hand under their own head | own clip; without the bundle: vanilla "Rest" (`rest`) for both |
| Przytulas (Hug) | Przytulenie (Hug) | 6 s (configurable, 0 = until movement) | very close, both hands on the partner's back, A's higher than B's | own clip; without the bundle: standing + leaning towards each other |
| Buziak (Kiss) | Pocałunek (Kiss) | 4 s (configurable) | symmetric, hearts | own clip (lips touching, A's hands on B's waist, B's on A's nape and shoulder); without the bundle: standing + arms around the partner |
| Na kolanach (On the lap) | Głowa na kolanach (Head on the lap) | until movement | A sits cross-legged, B lies with their head on A's thighs; A's left hand on B's chest, right forearm on the own knee; B's hands joined on the own belly | own clip; without the bundle: A: `sit`, B: "Rest" (`rest`) |
| Twarzą w twarz (Face to face) | Twarzą w twarz (Face to face) | until movement | A (who picks) sits upright on B's thighs, hands on B's chest; B lies on their back | A: `attach_chair` + procedural hands, B: `attach_bed` |

**The animations except the hug, the kiss, lying on the back, on the side, in a T and in the lap are temporary (placeholders)** built from vanilla poses + offsets. Your own Unity clips can be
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
A player with the female body stands `FemaleCloser` metres nearer: her lips are 1 cm further back in the face, and without this they would
not reach the partner in the kiss. The initiator works out both places, so their version of the mod decides.

Another plugin can also call `CouplesEmotes.EmoteRegistry.Register(...)` in its `Awake`
(with `[BepInDependency("bascio.valheim.couplesemotes")]`). Such an emote sets `Label` (full name: centre of the wheel and the
text above the head) and `ShortLabel` (1-2 short words on the wheel segment); they are shown as they are, without translation.

## Languages

`src\LangTable.cs` holds every in-game text, one block per language, named as the game names it. To add a language, copy the English
block, translate it and raise the count in `tests\OfflineTests.cs`. The settings file stays in English, because the section name is part
of a setting's identity.

## Custom animations (Unity → AssetBundle)

Animations are written as text (`unity\Poses\<id>.json`). Unity turns them into humanoid clips and draws the pair, so a pose can be
judged without starting the game. **Only `hug`, `kiss`, `lie_back`, `lie_side`, `lie_t` and `lap` have finished animations so far**; the last one, `face`, is a placeholder (a neutral pose standing, sitting or lying).

`unity\` is a local Unity package (`com.bascio.couplesemotes.animation`, editor only). The Unity project that uses it is
`_local\unity\Valheim Couples Emotes` and is not in the repo. In a fresh clone create an empty URP project there with Unity 6000.0.x (not newer
than the game, which uses 6000.0.85) and add to `Packages\manifest.json`:
`"com.bascio.couplesemotes.animation": "file:../../../../couples_emotes/unity"`.

Menu **Couples Emotes**:

| Item | What it does |
|---|---|
| Load Characters | puts A (blue) and B (orange) into the open scene to look at; they are not saved with it |
| Build Clips | `Poses\*.json` → `CE_<id>_<role>` (loop), `..._in`, `..._out` in `Assets\CouplesEmotes\Animations`; mistakes in a file go to the console |
| Render Preview | `_local\anim_preview\<id>\sheet.png`: rows = start and middle of `in`, start and middle of `loop`, middle and end of `out`; columns = from the side, from behind A, from behind B, from above, the heads |
| Build Animation Bundle | builds `couplesemotes` from the clips that are not placeholders and copies it to `couples_emotes\assets\` |
| Set Valheim Folder... | if the game is not in `D:\Steam\steamapps\common\Valheim` |

The character is read from the installed game each time and never saved. The game model must not be published or committed.

A pose file:

```jsonc
{
  "id": "kiss",
  "placeholder": true,             // true = never goes into the bundle; set to false when the animation is ready
  "roles": {
    "A": {
      "offset": [0, 0, -0.25],     // place in couple space; copy of EmoteRegistry.cs, only for the preview
      "yaw": 0,
      "pose": "stand",             // starting pose from _bases.json
      "phases": {
        "in":   { "length": 0.8, "keys": [ { "t": 0 } ] },
        "loop": { "length": 3.0, "keys": [ { "t": 0 }, { "t": 1.5, "muscles": { "Head Nod Down-Up": 0.2 } } ] },
        "out":  { "length": 0.8, "keys": [ { "t": 0 } ] }
      }
    },
    "B": { }                       // the same fields
  }
}
```

- A key lists only what differs from the **starting pose** (not from the previous key): `muscles` (Unity's `HumanTrait.MuscleName`, normally
  -1..1), `bodyPos` (body centre, metres) and `bodyRot` (degrees), both relative to the player's root.
  A muscle in neither of them is 0, which is not always its rest: `Jaw Close` 0 is an open mouth, so every starting pose has 1.03 (the game's own value).
- `loop` returns to its first key by itself. The end of `in` should equal the start of `loop`, and the end of `loop` the start of `out`.
- The offsets in the game come from `EmoteRegistry.cs`. After changing them there, change them here too.

`build.ps1` embeds the bundle in the DLL, so build the mod again after changing an animation. A `couplesemotes` file next to the DLL is
ignored. A clip that exists replaces the placeholder of its role.
**The mod plays only the loop clip**; `_in` and `_out` are built but not used.

The transitions are made in code (`PoseDriver.cs`, `ClipPlayer.SetWeight`). The game's own animation keeps running underneath, and the clip is
blended over it: in during `AlignTime`, together with the move into place, and out during 0.5 s after the end. The player can move at once,
and a new emote ends the fade-out immediately. Nothing about it is sent over the network. The game's look-at, which turns the head and chest
towards the camera, fades out by the same weight, so the heads stay as they were made. `face` has no clip and keeps the look-at.
The game's foot placement, which puts the soles flat on the ground, fades out in the same way for lying and sitting poses, because it
twists their feet and shins. Standing poses (`hug`, `kiss`) keep it for uneven ground.

## Console commands (F5)

| Command | Description |
|---|---|
| `kiss`, `cupid`, `petals`, `fireflies` | the same as in chat; not registered if another mod already has a command with this name. `blowkiss` is the game's own emote. |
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
- `CouplesEmotes_Effect` (to everyone, since 1.3.0): protocol version, effect number (`ChatEffect`), the sender's ZDOID, the ZDOIDs of
  the players who get the effect (at most 32; for the flying ones the target or nobody), and the end point of the flight as three
  integers in centimetres. An unknown effect number is skipped, so a new effect does not need a new protocol version.

## The `;kiss` command

`src\ChatCommands.cs` has the table of all chat commands, the shared 1 s cooldown and one prefix on `Chat.InputText`. It takes a line that
starts with a command (`;kiss` or `/kiss`) and skips the original, so the line never reaches `Terminal.TryRunCommand`, where Server Devcommands would split it at `;`. Any text after the command is ignored. The command
character has to be the first character. The rest of `;kiss` is in `src\KissCommand.cs`: the sender picks the players (`Player.GetPlayersInRange`, always including themselves).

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

## The other chat commands

`;blowkiss`, `;cupid`, `;petals` and `;fireflies`. Sending, receiving and the choice of the target are in `src\ChatEffects.cs`.

- **Target:** the living player nearest to the middle of the screen, within a cone of 6 degrees plus the height of their body, up to
  `EffectRange` from the sender, with a free line from the sender's head to their head or chest. The sender chooses, the others only show.
- **No target:** the flight ends at the first obstacle or at `EffectRange`.
- **Gesture** (`Gesture.cs`): the sender decides whether it is possible (standing still, not sitting, no other emote) and sends that as the
  last field of the package. Versions before 1.5.0 neither send nor read it, so `ProtocolVersion` stays 1. The flight then waits for the
  right moment and starts from the hand; moving ends the gesture and launches it at once. The kiss is the game's own emote, sent by the
  game. The bow shot is played by every client with the mod from the game's clips `Bow Aim Idle 01` and `Bow Aim Recoil`, found in the
  player's own animator. The second one calls `OnAttackTrigger`, which is blocked while the gesture runs. What the player holds is hidden meanwhile.
- **Drawing:** every client plays the effect by itself (`EffectFlight.cs`, `AmbientEffect.cs`, `HeartsEffect.cs`) and follows the target
  as it sees it. A target that dies, logs out or jumps more than 10 m in one frame lets the effect fade without a burst.
- **Received data** is not trusted: end points and players too far from the sender are ignored, a flight without a target is shortened
  to the local `EffectRange`, durations are always the local settings, and at most 40 flights are shown at once.
- **Models:** `GameModels.cs` copies the mesh and materials of `ArrowWood` and `Bow` onto plain objects. Never instantiate the
  prefabs: their ZNetView would create real items. Which axis of the arrow is its length is set in `EffectFlight.cs` (z); the thicker
  end and the size are measured on the mesh, and `DebugLog` prints them once per model
  (`Model ArrowWood: ...`). If the arrow is missing, a heart flies instead; without the bow the hand stays empty. Both log a warning.
- No ZDOs, colliders or damage.

Manual tests, A and B with the mod, both watching:

| # | Test | Expected |
|---|---|---|
| 1 | A looks at B from ~8 m: `;blowkiss` | A blows a kiss, a heart flies from the hand in a gentle arc and bursts above B's head. Both see it. |
| 1a | A: `/blowkiss` | The character plays the game's own emote. No heart flies. |
| 2 | The same with `;cupid` | A turns to B and shoots with a pink bow, then holds the same things as before. A pink arrow flies point first with a trail of hearts. Hearts burst above A and B. B loses no health. |
| 3 | A walks or sits: 1 and 2 | Only the heart or arrow flies, at once. A who starts walking during the animation ends it, it still flies. |
| 4 | B runs sideways during 1-3 | The effect follows B. |
| 5 | A looks away, or B is behind a wall or more than 15 m away: 1-3 | It flies ahead, stops at the wall and fades. No burst. |
| 6 | B goes through a portal, dies or logs out while it flies | It fades without a burst, no errors in the log. |
| 7 | ~4 m apart: `;petals`, then `;fireflies` (also at night) | Around both players, for about 8 and 12 s. |
| 8 | The same, ~8 m apart | Only around A, for both players. |
| 9 | `;kiss` and `;petals` within a second | Only the first one works. |
| 10 | `ShowEffects = false` for B, A uses 1 | A sees it, B does not. |
| 11 | `EnableEffects = false`, `;petals` | No effect, the game handles the line. `;kiss` still works. |
| 12 | C without the mod or with 1.2.0 nearby | C sees nothing and has no errors in the log. |
| 13 | Dedicated server without the mod | Tests 1 and 7 work. |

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
   - **Na boku (on the side):** you both lie on your side **facing each other, in each other's arms**; the camera does not jerk.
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
world `CETest` without other players. Screenshots and `autotest.log` go to `COUPLES_EMOTES_AUTOTEST_DIR` (default:
`BepInEx\CouplesEmotesTest`). `COUPLES_EMOTES_AUTOTEST_NOQUIT=1` leaves the game running at the end.

With `COUPLES_EMOTES_AUTOTEST_ONLY=effects` it tests only the chat commands (`AutoTestEffects.cs`): a stand-in player that is never saved,
real chat input, `PASS`/`FAIL` lines and a `RESULT` line. It covers each flying effect with a target, a moving target, no target and a
wall, a target that teleports or logs out, petals, fireflies by day and night, and `;kiss`. It cannot show what a second computer sees.
With `COUPLES_EMOTES_AUTOTEST_ONLY=pairs` it only plays the six finished animations as a pair with a stand-in and takes screenshots
`pair_<id>_*.png`: 1-4 on the way in, 5 from the other side, 6-8 on the way out. The stand-in follows the player's screen, so this does not
replace the two-player test.
Without `ONLY` it goes through the wheel and every pose alone (active, hearts, ends on movement, free to move again), also with a `RESULT` line.
